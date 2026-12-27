using System.Text;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>The report's fixed words, shared by the page and the saved files.</summary>
public static class MoveTexts
{
    public const string Headline = "This shows what will move. Nothing in your Cuebot has been changed.";
    public const string NotYet = "“Will work” means that Cuebot can do the same. When you import, everything that could start by itself comes in switched off, and you read it before it may run.";

    public static string Title(MoveGroup group, MoveOutcome outcome) =>
        group == MoveGroup.Settings && outcome == MoveOutcome.StaysOff ? "Not moved" : Title(outcome);

    public static string Title(MoveOutcome outcome) => outcome switch
    {
        MoveOutcome.Ready => "Will work",
        MoveOutcome.Differs => "Works a little differently",
        MoveOutcome.NeedsYou => "Needs you",
        MoveOutcome.NeedsALook => "Needs a look",
        MoveOutcome.Later => "Waits for a later version",
        MoveOutcome.StaysOff => "Stays off",
        _ => "Could not be read",
    };

    public static string Explain(MoveOutcome outcome) => outcome switch
    {
        MoveOutcome.Ready => "Cuebot can do the same.",
        MoveOutcome.Differs => "It works, but not exactly as before.",
        MoveOutcome.NeedsYou => "Something only you can do, like pick a file or sign in.",
        MoveOutcome.NeedsALook => "Cuebot cannot tell if it will work. Check it yourself.",
        MoveOutcome.Later => "Cuebot cannot do this yet. It is kept as a note and does not run.",
        MoveOutcome.StaysOff => "Check the reason for each item. Some stay in your original backup. Others come over switched off.",
        _ => "The backup is damaged here.",
    };

    public static string Title(MoveGroup group) => group switch
    {
        MoveGroup.ChatCommands => "Chat commands",
        MoveGroup.ActionGroups => "Action groups",
        MoveGroup.Timers => "Timers",
        MoveGroup.Events => "Events",
        MoveGroup.Rewards => "Rewards, Bits and Kicks",
        MoveGroup.ServiceCommands => "Web links and services",
        MoveGroup.Games => "Chat games",
        MoveGroup.OtherCommands => "Other commands",
        MoveGroup.CommandGroups => "Command groups and shared cooldowns",
        MoveGroup.Currencies => "Points",
        MoveGroup.Ranks => "Ranks",
        MoveGroup.Quotes => "Quotes",
        MoveGroup.Counters => "Counters",
        MoveGroup.Overlays => "Overlays and widgets",
        MoveGroup.HotKeys => "Hotkeys",
        MoveGroup.Extras => "Inventories, passes and shop",
        MoveGroup.Viewers => "Viewers",
        MoveGroup.WaitingViewers => "Viewers not seen yet",
        MoveGroup.Settings => "Settings",
        _ => "Old statistics",
    };

    public static string Title(MoveTaskKind kind) => kind switch
    {
        MoveTaskKind.SignIn => "Sign in or connect again",
        MoveTaskKind.EnterKey => "Enter a key or password again",
        MoveTaskKind.PickFile => "Pick files and sound devices",
        MoveTaskKind.Rewards => "Make rewards again",
        MoveTaskKind.WebLinks => "Use new web links",
        MoveTaskKind.Question => "Answer a question",
        MoveTaskKind.Review => "Read before it may run",
        _ => "Check these yourself",
    };

    /// <summary>"Not brought over: volume, end time."</summary>
    internal static string NotBroughtOver(IReadOnlyList<string> names) => $"Not brought over: {string.Join(", ", names)}.";

    internal static string Title(SourceSection section) => section switch
    {
        SourceSection.PendingViewers => "Viewers not seen yet",
        SourceSection.Currencies => "Points and ranks",
        SourceSection.StreamPasses => "Stream passes",
        SourceSection.CommandGroups => "Command groups",
        SourceSection.CooldownGroups => "Shared cooldowns",
        SourceSection.StoreProducts => "Shop items",
        SourceSection.StorePurchases => "Shop purchases",
        SourceSection.OverlayPages => "Overlay pages",
        SourceSection.OldWidgets => "Old widgets",
        SourceSection.HotKeys => "Hotkeys",
        _ => section.ToString(),
    };

    /// <summary>"NotificationSoundFilePath" as "Notification sound file path"; short all-capital words stay as they are.</summary>
    internal static string Words(string name)
    {
        var text = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            var starts = i > 0 && char.IsUpper(c) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])));
            if (starts) text.Append(' ');
            var alone = i + 1 < name.Length && char.IsUpper(name[i + 1]) || (i > 0 && !starts);
            text.Append(starts && !alone ? char.ToLowerInvariant(c) : c);
        }
        return text.ToString();
    }

    /// <summary>One line of text from a profile: no line breaks, control or direction characters, and not endless.</summary>
    internal static string Line(string? text, int most = 120)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = new StringBuilder(Math.Min(text.Length, most));
        foreach (var rune in text.EnumerateRunes())
        {
            if (line.Length >= most) return line.Append('…').ToString();
            var kind = Rune.GetUnicodeCategory(rune);
            if (rune.Value is >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x2069 or 0x200E or 0x200F) continue;
            if (Rune.IsWhiteSpace(rune) || kind is System.Globalization.UnicodeCategory.Control)
            {
                if (line.Length > 0 && line[^1] != ' ') line.Append(' ');
            }
            else
            {
                line.Append(rune.ToString());
            }
        }
        return line.ToString().TrimEnd();
    }
}
