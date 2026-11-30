using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Auth;
using Cuebot.Portal.Crypto;
using Cuebot.Portal.Members;
using Cuebot.Portal.Relay;
using Cuebot.Portal.SignIn;

namespace Cuebot.Portal.Tests;

/// <summary>Sign-in with OpenID Connect ID tokens: a fake Google and Twitch sign them, everything else is the real thing.</summary>
public sealed class PortalIdTokenTests : IDisposable
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Publishes keys; everything else is a 404, so an accidental code exchange fails.</summary>
    private sealed class Keys : HttpMessageHandler
    {
        public Dictionary<string, RSA> Published { get; } = [];
        public int Fetches { get; private set; }
        public bool Down { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (!request.RequestUri!.AbsolutePath.EndsWith("/keys", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            Fetches++;
            if (Down) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request });
            var list = new JsonArray();
            foreach (var (kid, rsa) in Published)
            {
                var p = rsa.ExportParameters(false);
                list.Add(new JsonObject { ["kty"] = "RSA", ["use"] = "sig", ["alg"] = "RS256", ["kid"] = kid, ["n"] = PortalKeys.Base64Url(p.Modulus), ["e"] = PortalKeys.Base64Url(p.Exponent) });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(new JsonObject { ["keys"] = list }.ToJsonString(), Encoding.UTF8, "application/json"),
                Headers = { CacheControl = new() { MaxAge = TimeSpan.FromHours(6) } },
            });
        }
    }

    private static readonly RSA Key1 = RSA.Create(2048);
    private static readonly RSA Key2 = RSA.Create(2048);

    private static readonly PortalProviderEndpoints Endpoints = PortalProviderEndpoints.Default with
    {
        GoogleKeys = "https://g.test/keys",
        TwitchKeys = "https://t.test/keys",
        GoogleToken = "https://g.test/token",
        TwitchToken = "https://t.test/token",
    };

    private static readonly PortalProviderApps WithSecrets = new(new("gid", "gsecret", true), new("tid", "tsecret", true), new("did", "", true));
    private static readonly PortalProviderApps NoSecrets = new(new("gid", "", true), new("tid", "", true), new("did", "", true));
    private static readonly string Verifier = new('v', 64);

    private readonly Clock _clock = new();
    private readonly Keys _keys = new();
    private readonly PortalDirectory _dir;
    private readonly PortalSignInHandler _handler;
    private readonly ECDsa _device = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public PortalIdTokenTests()
    {
        _keys.Published["k1"] = Key1;
        _dir = new PortalDirectory(new PortalSettings(), () => { }, _clock);
        _handler = Handler(NoSecrets);
    }

    public void Dispose() => _device.Dispose();

    private PortalSignInHandler Handler(PortalProviderApps apps, PortalDirectory? dir = null) =>
        new(dir ?? _dir, new PortalIdentityExchange(new HttpClient(_keys, disposeHandler: false), apps, Endpoints, _clock, preferIdTokens: true), time: _clock);

    private static PortalLinkContext NewLink() => new(7, RandomNumberGenerator.GetBytes(32));

    private static async Task<JsonObject> Send(PortalSignInHandler handler, PortalLinkContext link, JsonObject request) =>
        (JsonObject)JsonNode.Parse((await handler.HandleAsync(link, JsonSerializer.SerializeToUtf8Bytes(request), CancellationToken.None))!)!;

    private static async Task<JsonObject> Offered(PortalSignInHandler handler, string provider = "google", PortalLinkContext? link = null)
    {
        var answer = await Send(handler, link ?? NewLink(), new JsonObject { ["op"] = "providers", ["flows"] = new JsonArray("id_token") });
        return (JsonObject)answer["providers"]!.AsArray().Single(p => (string?)p!["id"] == provider)!;
    }

    private async Task<string> Nonce(string provider = "google") => (string)(await Offered(_handler, provider))["nonce"]!;

    private JsonObject Claims(string nonce, string invite = "", string provider = "google", string? verifier = null) => new()
    {
        ["iss"] = provider == "google" ? "https://accounts.google.com" : "https://id.twitch.tv/oauth2",
        ["aud"] = provider == "google" ? "gid" : "tid",
        ["azp"] = provider == "google" ? "gid" : "tid",
        ["sub"] = provider == "google" ? "1001" : "555",
        ["iat"] = _clock.Now.ToUnixTimeSeconds(),
        ["exp"] = _clock.Now.AddHours(1).ToUnixTimeSeconds(),
        ["nonce"] = PortalNonces.Bind(_dir.Identity.Fingerprint, provider, nonce, verifier ?? Verifier, invite),
        ["email"] = "mod@example.com",
        ["email_verified"] = true,
        ["name"] = "Mod One",
        ["preferred_username"] = "ModOne",
    };

    private static string Token(JsonObject claims, RSA? key = null, string kid = "k1", string alg = "RS256", Func<byte[], byte[]>? sign = null)
    {
        static string Part(string json) => PortalKeys.Base64Url(Encoding.UTF8.GetBytes(json));
        var head = Part(new JsonObject { ["alg"] = alg, ["typ"] = "JWT", ["kid"] = kid }.ToJsonString()) + "." + Part(claims.ToJsonString());
        var bytes = Encoding.ASCII.GetBytes(head);
        return head + "." + PortalKeys.Base64Url(sign?.Invoke(bytes) ?? (key ?? Key1).SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private async Task<JsonObject> SignIn(string nonce, string token, string? invite = null, string provider = "google", string? verifier = null,
        PortalLinkContext? link = null, PortalSignInHandler? handler = null)
    {
        link ??= NewLink();
        var request = new JsonObject
        {
            ["op"] = "signin", ["provider"] = provider, ["idToken"] = token, ["nonce"] = nonce, ["verifier"] = verifier ?? Verifier,
            ["device"] = new JsonObject
            {
                ["key"] = PortalKeys.Base64Url(PortalKeys.RawPublicKey(_device.ExportParameters(false))),
                ["name"] = "Chrome on Windows",
                ["proof"] = PortalKeys.Base64Url(_device.SignData(PortalHandshake.DeviceProof(link.Binding), HashAlgorithmName.SHA256)),
            },
        };
        if (invite is not null) request["invite"] = invite;
        return await Send(handler ?? _handler, link, request);
    }

    private string Invite(InviteLock? l = null) => _dir.CreateInvite(DefaultRoles.StandardModId, inviteLock: l).Secret;

    /// <summary>Signs in with a token that has one thing wrong, then shows the same sign-in works without it.</summary>
    private async Task Refuses(Func<string, string, string> broken)
    {
        var invite = Invite();
        var nonce = await Nonce();
        var answer = await SignIn(nonce, broken(nonce, invite), invite);
        Assert.False((bool)answer["ok"]!);
        Assert.Empty(_dir.Members);
        Assert.Single(_dir.Invites);
        // The refused token used nothing up.
        Assert.True((bool)(await SignIn(nonce, Token(Claims(nonce, invite)), invite))["ok"]!);
    }

    [Fact]
    public async Task Google_signs_in_by_invite_without_a_secret()
    {
        var invite = Invite(new InviteLock { Provider = IdentityProvider.Google, Value = "mod@example.com" });
        var nonce = await Nonce();
        var answer = await SignIn(nonce, Token(Claims(nonce, invite)), invite);
        Assert.True((bool)answer["ok"]!, answer.ToJsonString());
        var member = Assert.Single(_dir.Members);
        Assert.Equal((IdentityProvider.Google, "1001", "Mod One"), (member.Provider, member.ProviderUserId, member.Name));
    }

    [Fact]
    public async Task Twitch_signs_in_by_invite_without_a_secret()
    {
        var invite = Invite(new InviteLock { Provider = IdentityProvider.Twitch, Value = "modone" });
        var nonce = await Nonce("twitch");
        var answer = await SignIn(nonce, Token(Claims(nonce, invite, "twitch")), invite, "twitch");
        Assert.True((bool)answer["ok"]!, answer.ToJsonString());
        var member = Assert.Single(_dir.Members);
        Assert.Equal((IdentityProvider.Twitch, "555", "ModOne"), (member.Provider, member.ProviderUserId, member.Name));
    }

    [Fact]
    public async Task A_member_who_joined_with_a_code_is_the_same_member_with_an_id_token()
    {
        foreach (var (provider, id) in new[] { (IdentityProvider.Google, "1001"), (IdentityProvider.Twitch, "555") })
        {
            var name = PortalIdentityExchange.Id(provider);
            _dir.RedeemInvite(Invite(), new ProviderIdentity(provider, id, "old", "Old name"), PortalKeys.RawPublicKey(_device.ExportParameters(false)), "Old device");
            var nonce = await Nonce(name);
            var answer = await SignIn(nonce, Token(Claims(nonce, provider: name)), provider: name);
            Assert.True((bool)answer["ok"]!, answer.ToJsonString());
        }
        Assert.Equal(2, _dir.Members.Count);
    }

    [Fact]
    public Task Refuses_a_bad_signature() => Refuses((n, i) => Token(Claims(n, i), key: Key2));

    [Fact]
    public Task Refuses_claims_changed_after_signing() => Refuses((n, i) =>
    {
        var real = Token(Claims(n, i)).Split('.');
        var claims = Claims(n, i);
        claims["sub"] = "2002";
        return $"{real[0]}.{Token(claims).Split('.')[1]}.{real[2]}";
    });

    [Theory]
    [InlineData("none")]
    [InlineData("None")]
    [InlineData("HS256")]
    [InlineData("RS384")]
    [InlineData("ES256")]
    [InlineData("")]
    public Task Refuses_any_algorithm_but_RS256(string alg) => Refuses((n, i) => Token(Claims(n, i), alg: alg));

    [Fact]
    public Task Refuses_an_unsigned_token() => Refuses((n, i) => Token(Claims(n, i), alg: "none", sign: _ => []));

    [Fact]
    public Task Refuses_an_HMAC_keyed_with_the_public_key() => Refuses((n, i) =>
        Token(Claims(n, i), alg: "HS256", sign: b => HMACSHA256.HashData(Key1.ExportSubjectPublicKeyInfo(), b)));

    public static TheoryData<string, string?> WrongClaims => new()
    {
        { "aud", "\"someone-else\"" }, { "aud", "[\"gid\",\"someone-else\"]" }, { "aud", "[]" }, { "aud", null }, { "azp", "\"someone-else\"" }, { "azp", "7" },
        { "iss", "\"https://evil.example\"" }, { "iss", "\"https://id.twitch.tv/oauth2\"" }, { "iss", "\"https://accounts.google.com.evil.example\"" }, { "iss", null },
        { "exp", null }, { "exp", "\"9999999999\"" }, { "exp", "1e300" }, { "iat", null }, { "nonce", null }, { "nonce", "\"\"" }, { "nonce", "\"other\"" }, { "sub", null }, { "sub", "\"\"" },
    };

    [Theory]
    [MemberData(nameof(WrongClaims))]
    public Task Refuses_wrong_or_missing_claims(string claim, string? json) => Refuses((n, i) =>
    {
        var claims = Claims(n, i);
        claims.Remove(claim);
        if (json is not null) claims[claim] = JsonNode.Parse(json);
        return Token(claims);
    });

    [Theory]
    [InlineData("exp", -301)]
    [InlineData("iat", 301)]
    [InlineData("iat", -301)] // made before this sign-in began
    public Task Refuses_a_token_that_is_not_current(string claim, int seconds) => Refuses((n, i) =>
    {
        var claims = Claims(n, i);
        claims[claim] = _clock.Now.AddSeconds(seconds).ToUnixTimeSeconds();
        return Token(claims);
    });

    [Fact]
    public async Task Allows_a_clock_that_is_a_little_off()
    {
        var invite = Invite();
        var nonce = await Nonce();
        var claims = Claims(nonce, invite);
        claims["iat"] = _clock.Now.AddSeconds(200).ToUnixTimeSeconds();
        claims["exp"] = _clock.Now.AddSeconds(-200).ToUnixTimeSeconds();
        Assert.True((bool)(await SignIn(nonce, Token(claims), invite))["ok"]!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.b")]
    [InlineData("a.b.c.d")]
    [InlineData("!!.!!.!!")]
    [InlineData("W10.W10.W10")]
    public Task Refuses_garbage(string token) => Refuses((_, _) => token);

    [Fact]
    public async Task A_nonce_works_once()
    {
        var nonce = await Nonce();
        var invite = Invite();
        var token = Token(Claims(nonce, invite));
        Assert.True((bool)(await SignIn(nonce, token, invite))["ok"]!);
        var again = await SignIn(nonce, token, invite);
        Assert.False((bool)again["ok"]!);
        Assert.Contains("already used", (string?)again["error"]);
        // Nor when the same bytes are written another way.
        Assert.False((bool)(await SignIn(nonce + "=", token, invite))["ok"]!);
    }

    [Fact]
    public async Task A_nonce_expires()
    {
        var nonce = await Nonce();
        var invite = Invite();
        _clock.Now += PortalNonces.Lifetime + TimeSpan.FromSeconds(1);
        var answer = await SignIn(nonce, Token(Claims(nonce, invite)), invite);
        Assert.Contains("too long", (string?)answer["error"]);
        Assert.Empty(_dir.Members);
    }

    [Fact]
    public async Task A_nonce_Cuebot_did_not_issue_is_refused()
    {
        var invite = Invite();
        var made = PortalKeys.Base64Url(RandomNumberGenerator.GetBytes(56));
        Assert.False((bool)(await SignIn(made, Token(Claims(made, invite)), invite))["ok"]!);
        // One from another running Cuebot (or this one before a restart).
        var other = (string)(await Offered(Handler(NoSecrets)))["nonce"]!;
        Assert.False((bool)(await SignIn(other, Token(Claims(other, invite)), invite))["ok"]!);
        Assert.Empty(_dir.Members);
    }

    [Fact]
    public async Task A_token_from_another_session_is_refused()
    {
        // Someone who caught another device's token, with a fresh nonce of their own, or with that device's nonce but not its verifier.
        var invite = Invite();
        var theirs = await Nonce();
        var token = Token(Claims(theirs, invite));
        Assert.False((bool)(await SignIn(await Nonce(), token, invite))["ok"]!);
        Assert.False((bool)(await SignIn(theirs, token, invite, verifier: new string('w', 64)))["ok"]!);
        Assert.Empty(_dir.Members);
        // The device that started it still gets in.
        Assert.True((bool)(await SignIn(theirs, token, invite))["ok"]!);
    }

    [Fact]
    public async Task A_token_is_for_one_invite_and_one_provider()
    {
        var mine = Invite();
        var other = Invite();
        var nonce = await Nonce();
        Assert.False((bool)(await SignIn(nonce, Token(Claims(nonce, mine)), other))["ok"]!);
        Assert.False((bool)(await SignIn(nonce, Token(Claims(nonce, mine)), mine, provider: "twitch"))["ok"]!);
        Assert.Empty(_dir.Members);
        Assert.Equal(2, _dir.Invites.Count);
    }

    [Fact]
    public async Task A_token_another_streamers_Cuebot_obtained_is_refused()
    {
        // The other Cuebot asks this one for a nonce and has the mod sign in with it. The mod's device binds it to the
        // key it pinned, which is the other Cuebot's.
        var invite = Invite();
        var nonce = await Nonce();
        using var elsewhere = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var claims = Claims(nonce, invite);
        claims["nonce"] = PortalNonces.Bind(PortalKeys.Fingerprint(PortalKeys.RawPublicKey(elsewhere.ExportParameters(false))), "google", nonce, Verifier, invite);
        Assert.False((bool)(await SignIn(nonce, Token(claims), invite))["ok"]!);
        // And the plain nonce is not enough.
        claims["nonce"] = nonce;
        Assert.False((bool)(await SignIn(nonce, Token(claims), invite))["ok"]!);
        Assert.Empty(_dir.Members);
    }

    [Fact]
    public async Task A_short_verifier_is_refused()
    {
        var invite = Invite();
        var nonce = await Nonce();
        Assert.False((bool)(await SignIn(nonce, Token(Claims(nonce, invite, verifier: "short")), invite, verifier: "short"))["ok"]!);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("\"false\"")]
    [InlineData("1")]
    [InlineData(null)]
    public async Task An_unverified_email_does_not_open_a_locked_invite(string? verified)
    {
        var invite = Invite(new InviteLock { Provider = IdentityProvider.Google, Value = "mod@example.com" });
        var nonce = await Nonce();
        var claims = Claims(nonce, invite);
        claims.Remove("email_verified");
        if (verified is not null) claims["email_verified"] = JsonNode.Parse(verified);
        var answer = await SignIn(nonce, Token(claims), invite);
        Assert.Contains("different Google account", (string?)answer["error"]);
        Assert.Empty(_dir.Members);
    }

    [Fact]
    public async Task A_Twitch_name_in_another_script_does_not_open_or_use_up_a_locked_invite()
    {
        var invite = Invite(new InviteLock { Provider = IdentityProvider.Twitch, Value = "modone" });
        var nonce = await Nonce("twitch");
        var claims = Claims(nonce, invite, "twitch");
        claims["preferred_username"] = "モッド";
        var answer = await SignIn(nonce, Token(claims), invite, "twitch");
        Assert.Contains("could not check your Twitch name", (string?)answer["error"]);
        Assert.Single(_dir.Invites);
    }

    [Fact]
    public async Task Keys_are_cached_and_an_unknown_key_refetches_them_at_most_once_a_minute()
    {
        var invite = Invite();
        async Task<JsonObject> Join(string kid, RSA key)
        {
            var nonce = await Nonce();
            return await SignIn(nonce, Token(Claims(nonce, invite), key, kid), invite);
        }

        Assert.True((bool)(await Join("k1", Key1))["ok"]!);
        // A member signs in again, with the same cached keys.
        Assert.True((bool)(await Join("k1", Key1))["ok"]!);
        Assert.Equal(1, _keys.Fetches);
        // Unknown right after a fetch: not asked again.
        Assert.False((bool)(await Join("k2", Key2))["ok"]!);
        Assert.Equal(1, _keys.Fetches);
        // The provider rotates its keys.
        _keys.Published["k2"] = Key2;
        _clock.Now += PortalIdTokens.RefetchInterval;
        Assert.True((bool)(await Join("k2", Key2))["ok"]!);
        Assert.Equal(2, _keys.Fetches);
        Assert.False((bool)(await Join("k3", Key2))["ok"]!);
        Assert.Equal(2, _keys.Fetches);
        // A key the provider withdrew stops working once the cache is over.
        _keys.Published.Remove("k1");
        _clock.Now += TimeSpan.FromHours(6);
        Assert.False((bool)(await Join("k1", Key1))["ok"]!);
        Assert.Equal(3, _keys.Fetches);
    }

    [Fact]
    public async Task Without_the_keys_nobody_gets_in()
    {
        _keys.Down = true;
        var invite = Invite();
        var nonce = await Nonce();
        var answer = await SignIn(nonce, Token(Claims(nonce, invite)), invite);
        Assert.Contains("could not reach Google", (string?)answer["error"]);
        _keys.Down = false;
        _clock.Now += TimeSpan.FromSeconds(10);
        Assert.True((bool)(await SignIn(nonce, Token(Claims(nonce, invite)), invite))["ok"]!);
    }

    [Fact]
    public async Task Keys_come_over_https_only_and_weak_ones_do_not_count()
    {
        var plain = new PortalSignInHandler(_dir, new PortalIdentityExchange(new HttpClient(_keys, disposeHandler: false), NoSecrets,
            Endpoints with { GoogleKeys = "http://g.test/keys" }, _clock), time: _clock);
        var invite = Invite();
        var nonce = (string)(await Offered(plain))["nonce"]!;
        Assert.False((bool)(await SignIn(nonce, Token(Claims(nonce, invite)), invite, handler: plain))["ok"]!);
        Assert.Equal(0, _keys.Fetches);

        using var weak = RSA.Create(1024);
        _keys.Published["weak"] = weak;
        nonce = await Nonce();
        Assert.False((bool)(await SignIn(nonce, Token(Claims(nonce, invite), weak, "weak"), invite))["ok"]!);
    }

    [Fact]
    public async Task A_device_that_can_gets_the_id_token_flow()
    {
        foreach (var handler in new[] { _handler, Handler(WithSecrets) })
        {
            var google = await Offered(handler);
            Assert.Equal("id_token", (string?)google["flow"]);
            Assert.False((bool)google["pkce"]!);
            var query = new Uri((string)google["authorize"]!).Query;
            Assert.Contains("response_type=id_token&client_id=gid", query);
            Assert.Contains("scope=openid%20email%20profile", query);
            var twitch = await Offered(handler, "twitch");
            Assert.Contains("response_type=id_token&client_id=tid", (string)twitch["authorize"]!);
            Assert.Contains("scope=openid&", (string)twitch["authorize"]!);
            Assert.Contains("claims=%7B%22id_token%22%3A%7B%22preferred_username%22%3Anull%7D%7D", (string)twitch["authorize"]!);
            Assert.NotEqual((string?)google["nonce"], (string?)twitch["nonce"]);
            var discord = await Offered(handler, "discord");
            Assert.False(discord.ContainsKey("nonce") || discord.ContainsKey("flow"));
            Assert.Contains("response_type=code", (string)discord["authorize"]!);
        }
    }

    [Fact]
    public async Task A_build_with_the_secrets_keeps_codes_until_ID_tokens_are_switched_on()
    {
        var handler = new PortalSignInHandler(_dir, new PortalIdentityExchange(new HttpClient(_keys, disposeHandler: false), WithSecrets,
            Endpoints, _clock, preferIdTokens: false), time: _clock);
        foreach (var provider in new[] { "google", "twitch" })
        {
            var offer = await Offered(handler, provider);
            Assert.False(offer.ContainsKey("flow") || offer.ContainsKey("nonce"));
            Assert.Contains("response_type=code", (string)offer["authorize"]!);
        }
    }

    [Fact]
    public async Task An_older_device_gets_the_code_flow_while_the_build_has_the_secret_and_only_Discord_without()
    {
        async Task<JsonObject[]> Old(PortalSignInHandler handler) =>
            [.. (await Send(handler, NewLink(), new JsonObject { ["op"] = "providers" }))["providers"]!.AsArray().Select(p => (JsonObject)p!)];

        var with = await Old(Handler(WithSecrets));
        Assert.Equal(["google", "twitch", "discord"], with.Select(p => (string)p["id"]!));
        Assert.All(with, p => Assert.Contains("response_type=code", (string)p["authorize"]!));
        Assert.All(with, p => Assert.False(p.ContainsKey("flow") || p.ContainsKey("nonce")));
        Assert.Equal(["discord"], (await Old(_handler)).Select(p => (string)p["id"]!));
        var e = await Assert.ThrowsAsync<PortalAccessException>(() =>
            new PortalIdentityExchange(new HttpClient(_keys, disposeHandler: false), NoSecrets, Endpoints).ExchangeAsync(IdentityProvider.Google, "c", "v", CancellationToken.None));
        Assert.Contains("update the Cuebot app", e.Message);
    }

    [Fact]
    public void The_nonce_binding_is_the_same_in_every_client() =>
        // Also in services/portal/test/flow.test.ts, PortalFlowTest.kt and PortalFlowTests.swift.
        Assert.Equal("8FiWqPvRtjp6Oui-QxweMQElGDk-JRYPO_7sZwvYlek", PortalNonces.Bind(new string('K', 43), "google", "n-1", new string('v', 64), new string('i', 43)));
}
