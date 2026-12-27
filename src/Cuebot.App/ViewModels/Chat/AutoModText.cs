using System.Globalization;
using Cuebot.Core.Chat.AutoModeration;

namespace Cuebot.App.ViewModels.Chat;

public sealed record AutoModActionChoice(AutoModAction Value, string Name);

/// <summary>Auto-moderation in the page's words.</summary>
internal static class AutoModText
{
    /// <summary>The rules in the order they are checked, with what their card is for.</summary>
    public static IReadOnlyList<(string Id, string Name, string Hint)> Rules { get; } =
    [
        (AutoModRuleIds.SevereWords, "The worst words", "A second list, with a harder answer"),
        (AutoModRuleIds.Words, "Blocked words", "Words and phrases nobody may write"),
        (AutoModRuleIds.Links, "Links", "Web addresses, except the sites you allow"),
        (AutoModRuleIds.WhoMayChat, "Who may chat", "New accounts, followers, watch time, subscribers"),
        (AutoModRuleIds.Repeats, "Repeated messages", "The same message again and again"),
        (AutoModRuleIds.Length, "Long messages", "Walls of text"),
        (AutoModRuleIds.Capitals, "Capital letters", "MESSAGES LIKE THIS"),
        (AutoModRuleIds.Symbols, "Symbols", "Messages full of signs like #*!%"),
        (AutoModRuleIds.Emotes, "Emotes", "Too many emotes in one message"),
    ];

    public static string RuleName(string id) => id.Length == 0 ? "Strike from an action" : Rules.FirstOrDefault(r => r.Id == id).Name ?? id;

    public static IReadOnlyList<AutoModActionChoice> RuleActions { get; } =
    [
        new(AutoModAction.HideOnly, "Only keep it out of Cuebot"),
        new(AutoModAction.Delete, "Delete the message"),
        new(AutoModAction.Timeout, "Delete and time out"),
        new(AutoModAction.Ban, "Delete and ban"),
    ];

    public static IReadOnlyList<AutoModActionChoice> StrikeActions { get; } =
    [
        new(AutoModAction.HideOnly, "Nothing more"),
        new(AutoModAction.Delete, "Delete the message"),
        new(AutoModAction.Timeout, "Time out"),
        new(AutoModAction.Ban, "Ban"),
    ];

    /// <summary>"delete the message", "time out for 10 minutes"; "" when only Cuebot ignores the message.</summary>
    public static string Does(AutoModAction action, int seconds) => action switch
    {
        AutoModAction.Delete => "delete the message",
        AutoModAction.Timeout => "time out for " + Duration(seconds),
        AutoModAction.Ban => "ban",
        _ => "keep the message out of Cuebot",
    };

    public static string Duration(int seconds)
    {
        var (count, unit) = seconds switch
        {
            >= 86_400 when seconds % 86_400 == 0 => (seconds / 86_400, "day"),
            >= 3600 when seconds % 3600 == 0 => (seconds / 3600, "hour"),
            >= 60 when seconds % 60 == 0 => (seconds / 60, "minute"),
            _ => (seconds, "second"),
        };
        return string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(count == 1 ? "" : "s")}");
    }

    public static string Sentence(string text) => text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..] + ".";

    /// <summary>Lines of a text box as a list.</summary>
    public static List<string> Lines(string? text) =>
        [.. (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    public static List<string> Names(string? text) =>
        [.. (text ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    public static string Text(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);
}
