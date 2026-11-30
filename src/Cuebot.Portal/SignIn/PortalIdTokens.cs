using System.Security.Cryptography;
using System.Text.Json;
using Cuebot.Portal.Crypto;
using Cuebot.Portal.Members;

namespace Cuebot.Portal.SignIn;

/// <summary>
/// Checks a provider's OpenID Connect ID token: RS256 only, signed with a key the provider publishes, from that
/// provider, for our app, current, and carrying the nonce this sign-in was started with. No client secret is involved.
/// <list type="bullet">
/// <item>Google: https://developers.google.com/identity/openid-connect/openid-connect (issuer, audience, expiry, nonce)
/// and https://accounts.google.com/.well-known/openid-configuration (<c>id_token</c> response type, fragment, RS256).</item>
/// <item>Twitch: https://dev.twitch.tv/docs/authentication/getting-tokens-oidc/ (implicit flow with <c>id_token</c>,
/// claims, nonce) and https://id.twitch.tv/oauth2/.well-known/openid-configuration.</item>
/// </list>
/// Both read 2026-11-29.
/// </summary>
public sealed class PortalIdTokens(HttpClient http, TimeProvider? time = null)
{
    public const int MaxTokenLength = 8 * 1024;

    /// <summary>How far this PC's clock may be off.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>The soonest the keys are fetched again for a key ID Cuebot does not know.</summary>
    public static readonly TimeSpan RefetchInterval = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DefaultKeyLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan MaxKeyLifetime = TimeSpan.FromHours(24);
    private const int MaxKeysLength = 256 * 1024;
    private const int MinKeyBits = 2048;

    private sealed class KeySet
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public Dictionary<string, RSAParameters> Keys { get; set; } = [];
        public DateTimeOffset Expires { get; set; }
        public DateTimeOffset NextFetch { get; set; }
    }

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<IdentityProvider, KeySet> _keySets =
        Enum.GetValues<IdentityProvider>().ToDictionary(p => p, _ => new KeySet());

    /// <summary>
    /// The token's claims, once everything about it is checked. <paramref name="startedAt"/> is when Cuebot issued the
    /// nonce: a token made before that is refused.
    /// </summary>
    public async Task<JsonElement> VerifyAsync(IdentityProvider provider, string token, string keysUrl, IReadOnlyCollection<string> issuers,
        string clientId, string nonce, DateTimeOffset startedAt, CancellationToken ct)
    {
        if (clientId.Length == 0 || nonce.Length == 0 || token.Length is 0 or > MaxTokenLength) throw Invalid(provider);
        var parts = token.Split('.');
        if (parts.Length != 3) throw Invalid(provider);

        var header = Json(provider, parts[0]);
        // Never "none", an HMAC (whose "secret" would be the public key) or anything else a token asks for.
        if (Str(header, "alg") != "RS256" || header.TryGetProperty("crit", out _)) throw Invalid(provider);
        if (Str(header, "kid") is not { Length: > 0 and <= 256 } kid) throw Invalid(provider);

        var key = await KeyAsync(provider, keysUrl, kid, ct).ConfigureAwait(false) ?? throw Invalid(provider);
        using (var rsa = RSA.Create(key))
        {
            var signed = PortalKeys.Utf8(parts[0] + "." + parts[1]);
            if (!rsa.VerifyData(signed, Bytes(provider, parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) throw Invalid(provider);
        }

        var claims = Json(provider, parts[1]);
        if (!issuers.Contains(Str(claims, "iss"))) throw Invalid(provider);
        if (!IsAudience(claims, clientId)) throw Invalid(provider);
        if (claims.TryGetProperty("azp", out _) && Str(claims, "azp") != clientId) throw Invalid(provider);
        if (!CryptographicOperations.FixedTimeEquals(PortalKeys.Utf8(Str(claims, "nonce")), PortalKeys.Utf8(nonce))) throw Invalid(provider);

        var now = _time.GetUtcNow();
        if (Time(claims, "exp") is not { } expires || Time(claims, "iat") is not { } issued) throw Invalid(provider);
        if (expires <= now - ClockSkew || issued > now + ClockSkew || issued < startedAt - ClockSkew)
            throw new PortalAccessException($"The sign-in from {provider} has expired. Start it again. If this keeps happening, the clock on the streamer's computer may be wrong.");
        return claims;
    }

    private async Task<RSAParameters?> KeyAsync(IdentityProvider provider, string url, string kid, CancellationToken ct)
    {
        var set = _keySets[provider];
        await set.Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var now = _time.GetUtcNow();
            var fresh = now < set.Expires;
            if (fresh && set.Keys.TryGetValue(kid, out var known)) return known;
            // Too soon to ask again: keys that still count do not have this one, and expired keys are not used.
            if (now < set.NextFetch)
                return fresh ? null : throw Unreachable(provider);
            set.NextFetch = now + RetryInterval;
            var (keys, lifetime) = await FetchAsync(provider, url).ConfigureAwait(false);
            (set.Keys, set.Expires, set.NextFetch) = (keys, now + lifetime, now + RefetchInterval);
            return keys.TryGetValue(kid, out var found) ? found : null;
        }
        finally
        {
            set.Gate.Release();
        }
    }

    private async Task<(Dictionary<string, RSAParameters> Keys, TimeSpan Lifetime)> FetchAsync(IdentityProvider provider, string url)
    {
        // Not the device's own token: one that disconnects must not spoil the fetch for the others waiting for it.
        using var timeout = new CancellationTokenSource(FetchTimeout);
        if (!IsHttps(new Uri(url))) throw Unreachable(provider);
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || !IsHttps(response.RequestMessage?.RequestUri)) throw Unreachable(provider);
            await response.Content.LoadIntoBufferAsync(MaxKeysLength, timeout.Token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false));
            var keys = new Dictionary<string, RSAParameters>(StringComparer.Ordinal);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("keys", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var jwk in list.EnumerateArray())
                    if (ReadKey(jwk) is { } key) keys[key.Kid] = key.Parameters;
            if (keys.Count == 0) throw Unreachable(provider);
            var lifetime = response.Headers.CacheControl?.MaxAge ?? DefaultKeyLifetime;
            return (keys, lifetime < RefetchInterval ? RefetchInterval : lifetime > MaxKeyLifetime ? MaxKeyLifetime : lifetime);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException)
        {
            throw Unreachable(provider);
        }
    }

    private static (string Kid, RSAParameters Parameters)? ReadKey(JsonElement jwk)
    {
        if (jwk.ValueKind != JsonValueKind.Object || Str(jwk, "kty") != "RSA" || Str(jwk, "kid") is not { Length: > 0 } kid) return null;
        if (Str(jwk, "use") is not ("" or "sig") || Str(jwk, "alg") is not ("" or "RS256")) return null;
        try
        {
            var parameters = new RSAParameters { Modulus = PortalKeys.FromBase64Url(Str(jwk, "n")), Exponent = PortalKeys.FromBase64Url(Str(jwk, "e")) };
            using var rsa = RSA.Create(parameters);
            return rsa.KeySize >= MinKeyBits ? (kid, parameters) : null;
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Exactly our app: a token meant for others too is not accepted.</summary>
    private static bool IsAudience(JsonElement claims, string clientId) => claims.TryGetProperty("aud", out var aud) && aud.ValueKind switch
    {
        JsonValueKind.String => aud.GetString() == clientId,
        JsonValueKind.Array => aud.GetArrayLength() == 1 && aud[0].ValueKind == JsonValueKind.String && aud[0].GetString() == clientId,
        _ => false,
    };

    private static DateTimeOffset? Time(JsonElement claims, string name) =>
        claims.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var seconds) && seconds is > 0 and < 253402300799
            ? DateTimeOffset.UnixEpoch.AddSeconds(Math.Floor(seconds)) : null;

    private static JsonElement Json(IdentityProvider provider, string part)
    {
        try
        {
            using var document = JsonDocument.Parse(Bytes(provider, part), new JsonDocumentOptions { AllowDuplicateProperties = false });
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : throw Invalid(provider);
        }
        catch (JsonException)
        {
            throw Invalid(provider);
        }
    }

    private static byte[] Bytes(IdentityProvider provider, string part)
    {
        try { return PortalKeys.FromBase64Url(part); }
        catch (FormatException) { throw Invalid(provider); }
    }

    internal static string Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static bool IsHttps(Uri? url) => url?.Scheme == Uri.UriSchemeHttps;

    private static PortalAccessException Invalid(IdentityProvider provider) =>
        new($"{provider}'s sign-in could not be verified. Start the sign-in again.");

    private static PortalAccessException Unreachable(IdentityProvider provider) =>
        new($"Cuebot could not reach {provider} to check the sign-in. Try again in a moment.");
}
