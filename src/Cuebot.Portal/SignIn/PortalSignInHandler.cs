using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Logging;
using Cuebot.Portal.Crypto;
using Cuebot.Portal.Members;
using Cuebot.Portal.Relay;

namespace Cuebot.Portal.SignIn;

/// <summary>
/// A mod device's messages over its encrypted link (docs/design/MOD_PORTAL_PLAN.md, section 4). JSON requests
/// <c>{"op": "...", "req": n, ...}</c>; every answer echoes <c>req</c>. Before sign-in a device may only ask for
/// <c>ping</c>, <c>providers</c>, <c>signin</c> and <c>resume</c>; afterwards everything goes to the portal API as the
/// signed-in member.
/// <list type="bullet">
/// <item><c>providers</c>: optional <c>flows</c>, an array a device that can sign in with ID tokens puts "id_token"
/// in. It then gets <c>flow</c> "id_token" and a one-time <c>nonce</c> with the providers that use them.</item>
/// <item><c>signin</c>: <c>provider</c>, <c>verifier</c>, optional <c>invite</c>, <c>device</c> {<c>key</c>,
/// <c>name</c>, <c>proof</c>}, and either <c>code</c> or <c>idToken</c> with the <c>nonce</c> it was started with
/// (<see cref="PortalNonces"/>). Cuebot exchanges the code or checks the token, then redeems the invite (or signs a
/// member in) and records the device key.</item>
/// <item><c>resume</c>: <c>device</c> {<c>key</c>, <c>proof</c>}: a known device reconnects without the provider.</item>
/// </list>
/// The proof is the device key's ECDSA signature over <see cref="PortalHandshake.DeviceProof"/> of this connection's
/// binding, so it cannot be replayed on another connection.
/// </summary>
public sealed class PortalSignInHandler(PortalDirectory directory, IPortalIdentityExchange exchange,
    Func<Guid, JsonObject, Task<JsonObject>>? api = null, AppLog? log = null, TimeProvider? time = null) : IPortalLinkHandler
{
    public const int MaxSignInAttempts = 5;

    /// <summary>Set on every request handed to the API: the id of the device signed in on this link.</summary>
    public const string DeviceKey = "$device";
    private const string LogSource = "Mod portal";

    private readonly PortalNonces _nonces = new(time);

    public async Task<byte[]?> HandleAsync(PortalLinkContext link, byte[] message, CancellationToken ct)
    {
        JsonObject request;
        try { request = JsonNode.Parse(message) as JsonObject ?? throw new JsonException(); }
        catch (JsonException) { return Encode(Error("That message was not understood."), null); }
        var req = request["req"]?.DeepClone();
        request.Remove("req");
        // The signed-in device, for features that record it (the mod log); never what the device claims.
        request.Remove(DeviceKey);
        if (link.DeviceId is { } deviceId) request[DeviceKey] = deviceId.ToString();
        var op = request["op"] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";
        JsonObject answer;
        try
        {
            answer = op switch
            {
                "ping" => new JsonObject { ["ok"] = true, ["op"] = "pong", ["version"] = PortalRelayClient.ProtocolVersion },
                "providers" => new JsonObject { ["ok"] = true, ["providers"] = Providers(request), ["redirectUri"] = PortalIdentityExchange.RedirectUri },
                "signin" => await SignInAsync(link, request, ct).ConfigureAwait(false),
                "resume" => await ResumeAsync(link, request).ConfigureAwait(false),
                "signout" => SignOut(link),
                _ when link.MemberId is null => SignInRequired("Sign in first."),
                _ when directory.Member(link.MemberId.Value) is null or { Suspended: true } => SignedOut(link, "Your access was removed or paused by the streamer."),
                _ => api is null ? Error($"Unknown request '{op}'.") : await api(link.MemberId.Value, request).ConfigureAwait(false),
            };
        }
        catch (PortalAccessException e)
        {
            answer = Error(e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // One request that fails must not end the mod's session: the error goes back as an answer and the link stays
            // open, so the rest of the portal keeps working (GitHub #36).
            log?.Warn(LogSource, $"A portal request ({(op.Length > 0 ? op : "unknown")}) failed: {e.Message}");
            answer = Error("That did not work. Cuebot logged the details for the streamer.");
        }
        return Encode(answer, req);
    }

    private async Task<JsonObject> SignInAsync(PortalLinkContext link, JsonObject request, CancellationToken ct)
    {
        if (++link.SignInAttempts > MaxSignInAttempts) throw new PortalAccessException("Too many sign-in attempts. Reload the page and try again.");
        var provider = PortalIdentityExchange.Parse(Str(request, "provider")) ?? throw new PortalAccessException("Pick Google, Twitch or Discord to sign in.");
        var (key, name) = ProvenDevice(link, request);
        var invite = Str(request, "invite");
        var identity = request.ContainsKey("idToken")
            ? await VerifyIdTokenAsync(provider, request, invite, ct).ConfigureAwait(false)
            : await exchange.ExchangeAsync(provider, Str(request, "code"), Str(request, "verifier"), ct).ConfigureAwait(false);

        var (member, device) = invite.Length > 0 && !directory.IsMember(identity)
            ? directory.RedeemInvite(invite, identity, key, name)
            : directory.SignIn(identity, key, name);
        log?.Info(LogSource, $"{member.Name} signed in with {provider} on \"{device.Name}\".");
        return await WelcomeAsync(link, member, device).ConfigureAwait(false);
    }

    private JsonArray Providers(JsonObject request)
    {
        var idToken = request["flows"] is JsonArray flows && flows.Any(f => f is JsonValue v && v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() == "id_token");
        var providers = exchange.Describe(idToken);
        foreach (var provider in providers.OfType<JsonObject>().Where(p => Str(p, "flow") == "id_token")) provider["nonce"] = _nonces.Issue();
        return providers;
    }

    private async Task<ProviderIdentity> VerifyIdTokenAsync(IdentityProvider provider, JsonObject request, string invite, CancellationToken ct)
    {
        var verifier = Str(request, "verifier");
        if (verifier.Length is < 43 or > 128 || !verifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new PortalAccessException("The sign-in is not valid.");
        var nonce = Str(request, "nonce");
        if (_nonces.IssuedAt(nonce) is not { } issued) throw Stale();
        var bound = PortalNonces.Bind(directory.Identity.Fingerprint, PortalIdentityExchange.Id(provider), nonce, verifier, invite);
        var identity = await exchange.VerifyIdTokenAsync(provider, Str(request, "idToken"), bound, issued, ct).ConfigureAwait(false);
        // Only now: a token that does not verify cannot use up someone's sign-in.
        return _nonces.TryUse(nonce) ? identity : throw Stale();
    }

    private static PortalAccessException Stale() => new("This sign-in took too long or was already used. Start it again.");

    private async Task<JsonObject> ResumeAsync(PortalLinkContext link, JsonObject request)
    {
        var (key, _) = ProvenDevice(link, request);
        if (directory.Resume(key) is not { } found) return SignInRequired("Sign in again to continue.");
        return await WelcomeAsync(link, found.Member, found.Device).ConfigureAwait(false);
    }

    private JsonObject SignOut(PortalLinkContext link)
    {
        if (link.MemberId is { } m && link.DeviceId is { } d) directory.RemoveDevice(m, d);
        link.MemberId = null;
        link.DeviceId = null;
        return new JsonObject { ["ok"] = true };
    }

    private JsonObject SignedOut(PortalLinkContext link, string message)
    {
        link.MemberId = null;
        link.DeviceId = null;
        return SignInRequired(message);
    }

    private async Task<JsonObject> WelcomeAsync(PortalLinkContext link, PortalMember member, PortalDevice device)
    {
        link.MemberId = member.Id;
        link.DeviceId = device.Id;
        var me = api is null ? new JsonObject { ["ok"] = true, ["name"] = member.Name, ["role"] = directory.RoleOf(member)?.Name ?? "" }
            : await api(member.Id, new JsonObject { ["op"] = "me" }).ConfigureAwait(false);
        me["op"] = "welcome";
        me["device"] = device.Id.ToString();
        return me;
    }

    /// <summary>The device's public key, after checking its proof for this connection.</summary>
    private static (byte[] Key, string Name) ProvenDevice(PortalLinkContext link, JsonObject request)
    {
        if (request["device"] is not JsonObject device) throw new PortalAccessException("The device key is missing.");
        byte[] key, proof;
        try
        {
            key = PortalKeys.FromBase64Url(Str(device, "key"));
            proof = PortalKeys.FromBase64Url(Str(device, "proof"));
        }
        catch (FormatException)
        {
            throw new PortalAccessException("The device key is not valid.");
        }
        if (!PortalKeys.Verify(key, PortalHandshake.DeviceProof(link.Binding), proof))
            throw new PortalAccessException("This device could not prove its key. Reload the page.");
        return (key, Str(device, "name"));
    }

    private static JsonObject Error(string message) => new() { ["ok"] = false, ["error"] = message };

    private static JsonObject SignInRequired(string message) => new() { ["ok"] = false, ["error"] = message, ["signIn"] = true };

    private static byte[] Encode(JsonObject answer, JsonNode? req)
    {
        if (req is not null) answer["req"] = req;
        return JsonSerializer.SerializeToUtf8Bytes(answer);
    }

    private static string Str(JsonObject o, string name) =>
        o[name] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";
}
