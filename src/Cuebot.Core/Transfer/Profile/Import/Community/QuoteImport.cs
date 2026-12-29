using System.Globalization;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Quotes keep their numbers. A number that Cuebot uses already is reported and never taken over.</summary>
internal sealed class QuoteImport(QuoteStore quotes) : IProfileImportPart
{
    private const string Role = "quote";

    public int Order => 40;

    public void Plan(ProfileImportBuilder builder)
    {
        builder.ReplaceLines(SourceSection.Quotes);
        var now = quotes.All().ToDictionary(q => q.Id);
        var comes = false;
        foreach (var rule in QuoteRules.Of(builder.Source, builder.Options.QuoteDates))
        {
            var item = builder.CountedItem(rule.Source.Id, rule.Name, MoveGroup.Quotes, "Quotes", rule.Outcome, rule.Why);
            if (rule.Quote is not { } quote) item.Skip(rule.Why);
            else if (!builder.IsFirst(rule.Source.Id, Role)) item.Skip(rule.Why);
            else
            {
                if (now.TryGetValue(quote.Id, out var taken) && !builder.IsKnown(rule.Source.Id, Role) && QuoteText.Of(taken) != QuoteText.Of(quote))
                    item.Clash("Cuebot has its own quote with this number, which stays. Add the other one by hand under a new number.");
                else if (!builder.Options.Leave.Contains(rule.Source.Id)) comes = true;
                item.Put(QuoteImportStore.Id, Role, QuoteText.Of(quote), quote.Id.ToString(CultureInfo.InvariantCulture));
            }
        }
        if (builder.Options.QuoteDates != SourceDateOrder.Unclear) builder.Answered.Add(QuoteRules.Question);
        if (!comes) return;
        // The other bot gives a new quote the highest number plus one.
        builder.Item(new SourceId(SourceSection.Quotes, QuoteImportStore.Numbering), "Numbers of new quotes", MoveGroup.Quotes, "Setting")
            .Put(QuoteImportStore.Id, "numbering", true, QuoteImportStore.Numbering);
    }
}

/// <summary>
/// A quote in import data. Who said it can be a viewer, and import data holds no viewers: it only says that there is
/// somebody. The other bot has no such field, it writes the name into the text.
/// </summary>
internal sealed record QuoteText(int Id, string Text, string Game, DateTimeOffset? Date, bool HasUser)
{
    public static QuoteText Of(Quote quote) => new(quote.Id, quote.Text, quote.Game, quote.DateUnknown ? null : quote.CreatedAt, quote.User.Length + quote.UserId.Length > 0);
}

internal sealed class QuoteImportStore(QuoteStore quotes) : IImportStore
{
    public const string Id = "quote";
    /// <summary>The key of the one thing that is not a quote: how new quotes are numbered.</summary>
    public const string Numbering = "numbering";

    public string Kind => Id;
    public string Title => "quotes";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var (all, fromHighest) = quotes.State();
        return Read(all, fromHighest, keys);
    }

    private static Dictionary<string, string> Read(IReadOnlyDictionary<int, Quote> all, bool fromHighest, IEnumerable<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            if (key == Numbering)
            {
                if (fromHighest) found[key] = "true";
            }
            else if (all.TryGetValue(Number(key), out var quote)) found[key] = ImportJson.Write(QuoteText.Of(quote));
        }
        return found;
    }

    private static int Number(string key) => int.Parse(key, NumberStyles.None, CultureInfo.InvariantCulture);

    public string Print(string json) => ImportJson.Hash(json);
    public bool Counts(string key) => key != Numbering;
    public string Name(string key, string json) => key == Numbering ? "" : "#" + key;

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var changes = writes.Where(w => w.Key != Numbering).ToDictionary(w => Number(w.Key), w => w.After is null ? null : Quote(ImportJson.Read<QuoteText>(w.After)));
        bool? fromHighest = writes.FirstOrDefault(w => w.Key == Numbering) is { } numbering ? numbering.After is not null : null;
        quotes.ChangeImported(changes, fromHighest, (all, now) => ImportJson.ThrowIfStale(writes, Read(all, now, writes.Select(w => w.Key))));
        return Task.CompletedTask;

        static Quote Quote(QuoteText text) => new() { Id = text.Id, Text = text.Text, Game = text.Game, CreatedAt = text.Date ?? default, DateUnknown = text.Date is null };
    }

    public Exception? TrySave() => quotes.TrySave();
}
