using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Cuebot.Core.Actions;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Only the stored field is scanned. Each answer goes straight to the output, never into another template.</summary>
internal sealed partial class SourceTextField(SourceTextRun run, ActionRunContext context)
{
    internal const int MaxLength = 65_536;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly DateTimeOffset _now = context.Globals.Text.LocalNow();
    private readonly Dictionary<string, string?> _answers = new(StringComparer.Ordinal);
    private int _calls;

    private string? Arg(string key) => context.Args.TryGetValue(key, out var value) ? VariableResolver.Format(value) : null;
    private string? _platform;
    private string Platform => _platform ??= PlatformOf();
    private string PlatformOf()
    {
        // Direct platform events can carry just the event type. Chat and commands supply a platform.
        var explicitName = Arg("platform");
        var name = string.IsNullOrEmpty(explicitName) ? Arg("eventType")?.Split('.', 2)[0] : explicitName;
        return name?.ToLowerInvariant() switch
        {
            "twitch" => "Twitch", "kick" => "Kick", "youtube" => "YouTube",
            _ => explicitName ?? "",
        };
    }
    private string? Value(string key) => Arg(key) ?? run.Read(Platform, "", key);

    public string Render(string text, int depth = 0, bool math = false, bool pattern = false, string? webField = null)
    {
        if (text.Length > MaxLength || depth > 8) throw new InvalidOperationException("The imported text is too long or nested too deeply.");
        var output = new StringBuilder(text.Length);
        var start = 0;
        for (var token = SourceTextPieces.Token().Match(text); token.Success; token = SourceTextPieces.Token().Match(text, start))
        {
            if (++_calls > 1024) throw new InvalidOperationException("Too many text codes in one field.");
            output.Append(text.AsSpan(start, token.Index - start));
            start = token.Index + token.Length;
            var raw = token.Value;
            string? answer;
            if (raw[0] == '\\') answer = raw[1..];
            else if (raw[0] is '%' or '~')
            {
                // Resolve one authored variable in isolation. Unicode custom keys are outside the native grammar.
                answer = raw.All(char.IsAscii) ? VariableResolver.Resolve(raw, context.Args, context.Globals.Get)
                    : raw[0] == '%' ? Arg(raw[1..^1]) : context.Globals.Get(raw[1..^1]);
            }
            else if (start < text.Length && text[start] == '(' && SourceTextPieces.IsFunction(raw) &&
                TryCall(text, start, raw, depth, out var result, out var end))
            {
                answer = result;
                start = end;
            }
            else
            {
                var code = TextCodes.Read(raw[1..], run.Names);
                if (code.Status is TextCodeStatus.Unknown or TextCodeStatus.NotYet) answer = null;
                else
                {
                    if (!_answers.TryGetValue(code.Name, out answer)) _answers[code.Name] = answer = Answer(code.Name);
                    if (answer is not null) start = token.Index + 1 + code.Name.Length;
                }
            }
            if (webField is not null && answer is not null && raw[0] != '\\')
            {
                if (webField == "url") answer = System.Net.WebUtility.UrlEncode(answer);
                else if (webField == "path") answer = InFileName().Replace(answer, "_");
                else if (answer.IndexOfAny(['\r', '\n']) >= 0) throw new InvalidOperationException("A header value contains a line break.");
            }
            if (math && answer is not null && !decimal.TryParse(answer, NumberStyles.Float, Inv, out _))
                return "?"; // an inserted value cannot supply operators or another expression
            if (pattern && answer is not null && raw[0] != '\\') answer = Regex.Escape(answer); // only the author writes the pattern
            if (output.Length + (long)(answer ?? raw).Length > MaxLength) throw new InvalidOperationException("The imported text is too long.");
            output.Append(answer ?? raw);
        }
        if (output.Length + text.Length - start > MaxLength) throw new InvalidOperationException("The imported text is too long.");
        return output.Append(text.AsSpan(start)).ToString();
    }

    private string? Answer(string name)
    {
        if (TextCodes.Variables.TryGetValue(name, out var key)) return VariableResolver.Resolve("%" + key + "%", context.Args, context.Globals.Get);
        if (TextCodes.Clock.Contains(name)) return _now.ToString(name switch
        {
            "date" => "d", "dateday" => "dd", "datemonth" => "MM", "datemonthname" => "MMMM",
            "datetime" => "g", "dateyear" => "yyyy", "dayoftheweek" or "dayoftheweekname" => "dddd",
            "time" => "t", "timedigits" => "HHmm", "timehour" => "HH", "timeminute" => "mm", "timesecond" => "ss",
            _ => throw new InvalidOperationException(),
        }, Inv);
        if (TextCodes.Events.Contains(name)) return Arg(ImportedEventTexts.Prefix + name);
        if (TextCodes.Numbered().Match(name) is { Success: true } match) return Numbered(match);
        if (name.StartsWith("lookup", StringComparison.Ordinal))
        {
            if (name == "lookupsuccess") return Flag(Arg("targetFound"));
            if (Same(Arg("targetFound"), "false")) return "";
            return name switch
            {
                "lookupusername" => Arg("targetUserName"), "lookupdisplayname" => Arg("targetUser"),
                "lookupid" => Arg("targetUserId"), "lookupavatarurl" => Arg("targetProfileImageUrl"), _ => null,
            };
        }
        if (name == "suspicioususertypes") return Arg("types") is { } types ? string.Join(", ", types.Split(',', StringSplitOptions.TrimEntries)) : null;
        if (TextCodes.QueueUsers().Match(name) is { Success: true } waiting) return QueueUsers(TextCodes.Number(waiting.Groups[1].Value));
        if (name.Contains("user", StringComparison.Ordinal)) return UserValue(name);
        if (TextCodes.TimeLeaders().Match(name) is { Success: true } top) return TimeLeaders(TextCodes.Number(top.Groups[1].Value));
        if (name.StartsWith("top", StringComparison.Ordinal)) return Leaders(name);
        return name switch
        {
            "allargs" => string.Join(' ', Words),
            "argcount" => Words.Length.ToString(Inv),
            "argdelimitedcount" => Words.Length == 0 ? null : Delimited.Length.ToString(Inv),
            "message" => Arg("userInput") ?? Arg("message"),
            "outcomename" => Arg("outcomeName"),
            // An action run by another one still has the name of the command that started it all.
            "commandname" => context.Depth == 0 ? Arg("commandName") ?? context.Action.Name : context.Action.Name,
            "adisautomatic" => Flag(Arg("isAutomatic")),
            "messageemotecount" => Arg("emoteCount") ?? InMessage("0"),
            "messageemotes" => Arg("emoteNames") ?? InMessage(""),
            "messagenoemotes" => Arg("messageStripped") ?? InMessage(Arg("userInput") ?? Arg("message") ?? ""),
            "messagenocheermotes" => Arg("messageCheermotesStripped") ?? InMessage(Arg("message") ?? ""),
            "messageissharedchat" => Arg("isSharedChat")?.ToLowerInvariant() ?? InMessage("false"),
            "messageinmychannel" => (Arg("isSharedChat") ?? InMessage("false")) is { } shared ? Same(shared, "true") ? "false" : "true" : null,
            "messagesourcechannel" => Arg("sourceBroadcasterUserName") ?? InMessage(""),
            "messagesourcechannelid" => Arg("sourceBroadcasterId") ?? InMessage(""),
            "isanonymous" => Flag(Arg("isAnonymous")),
            "gamequeuetotal" => run.Services.Queue?.Total.ToString(Inv),
            "goalachieved" => Flag(Arg("isAchieved")),
            "gifthasvisualeffect" => Flag(Arg("gift.hasVisualEffect")),
            "obssourcevisible" => Flag(Arg("visible")),
            "obsfiltervisible" => Flag(Arg("filterEnabled")),
            "streamyoutubeid" => Arg("broadcastId") ?? run.Read("YouTube", "", "broadcastId"),
            "subsgiftedlifetimeamount" => Arg("cumulativeTotal") ?? Arg("totalGifted"),
            "subsgiftedamount" => Arg("total") ?? Arg("gifts"),
            "donationamount" => Arg("formattedAmount"),
            "amountnumberdigits" when decimal.TryParse(Arg("amount"), NumberStyles.Float, Inv, out var amount)
                && Math.Abs(amount) <= decimal.MaxValue / 100 => (decimal.Truncate(amount) * 100).ToString(Inv),
            "donationamountnumberdigits" when decimal.TryParse(Arg("amount"), NumberStyles.Float, Inv, out var n)
                && Math.Abs(n) <= decimal.MaxValue / 100 => (n * 100).ToString("G29", Inv),
            "quotedatetime" => Date(Arg("quoteDate"))?.ToString("d", Inv),
            "quotetotal" => run.Services.Quotes?.Count.ToString(Inv),
            "quotelatest" => Quoted(run.LastQuote.Value),
            "quoterandom" => Quoted(run.Services.Quotes?.RandomQuote()),
            "streamingplatform" => Platform.Length == 0 ? null : Platform,
            "streamcurrentscene" => Arg("obsScene") ?? Arg("slobsScene"),
            "streamchattercount" => run.Services.Users is null || run.Present.Value is null ? null : Present.Count().ToString(Inv),
            "streamstartdate" => Started?.ToString("d", Inv),
            "streamstarttime" => Started?.ToString("t", Inv),
            "streamstartdatetime" => Started?.ToString("g", Inv),
            "streamuptimehours" => Uptime is { } h ? (h / 3600).ToString(Inv) : null,
            "streamuptimeminutes" => Uptime is { } m ? (m / 60 % 60).ToString("00", Inv) : null,
            "streamuptimeseconds" => Uptime is { } s ? (s % 60).ToString("00", Inv) : null,
            "streamuptimetotal" => Uptime is { } t ? FormattableString.Invariant($"{t / 3600}:{t / 60 % 60:00}") : null,
            _ => StreamValue(name),
        };
    }

    /// <summary>What no file name can hold. A colon is left for a value that starts with a drive.</summary>
    [GeneratedRegex(@"[<>""|?*\x00-\x1f]|(?<!^[A-Za-z]):", RegexOptions.CultureInvariant)]
    private static partial Regex InFileName();

    private string? InMessage(string value) => Arg("message") is null && Arg("userInput") is null ? null : value;

    /// <summary>The default look of a quote. A profile can hold its own, which arrives with the import of quotes.</summary>
    private string? Quoted(Quote? quote)
    {
        if (quote is null) return null;
        var game = quote.Game.Length > 0 ? $" [{quote.Game}]" : "";
        var date = quote.CreatedAt.Year > 1 ? $" [{Local(quote.CreatedAt).ToString("d", Inv)}]" : "";
        return FormattableString.Invariant($"Quote #{quote.Id}: \"{quote.Text}\"{game}{date}");
    }

    /// <summary>The old codes wrote True and False with a capital, and a later step may compare them.</summary>
    private static string? Flag(string? value) => Same(value, "true") ? "True" : Same(value, "false") ? "False" : value;

    private DateTimeOffset Local(DateTimeOffset date) => TimeZoneInfo.ConvertTime(date, context.Globals.Text.Clock.LocalTimeZone);
    private DateTimeOffset? Date(string? text) => DateTimeOffset.TryParse(text, Inv, DateTimeStyles.AssumeUniversal, out var date) ? Local(date) : null;

    // Polls, ads and quotes have a title or a start of their own, so only the stream's own events speak for the stream.
    private string? OnlineArg(string key) => Arg("eventType") is "twitch.streamOnline" or "kick.streamOnline" ? Arg(key) : null;
    private string? UpdateArg(string key) => Arg("eventType") is "twitch.streamUpdate" or "kick.channelUpdate" ? Arg(key) : null;
    private string? Live => OnlineArg("eventType") is null ? run.Read(Platform, "", "isLive") : "True";
    private DateTimeOffset? Started => Date(OnlineArg("startedAt") ?? run.Read(Platform, "", "streamStartedAt"));
    private long? Uptime => Same(Live, "false") ? null : Started is { } start && start <= _now ? (long)(_now - start).TotalSeconds : null;
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private string[]? _words;
    private string[] Words => _words ??= Arguments();
    private string[] Arguments()
    {
        if (TextCodes.Number(Arg("inputCount") ?? "") is { } count)
            return Enumerable.Range(0, Math.Min(4096, count)).Select(i => Arg("input" + i.ToString(Inv)) ?? "").ToArray();
        if (Arg("input0") is not null)
            return Enumerable.Range(0, 4096).Select(i => Arg("input" + i.ToString(Inv))).TakeWhile(s => s is not null).Cast<string>().ToArray();
        return (Arg("rawInput") ?? Arg("input") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
    private string[] Delimited => string.Join(' ', Words).Split('|', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();

    private string? Numbered(Match match)
    {
        var first = int.Parse(match.Groups[2].Value, Inv);
        var last = TextCodes.Number(match.Groups[3].Value);
        switch (match.Groups[1].Value)
        {
            case "quote": return Quoted(run.Services.Quotes?.Get(first));
            case "unicode": return ((char)first).ToString();
            case "randomnumber":
                return context.Globals.Text.Random.NextInt64(last.HasValue ? first : 1, (long)(last ?? Math.Max(1, first)) + 1).ToString(Inv);
            case "argdelimited": return Delimited.ElementAtOrDefault(first - 1);
            default:
                if (last is { } end) return string.Join(' ', Words.Skip(first - 1).Take(end - first + 1));
                var word = Words.ElementAtOrDefault(first - 1);
                return match.Groups[4].Value == "text" ? word
                    : decimal.TryParse(word, NumberStyles.Number, Inv, out var n) ? n.ToString(n == decimal.Truncate(n) ? "N0" : "N2", Inv) : null;
        }
    }
}
