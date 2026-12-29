namespace Cuebot.Core.Transfer.Profile;

internal sealed class SourceQuoteReader(SourceDatabase database, SourceCleaner cleaner, SourceReadLog log, SourceProfileLimits limits)
{
    private const SourceSection Section = SourceSection.Quotes;

    public (IReadOnlyList<SourceQuote> Quotes, SourceDateOrder Order) Read(Action<long> progress, CancellationToken cancel)
    {
        var columns = database.Columns("Quotes");
        if (columns is null || !columns.Contains("ID") || !columns.Contains("Quote"))
        {
            log.State(Section, SourceSectionState.Missing);
            return ([], SourceDateOrder.Unclear);
        }
        log.State(Section, SourceSectionState.Read);
        var names = new List<string> { "ID", "Quote" };
        var game = Add("GameName");
        var date = Add("DateTime");
        // Newer versions may save more about a quote.
        var others = database.Filled("Quotes", [.. columns.Where(c => !names.Contains(c, StringComparer.OrdinalIgnoreCase))]);
        if (others > 0) log.Unknown(Section, "Quote", "", others);
        var rows = new List<(SourceId Id, long Number, string Text, string? Game, string? Date)>();
        var copies = new Dictionary<long, int>();
        long count = 0, size = 0;
        foreach (var row in database.Rows("Quotes", names, limits.RowBytes, cancel))
        {
            if (++count > limits.Quotes) throw SourceProfileException.TooLarge("The list of quotes");
            var number = row.Integer(0);
            var id = new SourceId(Section, number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");
            var text = row.Text(1);
            SourceProblemCode? problem = number is null ? SourceProblemCode.NoId : row.IsTooLarge(1) ? SourceProblemCode.TooLarge : text is null ? SourceProblemCode.Unreadable : null;
            log.Row(Section, problem is null);
            if (problem is { } code) log.Problem(code, id);
            else
            {
                // A repeated number gets its own decision. Skipping it must not skip the first quote too.
                var key = number!.Value;
                var copy = copies[key] = copies.GetValueOrDefault(key) + 1;
                if (copy > 1) id = id.Inside("copy", copy);
                rows.Add((id, key, Clean(text!, "Quote", id), Optional(row, game, "GameName", id), Optional(row, date, "DateTime", id)));
            }
            progress(count);
        }
        var order = SourceQuoteDates.Order(rows.Select(r => r.Date));
        return ([.. rows.Select(r => Quote(r, order))], order);

        string Clean(string text, string field, SourceId id)
        {
            size += System.Text.Encoding.UTF8.GetByteCount(text);
            if (size > limits.QuoteBytes) throw SourceProfileException.TooLarge("The list of quotes");
            return cleaner.Text(text, SecretTextKind.Plain, new SourcePlace(id).In(field));
        }

        int Add(string name)
        {
            if (!columns.Contains(name)) return -1;
            names.Add(name);
            return names.Count - 1;
        }

        string? Optional(SourceRow row, int column, string field, SourceId id)
        {
            if (column < 0 || (row.IsEmpty(column) && !row.IsTooLarge(column))) return null;
            if (row.Text(column) is { } text) return string.IsNullOrWhiteSpace(text) ? null : Clean(text, field, id);
            log.Problem(SourceProblemCode.BadText, id, field);
            return null;
        }
    }

    private SourceQuote Quote((SourceId Id, long Number, string Text, string? Game, string? Date) row, SourceDateOrder order)
    {
        var (date, status) = SourceQuoteDates.Read(row.Date, order);
        if (status == SourceDateStatus.Unreadable) log.Problem(SourceProblemCode.BadDate, row.Id, "DateTime");
        return new SourceQuote { Id = row.Id, Number = row.Number, Text = row.Text, Game = row.Game, Date = date, DateStatus = status, DateText = row.Date };
    }
}
