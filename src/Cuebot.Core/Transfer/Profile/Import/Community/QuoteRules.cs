using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What becomes of a quote. The report and the import both ask here, so they say the same.</summary>
/// <param name="Quote">As Cuebot will have it, or null when it cannot come over.</param>
/// <param name="Name">The line of the report it is counted in. Quotes are never listed one by one.</param>
/// <param name="Why">The reason for the outcome, or "".</param>
/// <param name="IsHidden">Something secret was taken out of it.</param>
internal sealed record QuoteRules(SourceQuote Source, Quote? Quote, string Name, MoveOutcome Outcome, string Why, bool IsHidden)
{
    public const string Question = "Were your quote dates saved as day-month or month-day? The backup does not say.";

    /// <param name="order">What the streamer said about unclear dates.</param>
    public static IEnumerable<QuoteRules> Of(SourceProfile profile, SourceDateOrder order = SourceDateOrder.Unclear)
    {
        var numbers = new HashSet<int>();
        var secret = profile.Report.Redactions.Where(r => r.Item.Section == SourceSection.Quotes).Select(r => r.Item).ToHashSet();
        foreach (var source in profile.Quotes)
        {
            var hidden = secret.Contains(source.Id);
            if (string.IsNullOrWhiteSpace(source.Text) || source.Number is < 1 or >= int.MaxValue)
            {
                yield return Line(null, "Quotes Cuebot cannot use", MoveOutcome.StaysOff, "They have no text, or no number that viewers can type.");
                continue;
            }
            if (!numbers.Add((int)source.Number))
            {
                yield return Line(null, "Quotes with a number used twice", MoveOutcome.StaysOff, "Only the first quote with a number can move.");
                continue;
            }
            var (date, status) = (source.Date, source.DateStatus);
            if (status == SourceDateStatus.Unclear && order != SourceDateOrder.Unclear) (date, status) = SourceQuoteDates.Read(source.DateText, order);
            var quote = new Quote { Id = (int)source.Number, Text = source.Text.Trim(), Game = source.Game?.Trim() ?? "", CreatedAt = date ?? default, DateUnknown = date is null };
            yield return status switch
            {
                SourceDateStatus.Unclear => Line(quote, "Quotes with an unclear date", MoveOutcome.NeedsYou, Question),
                SourceDateStatus.Unreadable => Line(quote, "Quotes with an unreadable date", MoveOutcome.Differs, "The quote moves without its date."),
                SourceDateStatus.None => Line(quote, "Quotes without a date", MoveOutcome.Ready, ""),
                _ => Line(quote, "Quotes", MoveOutcome.Ready, ""),
            };

            QuoteRules Line(Quote? made, string name, MoveOutcome outcome, string why) => new(source, made, name + (hidden ? ", with hidden text" : ""), outcome, why, hidden);
        }
    }
}
