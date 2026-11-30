namespace Cuebot.Update.Release;

/// <summary>
/// The public keys Cuebot accepts release signatures from, and the only place to set them. Make a key pair with
/// <c>tools/update-key</c> and paste the PUBLIC key it prints (docs/CODE_SIGNING.md, "Update signing key"). While both are
/// empty, Cuebot never installs updates: it only checks GitHub and offers a download link.
/// </summary>
public static class UpdateKeys
{
    /// <summary>The key releases are signed with now: base64 of the 32-byte Ed25519 public key.</summary>
    public const string Current = "EnP/oYcfJTiX/3BXcNb27giSAAlJkpsZnmxZgku1YQE=";

    /// <summary>The key that replaces it one day, so that a rotation is accepted by every Cuebot that already shipped with it.</summary>
    public const string Next = "HmUp+1IITW5qYi1k35zSV8xIIXZmyW3PnH6g0qa3ZEU=";

#if CUEBOT_UPDATE_PROOF
    /// <summary>In every build for the update proof, and looked for in every release (release.yml): there must be none.</summary>
    public const string ProofMarker = "CUEBOT-UPDATE-PROOF";

    /// <summary>Only the proof's throwaway key: such a build accepts no real release, and no real Cuebot its releases.</summary>
    public static IReadOnlyList<byte[]> BuiltIn { get; } = Parse(System.Reflection.CustomAttributeExtensions
        .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(UpdateKeys).Assembly).First(a => a.Key == ProofMarker).Value ?? "");
#else
    public static IReadOnlyList<byte[]> BuiltIn { get; } = Parse(Current, Next);
#endif

    /// <summary>The valid keys among <paramref name="keys"/>; an empty or malformed one is left out (it can verify nothing).</summary>
    public static IReadOnlyList<byte[]> Parse(params string[] keys)
    {
        var parsed = new List<byte[]>();
        foreach (var key in keys)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            try
            {
                var bytes = Convert.FromBase64String(key.Trim());
                if (bytes.Length == UpdateSignature.PublicKeyBytes && !bytes.All(b => b == 0)) parsed.Add(bytes);
            }
            catch (FormatException) { }
        }
        return parsed;
    }
}
