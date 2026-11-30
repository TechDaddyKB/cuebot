using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Cuebot.Update.Release;

/// <summary>Signed data that does not verify or does not say what it should: never used, never worked around.</summary>
public sealed class UpdateTrustException(string message) : Exception(message);

/// <summary>
/// Detached Ed25519 signatures. What is signed is a line naming what the file is (a release of one version on one channel,
/// or one channel's index) followed by the file's exact bytes, so a signed file can never be passed off as another one.
/// A <c>.sig</c> file is the base64 of the 64-byte signature.
/// </summary>
public static class UpdateSignature
{
    public const int PublicKeyBytes = 32;
    public const int PrivateKeyBytes = 32;
    public const int SignatureBytes = 64;

    public static string ReleaseContext(string channel, string version) => $"cuebot-release 1 {channel} {version}\n";

    public static string IndexContext(string channel) => $"cuebot-index 1 {channel}\n";

    /// <summary><c>SHA256SUMS</c> is signed as it is, so that people can check it with openssl.</summary>
    public const string SumsContext = "";

    public static bool Verify(IReadOnlyList<byte[]> publicKeys, string context, byte[] content, string signature)
    {
        byte[] sig;
        try { sig = Convert.FromBase64String(signature.Trim()); }
        catch (FormatException) { return false; }
        if (sig.Length != SignatureBytes) return false;
        var message = Message(context, content);
        foreach (var key in publicKeys)
        {
            try
            {
                var verifier = new Ed25519Signer();
                verifier.Init(false, new Ed25519PublicKeyParameters(key));
                verifier.BlockUpdate(message, 0, message.Length);
                if (verifier.VerifySignature(sig)) return true;
            }
            catch (ArgumentException) { }   // not a usable public key
        }
        return false;
    }

    public static string Sign(byte[] privateKey, string context, byte[] content)
    {
        var message = Message(context, content);
        var signer = new Ed25519Signer();
        signer.Init(true, new Ed25519PrivateKeyParameters(privateKey));
        signer.BlockUpdate(message, 0, message.Length);
        return Convert.ToBase64String(signer.GenerateSignature());
    }

    public static byte[] NewPrivateKey() => RandomNumberGenerator.GetBytes(PrivateKeyBytes);

    public static byte[] PublicKeyOf(byte[] privateKey) => new Ed25519PrivateKeyParameters(privateKey).GeneratePublicKey().GetEncoded();

    /// <summary>The start of the public key's SHA-256: enough to tell keys apart in a log.</summary>
    public static string Fingerprint(byte[] publicKey) => Convert.ToHexStringLower(SHA256.HashData(publicKey))[..16];

    private static byte[] Message(string context, byte[] content) => [.. Encoding.UTF8.GetBytes(context), .. content];
}
