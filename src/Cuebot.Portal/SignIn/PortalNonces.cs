using System.Buffers.Binary;
using System.Security.Cryptography;
using Cuebot.Portal.Crypto;

namespace Cuebot.Portal.SignIn;

/// <summary>
/// The one-time values Cuebot hands a device that starts an ID-token sign-in. Each is authenticated with a key that
/// lives only as long as this Cuebot runs, so devices that ask for many and never sign in cost no memory; only the ones
/// that were used are remembered, until they would have expired anyway.
/// </summary>
/// <remarks>
/// The provider gets <see cref="Bind"/> of it, not the value itself. That ties the ID token to this Cuebot (the key
/// fingerprint the device pinned from its invite, which a different Cuebot cannot have), to the provider, to the
/// invite, and to the verifier only the device that started the sign-in knows. A token that leaks, or that another
/// streamer's Cuebot obtained from the same mod, is therefore useless here.
/// </remarks>
internal sealed class PortalNonces(TimeProvider? time = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const int TimeBytes = 8, RandomBytes = 16, MacBytes = 32;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly Dictionary<string, DateTimeOffset> _used = new(StringComparer.Ordinal);

    public string Issue()
    {
        var value = new byte[TimeBytes + RandomBytes + MacBytes];
        BinaryPrimitives.WriteInt64BigEndian(value, _time.GetUtcNow().ToUnixTimeMilliseconds());
        RandomNumberGenerator.Fill(value.AsSpan(TimeBytes, RandomBytes));
        HMACSHA256.HashData(_key, value.AsSpan(0, TimeBytes + RandomBytes), value.AsSpan(TimeBytes + RandomBytes));
        return PortalKeys.Base64Url(value);
    }

    /// <summary>When Cuebot issued this value; null when it did not, when it expired or when it was used.</summary>
    public DateTimeOffset? IssuedAt(string nonce)
    {
        byte[] value;
        try { value = PortalKeys.FromBase64Url(nonce); }
        catch (FormatException) { return null; }
        // The same bytes written another way must not count as a second nonce.
        if (value.Length != TimeBytes + RandomBytes + MacBytes || PortalKeys.Base64Url(value) != nonce) return null;
        var mac = HMACSHA256.HashData(_key, value.AsSpan(0, TimeBytes + RandomBytes));
        if (!CryptographicOperations.FixedTimeEquals(mac, value.AsSpan(TimeBytes + RandomBytes))) return null;
        var issued = DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64BigEndian(value));
        var age = _time.GetUtcNow() - issued;
        if (age < TimeSpan.Zero || age > Lifetime) return null;
        lock (_used) return _used.ContainsKey(nonce) ? null : issued;
    }

    /// <summary>Uses the value up; false when it was already used (or is not valid any more).</summary>
    public bool TryUse(string nonce)
    {
        if (IssuedAt(nonce) is not { } issued) return false;
        var now = _time.GetUtcNow();
        lock (_used)
        {
            foreach (var old in _used.Where(u => now - u.Value > Lifetime).Select(u => u.Key).ToList()) _used.Remove(old);
            return _used.TryAdd(nonce, issued);
        }
    }

    /// <summary>
    /// The nonce the device sends the provider: base64url of SHA-256 over these values, one per line. The same in
    /// services/portal/web/flow.ts, the Android app's PortalFlow.kt and the iOS app's PortalFlow.swift.
    /// </summary>
    public static string Bind(string fingerprint, string provider, string nonce, string verifier, string invite) =>
        PortalKeys.Base64Url(SHA256.HashData(PortalKeys.Utf8(string.Join('\n', "cuebot-portal-signin-v1", fingerprint, provider, nonce, verifier, invite))));
}
