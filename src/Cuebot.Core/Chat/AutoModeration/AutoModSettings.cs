using Cuebot.Core.Commands;

namespace Cuebot.Core.Chat.AutoModeration;

public enum AutoModMode
{
    Off,

    /// <summary>Only writes down what it would have done.</summary>
    WatchOnly,
    On,
}

/// <summary>What happens on the platform. From mild to harsh: the harshest one that applies wins.</summary>
public enum AutoModAction
{
    /// <summary>Nothing on the platform. Cuebot itself still ignores the message.</summary>
    HideOnly,
    Delete,

    /// <summary>Deletes the message too.</summary>
    Timeout,

    /// <summary>Deletes the message too.</summary>
    Ban,
}

/// <summary>What all rules have in common.</summary>
public class AutoModRule
{
    public const int MaxTimeoutSeconds = 14 * 24 * 60 * 60;

    public bool Enabled { get; set; }

    /// <summary>User groups the rule leaves alone, also built-in ones ("@VIPs"). The streamer and moderators always are.</summary>
    public List<string> Exempt { get; set; } = [BuiltInGroups.Vips];

    public AutoModAction Action { get; set; } = AutoModAction.Delete;
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Written to chat; empty = the message of the strike, if any. With %user%, %reason%, %strikes% and %platform%.</summary>
    public string Message { get; set; } = "";

    public bool Strike { get; set; } = true;

    internal virtual void Normalize()
    {
        Exempt = AutoModSettings.Lines(Exempt);
        if (!Enum.IsDefined(Action)) Action = AutoModAction.Delete;
        TimeoutSeconds = Math.Clamp(TimeoutSeconds, 1, MaxTimeoutSeconds);
        Message = AutoModSettings.Text(Message);
    }
}

public sealed class WordsRule : AutoModRule
{
    /// <summary>Words and phrases; * stands for any letters (see <see cref="WordList"/>).</summary>
    public List<string> Words { get; set; } = [];

    /// <summary>Also find look-alike letters, "sh1t", "s h i t" and stretched words.</summary>
    public bool CatchTricks { get; set; } = true;

    internal override void Normalize()
    {
        base.Normalize();
        Words = AutoModSettings.Lines(Words);
    }
}

public sealed class LinksRule : AutoModRule
{
    /// <summary>Allowed sites with everything below them: "youtube.com", "twitch.tv/name".</summary>
    public List<string> Allowed { get; set; } = [];

    internal override void Normalize()
    {
        base.Normalize();
        Allowed = AutoModSettings.Lines(Allowed);
    }
}

/// <summary>Capitals, symbols or emotes: more than the limit is too many.</summary>
public sealed class CountRule : AutoModRule
{
    public int Limit { get; set; }

    /// <summary>The limit is a share of the message, in percent. Not for emotes.</summary>
    public bool IsPercent { get; set; }

    /// <summary>Messages with fewer letters (for symbols: characters) always pass. Not for emotes.</summary>
    public int MinLength { get; set; }

    internal override void Normalize()
    {
        base.Normalize();
        Limit = Math.Clamp(Limit, 0, IsPercent ? 100 : 500);
        MinLength = Math.Clamp(MinLength, 0, 500);
    }
}

public sealed class RepeatsRule : AutoModRule
{
    /// <summary>The same message by the same person: this one is too many.</summary>
    public int Times { get; set; } = 3;

    public int Seconds { get; set; } = 60;

    internal override void Normalize()
    {
        base.Normalize();
        Times = Math.Clamp(Times, 2, 20);
        Seconds = Math.Clamp(Seconds, 5, 3600);
    }
}

public sealed class LengthRule : AutoModRule
{
    public int MaxLength { get; set; } = 400;

    internal override void Normalize()
    {
        base.Normalize();
        MaxLength = Math.Clamp(MaxLength, 10, 2000);
    }
}

/// <summary>Who may chat. Every condition that is set has to be met; what is not known counts as met.</summary>
public sealed class WhoMayChatRule : AutoModRule
{
    public WhoMayChatRule() => Strike = false;

    /// <summary>How old the account must be; 0 = any age. Twitch only.</summary>
    public int AccountHours { get; set; }

    /// <summary>Twitch only.</summary>
    public bool FollowersOnly { get; set; }

    /// <summary>Watch time that is needed; 0 = none. Only while Cuebot counts watch time.</summary>
    public int WatchMinutes { get; set; }

    public bool SubscribersOnly { get; set; }

    internal override void Normalize()
    {
        base.Normalize();
        AccountHours = Math.Clamp(AccountHours, 0, 24 * 3650);
        WatchMinutes = Math.Clamp(WatchMinutes, 0, 1_000_000);
    }
}

/// <summary>What a strike brings, on top of what the rule does.</summary>
public sealed class StrikeLevel
{
    /// <summary><see cref="AutoModAction.HideOnly"/> = nothing more than the rule does.</summary>
    public AutoModAction Action { get; set; }

    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Written to chat when the rule has no message of its own.</summary>
    public string Message { get; set; } = "";

    /// <summary>An action of the profile to run.</summary>
    public Guid? ActionId { get; set; }
}

/// <summary>auto-moderation.json: automatic chat moderation. Off until the streamer turns it on.</summary>
public sealed class AutoModSettings
{
    public const int MaxLines = WordList.MaxEntries;
    public const int StrikeLevels = 3;

    /// <summary>Changed with <see cref="AutoModService.SetMode"/> only.</summary>
    public AutoModMode Mode { get; set; }

    /// <summary>It has been in <see cref="AutoModMode.WatchOnly"/>, which comes before it can be on.</summary>
    public bool HasWatched { get; set; }

    /// <summary>Words and phrases that are never blocked, even when a blocked one is in them.</summary>
    public List<string> AllowedWords { get; set; } = [];

    public WordsRule Words { get; set; } = new();

    /// <summary>A second list with its own consequence, for the worst words.</summary>
    public WordsRule SevereWords { get; set; } = new() { Action = AutoModAction.Timeout, TimeoutSeconds = 600, Exempt = [] };

    public LinksRule Links { get; set; } = new();
    public CountRule Capitals { get; set; } = new() { Limit = 80, IsPercent = true, MinLength = 15 };
    public CountRule Symbols { get; set; } = new() { Limit = 60, IsPercent = true, MinLength = 15 };
    public CountRule Emotes { get; set; } = new() { Limit = 15 };
    public RepeatsRule Repeats { get; set; } = new();
    public LengthRule Length { get; set; } = new();
    public WhoMayChatRule WhoMayChat { get; set; } = new();

    /// <summary>For strike 1, 2, and 3 and more.</summary>
    public List<StrikeLevel> Strikes { get; set; } = [DefaultLevel(0), DefaultLevel(1), DefaultLevel(2)];

    /// <summary>A person's strikes are gone this many days after the last one; 0 = they stay.</summary>
    public int StrikeDays { get; set; } = 30;

    /// <summary>Forget all strikes when Cuebot starts.</summary>
    public bool ResetStrikesAtStart { get; set; }

    /// <summary>Deletions, timeouts and bans in one minute, over all platforms. Above it messages are only kept out of Cuebot.</summary>
    public int MaxActionsPerMinute { get; set; } = 60;

    /// <summary>YouTube units a day; they come from a pool all Cuebot users share.</summary>
    public int YouTubeDailyUnits { get; set; } = 400;

    /// <summary>Days the log is kept, with the text of the messages.</summary>
    public int LogDays { get; set; } = 14;

    /// <summary>Every rule with its id, in the order they are checked: the first one that applies decides.</summary>
    internal IEnumerable<(string Id, AutoModRule Rule)> Rules() =>
    [
        (AutoModRuleIds.SevereWords, SevereWords), (AutoModRuleIds.Words, Words), (AutoModRuleIds.Links, Links),
        (AutoModRuleIds.WhoMayChat, WhoMayChat), (AutoModRuleIds.Repeats, Repeats), (AutoModRuleIds.Length, Length),
        (AutoModRuleIds.Capitals, Capitals), (AutoModRuleIds.Symbols, Symbols), (AutoModRuleIds.Emotes, Emotes),
    ];

    /// <summary>Puts right what a hand-edited or older file left out or set too high.</summary>
    internal void Normalize()
    {
        if (!Enum.IsDefined(Mode)) Mode = AutoModMode.Off;
        if (Mode == AutoModMode.On && !HasWatched) Mode = AutoModMode.WatchOnly;
        AllowedWords = Lines(AllowedWords);
        var fresh = new AutoModSettings();
        Words ??= fresh.Words;
        SevereWords ??= fresh.SevereWords;
        Links ??= fresh.Links;
        Capitals ??= fresh.Capitals;
        Symbols ??= fresh.Symbols;
        Emotes ??= fresh.Emotes;
        Emotes.IsPercent = false;
        Repeats ??= fresh.Repeats;
        Length ??= fresh.Length;
        WhoMayChat ??= fresh.WhoMayChat;
        foreach (var (_, rule) in Rules()) rule.Normalize();
        Strikes = (Strikes ?? []).Where(s => s is not null).Take(StrikeLevels).ToList();
        while (Strikes.Count < StrikeLevels) Strikes.Add(DefaultLevel(Strikes.Count));
        foreach (var level in Strikes)
        {
            if (!Enum.IsDefined(level.Action)) level.Action = AutoModAction.HideOnly;
            level.TimeoutSeconds = Math.Clamp(level.TimeoutSeconds, 1, AutoModRule.MaxTimeoutSeconds);
            level.Message = Text(level.Message);
        }
        StrikeDays = Math.Clamp(StrikeDays, 0, 3650);
        MaxActionsPerMinute = Math.Clamp(MaxActionsPerMinute, 1, 300);
        YouTubeDailyUnits = Math.Clamp(YouTubeDailyUnits, 0, 10_000);
        LogDays = Math.Clamp(LogDays, 1, 30);
    }

    private static StrikeLevel DefaultLevel(int index) => index switch
    {
        0 => new() { Message = "@%user%, please mind the chat rules: %reason%" },
        1 => new() { Action = AutoModAction.Timeout, TimeoutSeconds = 60 },
        _ => new() { Action = AutoModAction.Timeout, TimeoutSeconds = 600 },
    };

    internal static List<string> Lines(List<string>? lines) =>
        (lines ?? []).Select(l => l?.Trim() ?? "").Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxLines).ToList();

    internal static string Text(string? text)
    {
        text = text?.Trim() ?? "";
        return text.Length > 400 ? text[..400] : text;
    }
}

/// <summary>How the rules are named in triggers and the log.</summary>
public static class AutoModRuleIds
{
    public const string Words = "words";
    public const string SevereWords = "severeWords";
    public const string Links = "links";
    public const string Capitals = "capitals";
    public const string Symbols = "symbols";
    public const string Emotes = "emotes";
    public const string Repeats = "repeats";
    public const string Length = "length";
    public const string WhoMayChat = "whoMayChat";

    public static IReadOnlyList<string> All { get; } = [SevereWords, Words, Links, WhoMayChat, Repeats, Length, Capitals, Symbols, Emotes];
}
