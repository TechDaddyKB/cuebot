using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed partial class SourceTextField
{
    private string? StreamValue(string name) => name switch
    {
        "adnextduration" or "twitchadnextduration" => Value("adDuration"),
        "adsnoozecount" or "twitchadsnoozecount" => Value("snoozeCount"),
        "adnexttime" or "twitchadnexttime" => Date(Value("nextAdAt"))?.ToString("t", Inv),
        "adnextminutes" or "twitchadnextminutes" => Arg("adLength") is not null ? Arg("minutes")
            : Date(Value("nextAdAt")) is { } next ? Math.Max(0, (int)Math.Min((next - _now).TotalMinutes, int.MaxValue)).ToString(Inv) : null,
        "streamtitle" => UpdateArg("title") ?? run.Read(Platform, "", "channelTitle"),
        "streamgame" or "streamgamename" => UpdateArg("categoryName") ?? UpdateArg("category") ?? run.Read(Platform, "", "channelGame"),
        "streamgameid" => UpdateArg("categoryId") ?? run.Read(Platform, "", "channelGameId"),
        "streamtwitchtags" => run.Read(Platform, "", "channelTags"),
        "streamislive" => Flag(Live),
        "streamviewercount" => run.Read(Platform, "", "viewerCount"),
        "streamfollowercount" => Value("followerCount"),
        "streamsubscribercount" or "twitchsubcount" => Value("subscriberCount"),
        "streamsubscriberpoints" or "twitchsubpoints" => Value("subPoints"),
        _ => null,
    };

    // Read only data used by this step, after the preceding steps have supplied their arguments.
    internal async Task PrepareAsync(string name, CancellationToken ct)
    {
        if (name.StartsWith("lookup", StringComparison.Ordinal) || name == "suspicioususertypes" || name.StartsWith("gamequeue", StringComparison.Ordinal)) return;
        if (name == "streamyoutubeid" && Answer(name) is null)
        {
            await run.FetchAsync(context, "YouTube", SourceTextQuery.Stream, "", ct).ConfigureAwait(false);
            return;
        }
        var at = name.IndexOf("user", StringComparison.Ordinal);
        if (name == "quotelatest") await run.LastQuote.PrepareAsync(ct).ConfigureAwait(false);
        if (name == "streamchattercount" || at >= 0 && (name.StartsWith("random", StringComparison.Ordinal) || name.EndsWith("userinchat", StringComparison.Ordinal)))
            await run.Present.PrepareAsync(ct).ConfigureAwait(false);
        if (name.StartsWith("top", StringComparison.Ordinal) && Currency(name[3..].TrimStart("0123456789".ToCharArray())) is { } top)
            await run.Board(top.VariableName).PrepareAsync(ct).ConfigureAwait(false);
        if (at == "toptime".Length && name.StartsWith("toptime", StringComparison.Ordinal) || TextCodes.TimeLeaders().IsMatch(name))
            await run.Watched.PrepareAsync(ct).ConfigureAwait(false);
        if (at >= 0 && name.EndsWith("position", StringComparison.Ordinal) && Currency(name[(at + 4)..^8]) is { } rank)
            await run.Board(rank.VariableName).PrepareAsync(ct).ConfigureAwait(false);
        if (at < 0)
        {
            if (StreamValue(name) is not null) return;
            SourceTextQuery? query = name switch
            {
                "streamtitle" or "streamgame" or "streamgamename" or "streamgameid" or "streamtwitchtags" => SourceTextQuery.Channel,
                "adnextduration" or "adsnoozecount" or "twitchadnextduration" or "twitchadsnoozecount"
                    or "adnexttime" or "twitchadnexttime" or "adnextminutes" or "twitchadnextminutes" => SourceTextQuery.Ads,
                "streamislive" or "streamviewercount" => SourceTextQuery.Stream,
                "streamfollowercount" => SourceTextQuery.Followers,
                "streamsubscribercount" or "streamsubscriberpoints" or "twitchsubcount" or "twitchsubpoints" => SourceTextQuery.Subscribers,
                _ when name.StartsWith("streamstart", StringComparison.Ordinal) && Started is null => SourceTextQuery.Stream,
                _ when name.StartsWith("streamuptime", StringComparison.Ordinal) && Uptime is null && !Same(Live, "false") => SourceTextQuery.Stream,
                _ => null,
            };
            if (query.HasValue) await run.FetchAsync(context, Platform, query.Value, "", ct).ConfigureAwait(false);
            return;
        }

        var who = name[..at];
        if (who.StartsWith("random", StringComparison.Ordinal)) return; // the draw belongs to the field
        if (who == "target" && Same(Arg("hasNoTarget"), "true")) return;
        if (who is "streamer" or "bot" or "latestfollower" or "latestsubscriber" && Select(who) is null)
        {
            await run.FetchAsync(context, Platform, who == "latestfollower" ? SourceTextQuery.Followers : SourceTextQuery.Accounts, "", ct).ConfigureAwait(false);
            _people.Remove(who);
        }
        if (who.StartsWith("arg", StringComparison.Ordinal) || who == "target" &&
            (string.IsNullOrEmpty(Arg("targetUserName")) && string.IsNullOrEmpty(Arg("targetUserId")) && string.IsNullOrEmpty(Arg("targetUser"))
                || Same(Arg("targetFound"), "false")))
        {
            var word = LoginWord(who);
            if (word.Length is > 0 and <= 64 && word.All(c => char.IsLetterOrDigit(c) || c is '_' or '-') &&
                !Same(run.Find(Platform, word)?.UserName, word))
            {
                await run.FetchAsync(context, Platform, SourceTextQuery.User, word, ct).ConfigureAwait(false);
                _people.Remove(who);
            }
        }
        var suffix = name[(at + 4)..];
        SourceTextQuery? detail = suffix switch
        {
            "avatar" or "accountage" or "accountdate" or "accountdays" => SourceTextQuery.User,
            "streamgame" or "streamgamename" or "streamtitle" => SourceTextQuery.Channel,
            "streamislive" => SourceTextQuery.Stream,
            "isfollower" or "followage" or "followdate" or "followdays" or "followmonths" or "followyears" => SourceTextQuery.Follow,
            "issubscriber" or "subtier" or "subplan" or "submonths" => SourceTextQuery.Subscription,
            _ => null,
        };
        if (detail.HasValue && Select(who) is { Id.Length: > 0 } person && UserValue(name) is null)
            await run.FetchAsync(context, person.Saved?.Platform ?? person.Site ?? Platform, detail.Value, "id:" + person.Id, ct).ConfigureAwait(false);
    }
}
