namespace Cuebot.Core.Chat.Emotes;

/// <summary>Names of the emote sources Cuebot knows about.</summary>
public static class EmoteProviders
{
    public const string Twitch = "Twitch";
    public const string YouTube = "YouTube";
    public const string Kick = "Kick";
    public const string Rumble = "Rumble";
    public const string SevenTv = "7TV";
    public const string Bttv = "BTTV";
    public const string Ffz = "FFZ";

    /// <summary>Third-party providers whose emotes are plain words in the message text.</summary>
    public static readonly IReadOnlyList<string> ThirdParty = [SevenTv, Bttv, Ffz];
}

/// <summary>One emote: the text that triggers it, where it comes from, and an image to draw.</summary>
/// <param name="Code">Text as typed in chat, case-sensitive (e.g. "KEKW").</param>
/// <param name="Id">Provider's id for the emote.</param>
/// <param name="Provider">One of <see cref="EmoteProviders"/>.</param>
/// <param name="ImageUrl">Small (1x) image; PNG, GIF or WebP.</param>
public sealed record Emote(string Code, string Id, string Provider, string ImageUrl)
{
    /// <summary>Drawn on top of the previous emote instead of beside it (7TV zero-width, FFZ modifiers, BTTV overlays).</summary>
    public bool IsZeroWidth { get; init; }

    public bool IsAnimated { get; init; }

    /// <summary>Platform the emote belongs to, or null for a global set usable everywhere the provider is.</summary>
    public string? Platform { get; init; }

    /// <summary>"global" or "channel" for third-party sets; "message" for emotes reported with a single message.</summary>
    public string Scope { get; init; } = "global";

    /// <summary>Bigger images by size ("2", "4"), where the provider says which it has (FFZ); see <see cref="UrlAt"/>.</summary>
    public IReadOnlyDictionary<string, string>? Sizes { get; init; }

    /// <summary>
    /// The image at StreamElements' size "1", "2" or "4" (overlay widgets ask for "4" to draw big emotes): from
    /// <see cref="Sizes"/>, else from the provider's address pattern (Twitch 2.0/3.0, BTTV 2x/3x, 7TV 2x/4x), else the
    /// small image. The desktop chat keeps <see cref="ImageUrl"/>.
    /// </summary>
    public string UrlAt(string size)
    {
        if (size == "1") return ImageUrl;
        if (Sizes is not null)
        {
            // Only the sizes the provider listed: a missing one would not load.
            if (Sizes.TryGetValue(size, out var known) && known.Length > 0) return known;
            return size == "4" && Sizes.TryGetValue("2", out var half) && half.Length > 0 ? half : ImageUrl;
        }
        var (from, to) = (Provider, size) switch
        {
            (EmoteProviders.Twitch, "2") => ("/1.0", "/2.0"),
            (EmoteProviders.Twitch, _) => ("/1.0", "/3.0"),
            (EmoteProviders.Bttv, "2") => ("/1x", "/2x"),
            (EmoteProviders.Bttv, _) => ("/1x", "/3x"),   // BTTV has no 4x
            (EmoteProviders.SevenTv, _) => ("/1x.", $"/{size}x."),
            _ => ("", ""),
        };
        var matches = Provider == EmoteProviders.SevenTv ? ImageUrl.Contains(from, StringComparison.Ordinal) : ImageUrl.EndsWith(from, StringComparison.Ordinal);
        return from.Length > 0 && matches ? ReplaceLast(ImageUrl, from, to) : ImageUrl;
    }

    private static string ReplaceLast(string text, string from, string to)
    {
        var at = text.LastIndexOf(from, StringComparison.Ordinal);
        return text[..at] + to + text[(at + from.Length)..];
    }
}

/// <summary>An emote found in a message.</summary>
/// <param name="Start">UTF-16 index into the message text (what string APIs and UI text use).</param>
/// <param name="Length">UTF-16 length of the matched text.</param>
/// <param name="Text">The matched text itself (usually the emote code; for Kick, the whole "[emote:id:name]" token).</param>
public sealed record EmoteMatch(int Start, int Length, string Text, Emote Emote)
{
    public int End => Start + Length;
    public string Code => Emote.Code;
    public string Provider => Emote.Provider;
    public string ImageUrl => Emote.ImageUrl;
}

/// <summary>
/// An emote a platform module reports together with a message, for platforms that do not use the Twitch range
/// format (YouTube custom emoji, Rumble emotes...). Modules put a list of these in the event's "emoteList" argument.
/// </summary>
/// <param name="Start">UTF-16 index of the emote text in the message.</param>
/// <param name="Length">UTF-16 length of the emote text.</param>
public sealed record PlatformEmote(int Start, int Length, string Code, string Id, string ImageUrl)
{
    public bool IsAnimated { get; init; }
}

/// <summary>The channel whose emote sets should be loaded on a platform.</summary>
/// <param name="Platform">"Twitch", "YouTube", "Kick"...</param>
/// <param name="ChannelId">The platform's numeric/opaque user or channel id (not the login name).</param>
public sealed record EmoteChannel(string Platform, string ChannelId);

/// <summary>
/// Implemented by platform modules that know which channel they are connected to (the broadcaster's user id), so
/// channel emote sets load without manual setup. Optional: ids can also be entered in emotes.json or discovered from
/// event arguments (broadcasterUserId, broadcasterId, roomId, channelId).
/// </summary>
public interface IEmoteChannelSource
{
    string Platform { get; }

    /// <summary>The connected channel's id, or null while unknown.</summary>
    string? ChannelId { get; }
}

/// <summary>What changed when a provider's set was refreshed.</summary>
public sealed record EmoteSetChange(string Provider, string? Platform, string Scope,
    IReadOnlyList<Emote> Added, IReadOnlyList<Emote> Removed, int Count)
{
    /// <summary>True for the first load of a set (no previous copy in memory or on disk).</summary>
    public bool IsInitialLoad { get; init; }
}
