using System.Text.Json;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>Notices another bot's profile or backup where a Cuebot or Streamer.bot export is expected.</summary>
internal static class SourceProfileText
{
    /// <summary>A backup opened as text: an archive whose first entries have the known names.</summary>
    public static bool IsBackup(string text) =>
        text.StartsWith("PK\u0003\u0004", StringComparison.Ordinal)
        && (text.Contains(SourceArchive.SettingsExtension, StringComparison.OrdinalIgnoreCase) || text.Contains(SourceArchive.DatabaseExtension, StringComparison.OrdinalIgnoreCase));

    public static bool IsSettings(string json)
    {
        // Cheap look first: a Streamer.bot export of any size is not parsed again.
        if (!json.Contains("\"StreamingPlatformAuthentications\"", StringComparison.Ordinal) && !json.Contains("\"PreMadeChatCommandSettings\"", StringComparison.Ordinal)) return false;
        try
        {
            using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = SourceProfileLimits.DefaultJsonDepth });
            return SourceSettingsReader.IsSettings(parsed.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static TransferFormatException NotHere() => new(
        "This is a profile or backup of another bot, not a Cuebot or Streamer.bot export. Open the \"Import from another bot\" tab to see what would move. Nothing was changed.");
}
