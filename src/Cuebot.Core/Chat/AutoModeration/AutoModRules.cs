using System.Text;
using Cuebot.Core.Commands;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>A chat message as the rules see it.</summary>
/// <param name="Args">The platform's event arguments (emote places, roles); empty for a message typed on the page.</param>
internal sealed record AutoModMessage(string Platform, string UserId, string UserName, string Text, IReadOnlyDictionary<string, object?> Args)
{
    public string MessageId { get; init; } = "";
    public DateTimeOffset? DeleteBefore { get; init; }
    public string? ChannelId { get; init; }

    /// <summary>Written in another channel of a shared chat, where the streamer has no say.</summary>
    public bool IsShared { get; init; }

    private MessageWords? _plain, _tricks;

    /// <summary>The words, read once however many lists there are.</summary>
    public MessageWords Words(bool tricks) => tricks ? _tricks ??= MessageWords.Of(Text, true) : _plain ??= MessageWords.Of(Text, false);
}

/// <summary>A rule that applies to a message.</summary>
/// <param name="Reason">For the viewer: never holds the blocked word.</param>
/// <param name="Matched">For the streamer: the entry of the list, the site, the number.</param>
internal sealed record AutoModHit(string RuleId, AutoModRule Rule, string Reason, string Matched);

/// <summary>What the rules ask about a message's writer. All answers are at hand; nothing is looked up while chat waits.</summary>
internal interface IAutoModFacts
{
    /// <summary>Where the emotes are.</summary>
    IReadOnlyList<(int Start, int Length)> Emotes(AutoModMessage message);

    /// <summary>In one of these groups, or perhaps in one.</summary>
    bool MayBeIn(IReadOnlyList<string> groups, AutoModMessage message);

    /// <summary>Null when not known.</summary>
    TimeSpan? AccountAge(AutoModMessage message);

    bool? Follows(AutoModMessage message);
    long? WatchedMinutes(AutoModMessage message);

    /// <summary>Counts this message, and says how often the person wrote it within the time.</summary>
    int TimesWritten(AutoModMessage message, string text, TimeSpan within);

    /// <summary>Uses up a permit for links, if the person has one.</summary>
    bool HasPermit(AutoModMessage message, int links);
}

/// <summary>The settings made ready for checking messages. Never changes, so it needs no lock.</summary>
internal sealed class AutoModRules
{
    private readonly AutoModSettings _s;
    private readonly WordList _allowed, _words, _severe;
    private readonly AllowedSites _sites;
    private readonly (string Id, AutoModRule Rule)[] _active;

    /// <param name="settings">Its own copy, normalized.</param>
    public AutoModRules(AutoModSettings settings)
    {
        _s = settings;
        _allowed = new WordList(settings.AllowedWords);
        _words = new WordList(settings.Words.Words);
        _severe = new WordList(settings.SevereWords.Words);
        _sites = new AllowedSites(settings.Links.Allowed);
        _active = settings.Rules().Where(r => r.Rule.Enabled).ToArray();
    }

    public AutoModSettings Settings => _s;

    /// <summary>The first rule that applies to the message and its writer, or null.</summary>
    public AutoModHit? Check(AutoModMessage message, IAutoModFacts facts) =>
        Hits(message, facts).FirstOrDefault(h => !facts.MayBeIn(h.Rule.Exempt, message) && !Permitted(h, message, facts));

    /// <summary>Every rule that applies to the message, whoever wrote it.</summary>
    public IEnumerable<AutoModHit> Hits(AutoModMessage message, IAutoModFacts facts)
    {
        MessageShape? shape = null;
        foreach (var (id, rule) in _active)
        {
            var hit = id switch
            {
                AutoModRuleIds.SevereWords => Word(_severe, _s.SevereWords),
                AutoModRuleIds.Words => Word(_words, _s.Words),
                AutoModRuleIds.Links => Link(),
                AutoModRuleIds.WhoMayChat => Who(message, facts),
                AutoModRuleIds.Repeats => Repeated(message, facts),
                AutoModRuleIds.Length => Runes(message.Text) is var n && n > _s.Length.MaxLength ? ("a message that is too long", $"{n} characters") : null,
                AutoModRuleIds.Capitals => Counted(_s.Capitals, Shape().Letters, Shape().Capitals, Shape().CapitalPercent, "too many capital letters", "capitals"),
                AutoModRuleIds.Symbols => Counted(_s.Symbols, Shape().Characters, Shape().Symbols, Shape().SymbolPercent, "too many symbols", "symbols"),
                AutoModRuleIds.Emotes => Shape().Emotes > _s.Emotes.Limit ? ("too many emotes", $"{Shape().Emotes} emotes") : null,
                _ => ((string, string)?)null,
            };
            if (hit is var (reason, matched)) yield return new(id, rule, reason, matched);
        }

        MessageShape Shape() => shape ??= MessageShape.Of(message.Text, facts.Emotes(message));

        (string, string)? Word(WordList list, WordsRule rule)
        {
            if (list.IsEmpty) return null;
            var words = message.Words(rule.CatchTricks);
            return list.Find(words, _allowed.Cover(words)) is { } entry ? ("a blocked word", entry) : null;
        }

        (string, string)? Link() =>
            LinkFinder.Find(message.Text).Where(l => !_sites.Contains(l)).ToArray() is { Length: > 0 } links ? ("a link", links[0].ToString()) : null;
    }

    private static bool Permitted(AutoModHit hit, AutoModMessage message, IAutoModFacts facts) =>
        hit.RuleId == AutoModRuleIds.Links && facts.HasPermit(message, LinkFinder.Find(message.Text).Count);

    private static (string, string)? Counted(CountRule rule, int all, int count, int percent, string reason, string what)
    {
        if (all < rule.MinLength || (rule.IsPercent ? percent : count) <= rule.Limit) return null;
        return (reason, rule.IsPercent ? $"{percent} % {what}" : $"{count} {what}");
    }

    private (string, string)? Repeated(AutoModMessage message, IAutoModFacts facts)
    {
        var words = message.Words(false);
        // "gg" and "!join" are written often without being spam.
        if (message.Text.TrimStart().StartsWith('!')) return null;
        var text = words.Words.Count > 0 ? string.Join(' ', words.Words) : words.Text.Trim();
        if (text.Length < 8) return null;
        var times = facts.TimesWritten(message, text, TimeSpan.FromSeconds(_s.Repeats.Seconds));
        return times >= _s.Repeats.Times ? ("the same message again and again", $"{times} times") : null;
    }

    private (string, string)? Who(AutoModMessage message, IAutoModFacts facts)
    {
        var rule = _s.WhoMayChat;
        if (rule.SubscribersOnly && message.Args.GetValueOrDefault("isSubscriber") is false) return ("only subscribers may chat now", "not a subscriber");
        if (rule.AccountHours > 0 && facts.AccountAge(message) is { } age && age < TimeSpan.FromHours(rule.AccountHours))
            return ("your account is too new for this chat", $"account is {Math.Max(0, (int)age.TotalHours)} h old");
        if (rule.FollowersOnly && facts.Follows(message) == false) return ("only followers may chat now", "not a follower");
        if (rule.WatchMinutes > 0 && facts.WatchedMinutes(message) is { } minutes && minutes < rule.WatchMinutes)
            return ("you have to watch a little longer before you can chat", $"watched {minutes} min");
        return null;
    }

    private static int Runes(string text)
    {
        var count = 0;
        foreach (var _ in text.EnumerateRunes()) count++;
        return count;
    }
}
