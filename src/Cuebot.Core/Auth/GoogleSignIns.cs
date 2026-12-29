using System.Text.Json;
using Cuebot.Core.Profiles;

namespace Cuebot.Core.Auth;

/// <summary>
/// Whether Cuebot may take its access away at Google when someone signs out. Google ends every sign-in of the same Google
/// account in the same Google Cloud project at once, for all its clients
/// (https://developers.google.com/identity/protocols/oauth2/native-app#tokenrevoke), and YouTube (broadcaster and bot),
/// Google Drive and every streamer profile normally share one project. Cuebot cannot tell whether two sign-ins use the
/// same Google account (a brand channel says nothing about it), so any other sign-in counts.
/// </summary>
public static class GoogleSignIns
{
    /// <summary>Where a person takes Cuebot's access away themselves.</summary>
    public const string ConnectionsPage = "https://myaccount.google.com/connections";

    /// <summary>Shown after a sign-out that left the access at Google in place.</summary>
    public const string AccessKept =
        "Cuebot forgot this sign-in, but Cuebot is still listed in your Google account. Removing it there could also sign out " +
        "your other Google sign-ins in Cuebot (YouTube, the bot, Google Drive or another profile). To remove it yourself, open " +
        ConnectionsPage + ".";

    /// <summary>
    /// True when a settings file in <paramref name="dataFolder"/> (Google Drive's, or YouTube's of any profile) other than
    /// <paramref name="except"/> holds a Google sign-in, or cannot be read. Secrets are not needed: a stored one leaves a
    /// reference in the file.
    /// </summary>
    public static bool AnyStored(string dataFolder, string except)
    {
        try
        {
            var skip = Path.GetFullPath(except);
            var profiles = Path.Combine(dataFolder, ProfileCatalog.FolderName);
            var folders = Directory.Exists(profiles) ? Directory.GetDirectories(profiles) : [];
            return folders.Append(dataFolder).Select(f => Path.Combine(f, "youtube.json"))
                .Any(f => Holds(f, skip, ["broadcaster"], ["bot"]))
                || Holds(Path.Combine(dataFolder, "app.json"), skip, ["backups", "googleDrive"]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return true;   // not known, so nothing may be revoked
        }
    }

    private static bool Holds(string file, string skip, params string[][] accounts)
    {
        if (!File.Exists(file) || Path.GetFullPath(file) == skip) return false;
        using var json = JsonDocument.Parse(File.ReadAllText(file),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return accounts.Any(path => path.Aggregate((JsonElement?)json.RootElement, Child) is { } account
            && (HasText(account, "refreshToken") || HasText(account, "accessToken")));
    }

    private static bool HasText(JsonElement account, string name) =>
        Child(account, name) is { ValueKind: JsonValueKind.String } value && value.GetString()!.Length > 0;

    private static JsonElement? Child(JsonElement? parent, string name)
    {
        if (parent is not { ValueKind: JsonValueKind.Object } o) return null;
        foreach (var property in o.EnumerateObject())
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return property.Value;
        return null;
    }
}
