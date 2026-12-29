using Cuebot.Core.Quotes;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>Quotes with their numbers. The fields are those of Streamer.bot's documented QuoteData.</summary>
internal sealed class QuotesPart(SbViewers viewers, QuoteStore quotes) : IStreamerBotPart
{
    public string Id => "quotes";
    public int Order => 40;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        if (SbJson.Arr(source.Json(StreamerBotSource.Quotes), "quotes") is not { Count: > 0 } nodes) return null;
        var file = viewers.Read(source);
        var all = new Dictionary<int, (Quote Quote, SbViewer? Who)>();
        foreach (var node in SbJson.Objects(nodes))
        {
            var text = SbJson.Str(node, "quote", "text")?.Trim() ?? "";
            var number = SbJson.Int(node, "id", "number", "quoteId") ?? 0;
            if (number <= 0 || number == int.MaxValue || text.Length == 0) continue;
            var platform = SbJson.Str(node, "platform", "type")?.Trim() ?? "";
            var date = SbTime.Of(SbJson.Str(node, SbTime.QuoteNames));
            all.TryAdd(number, (new Quote
            {
                Id = number, Text = text, Platform = SbViewers.Platforms.GetValueOrDefault(platform, platform),
                User = SbJson.Str(node, "user", "userName")?.Trim().TrimStart('@') ?? "", UserId = SbJson.Str(node, "userId")?.Trim() ?? "",
                Game = SbJson.Str(node, "gameName", "game")?.Trim() ?? "", CreatedAt = date ?? default, DateUnknown = date is null,
            }, file.Of(platform, SbJson.Str(node, "userId"))));
        }
        var notes = new SbNotes();
        notes.Say(nodes.Count - all.Count, "1 quote stays out: it has no text or number, or its number is there twice.", "{0} quotes stay out: they have no text or number, or their number is there twice.");
        viewers.Choose(all.Values.Select(q => q.Who).OfType<SbViewer>(), notes, " of the quotes. The quotes come over without that name");
        return new StreamerBotPartPlan
        {
            Title = "Quotes",
            Text = SbNotes.Text(all.Count, "1 quote with its number, date and game.", "{0} quotes with their numbers, dates and games."),
            Clashes = Changes(Coming(all), replace: true).Clashes,
            Notes = notes,
            Write = write =>
            {
                var coming = Coming(all);
                var (changes, clashes) = Changes(coming, write.Replace);
                List<string> toDo = [];
                (IReadOnlyDictionary<int, Quote?> Before, int Next)? there = null;
                var undoDates = () => { };
                var undo = SbWriting.Carry(() =>
                {
                    undoDates = viewers.Record(changes.Keys.Select(n => coming[n].Who).OfType<SbViewer>().Distinct(), toDo);
                    if (changes.Count > 0) there = quotes.Put(changes);
                    SbWriting.Check(quotes.TrySave());
                }, () =>
                {
                    if (there is { } old) quotes.Put(old.Before, old.Next);
                    undoDates();
                    SbWriting.Check(quotes.TrySave());
                });
                var lines = new SbNotes();
                lines.Say(changes.Count, "1 quote was saved.", "{0} quotes were saved.");
                if (!write.Replace) lines.Say(clashes, "1 quote stays out, because Cuebot has another quote with its number.", "{0} quotes stay out, because Cuebot has other quotes with their numbers.");
                return Task.FromResult(new StreamerBotPartDone(lines, undo, toDo));
            },
        };
    }

    /// <summary>The quotes are the stream's own and all come. Who said it only comes when that viewer may.</summary>
    private Dictionary<int, (Quote Quote, SbViewer? Who)> Coming(Dictionary<int, (Quote Quote, SbViewer? Who)> all)
    {
        var chosen = viewers.Choose(all.Values.Select(q => q.Who).OfType<SbViewer>(), []);
        return all.ToDictionary(q => q.Key, q => q.Value.Who is not { } who || chosen.Contains(who) ? q.Value : (Nameless(q.Value.Quote), null));

        static Quote Nameless(Quote q) => new() { Id = q.Id, Text = q.Text, Platform = q.Platform, Game = q.Game, CreatedAt = q.CreatedAt, DateUnknown = q.DateUnknown };
    }

    private (Dictionary<int, Quote?> Changes, int Clashes) Changes(Dictionary<int, (Quote Quote, SbViewer? Who)> coming, bool replace)
    {
        var there = quotes.State().Quotes;
        var changes = new Dictionary<int, Quote?>();
        var clashes = 0;
        foreach (var (number, (quote, _)) in coming)
        {
            var now = there.GetValueOrDefault(number);
            var differs = now is not null && now.Text.Trim() != quote.Text;
            if (differs) clashes++;
            if (now is null || differs && replace) changes[number] = quote;
        }
        return (changes, clashes);
    }
}
