using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Cuebot.Core.Transfer.Profile.Reports;

internal readonly record struct TextCode(string Name, TextCodeStatus Status, string? Replacement = null);

/// <summary>One vocabulary for reports, conversion and playback. A dollar code has no closing boundary.</summary>
internal static partial class TextCodes
{
    private static readonly FrozenSet<string> People = Words("target streamer bot random randomsubscriber randomregular randomanyregular latestfollower latestsubscriber toptime");
    private static readonly FrozenSet<string> MissingPeople = Words("""
        randomfollower randomany randomanyfollower randomanysubscriber latestbitscheered latestdonation
        latesthost latestraid topsubgifter topsubscriber topsubstreak streamboss
        """);
    internal static readonly FrozenSet<string> Clock = Words(ClockNames);
    internal static readonly FrozenSet<string> Runtime = Words(RuntimeNames + " " + UserNames);
    internal static readonly FrozenSet<string> Events = Words(EventNames);
    internal static readonly FrozenSet<string> Missing = Words(NotYetNames);

    /// <summary>Cuebot counts these itself, from the day it started.</summary>
    private static readonly FrozenSet<string> Counted = Words("streamchattercount userinchat userlastseenage userlastseendate userlastseendays userlastseenprecise usertotalchatmessagessent usertime userhours usermins userisregular");

    private static FrozenSet<string> Words(string names) =>
        names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal);

    [GeneratedRegex(@"\$(\p{L}[\p{L}\p{Nd}_]*(?::[0-9]+(?:[A-Za-z][A-Za-z0-9]*)?)?)", RegexOptions.CultureInvariant)]
    internal static partial Regex Code();

    [GeneratedRegex(@"^(argdelimited|arg|quote|randomnumber|unicode)([0-9]+)(?::([0-9]+))?(text|numberdisplay)?$", RegexOptions.CultureInvariant)]
    internal static partial Regex Numbered();

    [GeneratedRegex(@"^(?:top[0-9]+(?:bitscheered(?:day|week|month|year|all)?|subscribers|subgifters|substreaks|kicksgifted(?:lifetime|month|week)?)|topbitscheered(?:day|week|month|year|all)?amount|gameanswer[0-9]+|vconnectmessageargument[0-9]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Unsupported();

    [GeneratedRegex(@"^top([0-9]+)time$", RegexOptions.CultureInvariant)]
    internal static partial Regex TimeLeaders();

    [GeneratedRegex(@"^gamequeueusers([0-9]+)$", RegexOptions.CultureInvariant)]
    internal static partial Regex QueueUsers();

    [GeneratedRegex(@"^(?:topbitscheered(?:day|week|month|year|all)?|streamtogetherparticipant[0-9]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex UnsupportedPerson();

    public static TextCode Read(Match match, string text, TextCodeNames own)
    {
        var raw = match.Groups[1].Value;
        if (own.Binding(raw.ToLowerInvariant()) is { } binding) return binding; // the profile's own $count, not the function
        if (match.Index + match.Length < text.Length && text[match.Index + match.Length] == '(' &&
            raw.ToLowerInvariant() is "count" or "urldecode" or "datefrom" or "dateto")
            return new(raw.ToLowerInvariant(), TextCodeStatus.Answered);
        return Read(raw, own);
    }

    public static TextCode Read(string raw, TextCodeNames own)
    {
        const int limit = 80;
        var word = raw[..Math.Min(limit, raw.Length)].ToLowerInvariant();
        if (own.Binding(word) is { } binding) return binding;
        for (var length = word.Length; length > 0; length--)
        {
            var name = word[..length];
            if (Variables.TryGetValue(name, out var variable))
                return new(name, TextCodeStatus.Answered, "%" + variable + "%");
            if (Clock.Contains(name) || Events.Contains(name)) return new(name, TextCodeStatus.Answered);
            if (Runtime.Contains(name)) return new(name, own.Quotes(name) ?? Known(name));
            if (TimeLeaders().IsMatch(name)) return new(name, TextCodeStatus.Differs);
            if (QueueUsers().Match(name) is { Success: true } queue) return new(name, Number(queue.Groups[1].Value) is null ? TextCodeStatus.NotYet : TextCodeStatus.Answered);
            if (Missing.Contains(name) || Unsupported().IsMatch(name)) return new(name, TextCodeStatus.NotYet);
            if (Numbered().Match(name) is { Success: true } match && NumberStatus(match) is { } number) return new(name, number == TextCodeStatus.Answered ? own.Quotes(name) ?? number : number);
            if (own.Judge(name) is { } status) return new(name, status);
            var at = name.IndexOf("user", StringComparison.Ordinal);
            if (at <= 0) continue;
            var who = name[..at];
            var what = name[at..];
            if (MissingPeople.Contains(who) || UnsupportedPerson().IsMatch(who) || own.IsLeader(who))
                return new(name, TextCodeStatus.NotYet);
            if (!People.Contains(who) && !(who.StartsWith("arg", StringComparison.Ordinal) && Number(who[3..]) is > 0)) continue;
            if (Missing.Contains(what)) return new(name, TextCodeStatus.NotYet);
            if (what is "username" or "userdisplayname" || Runtime.Contains(what)) return new(name, who == "toptime" ? TextCodeStatus.Differs : Known(what));
            if (own.Judge(what) is { } suffix) return new(name, suffix);
        }
        return new(raw.Length > limit ? "(long text code)" : word, TextCodeStatus.Unknown);
    }

    private static TextCodeStatus Known(string name) => Counted.Contains(name) ? TextCodeStatus.Differs : TextCodeStatus.Answered;

    public static int? Number(string digits) => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static TextCodeStatus? NumberStatus(Match match)
    {
        var from = Number(match.Groups[2].Value);
        var pair = match.Groups[3].Success;
        var to = pair ? Number(match.Groups[3].Value) : from;
        var valid = from.HasValue && to >= from;
        switch (match.Groups[1].Value, match.Groups[4].Value)
        {
            case ("unicode", "") when !pair:
                valid &= from is <= char.MaxValue and not (>= 0xd800 and <= 0xdfff);
                break;
            case ("randomnumber", ""):
                break;
            case ("quote", "") when !pair:
            case ("argdelimited", "text") when !pair:
            case ("arg", "numberdisplay") when !pair:
            case ("arg", "text"):
                valid &= from > 0;
                break;
            default:
                return null;
        }
        return valid ? TextCodeStatus.Answered : TextCodeStatus.NotYet;
    }
}
