using System.Security.Cryptography;
using System.Text;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>Ids made from others: the same on every read, and not to be turned back.</summary>
internal static class SourceProfileIds
{
    public static Guid Derive(string profile, string text) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"cuebot-source\n{profile}\n{text}")).AsSpan(0, 16));
}
