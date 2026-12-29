using System.Globalization;
using System.Net;
using System.Text;
using static Cuebot.Core.Transfer.Profile.Reports.MoveReportBuilder;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>
/// Writes a <see cref="MoveReport"/>: for the streamer as text or a web page, which has the names of their commands and is
/// private, and as an anonymous summary with nothing but counts.
/// </summary>
public static class MoveReportText
{
    private static readonly MoveOutcome[] Outcomes = Enum.GetValues<MoveOutcome>();

    public static string Text(MoveReport report)
    {
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');
        void Heading(string title)
        {
            Line();
            Line(title);
            Line(new string('=', title.Length));
        }

        Line("Import from another bot: report");
        Line(MoveTexts.Headline);
        Line(MoveTexts.NotYet);
        Line();
        foreach (var line in Header(report)) Line(line);
        Line(report.PrivacyNotice);
        if (report.Warnings.Count > 0) Heading("Please read first");
        foreach (var line in report.Warnings) Line("- " + line);

        Heading($"Your commands, timers and events: {N(report.Commands())}");
        foreach (var outcome in Outcomes) Line($"{N(report.Commands(outcome)),8}  {MoveTexts.Title(outcome)}. {MoveTexts.Explain(outcome)}");

        Heading("To do");
        if (report.Tasks.Count == 0) Line("Nothing.");
        foreach (var kind in report.Tasks.GroupBy(t => t.Kind))
        {
            Line(MoveTexts.Title(kind.Key));
            foreach (var task in kind)
            {
                Line("  [ ] " + task.Text);
                if (task.Items.Count > 0) Line("      For: " + string.Join(", ", task.Items));
            }
        }

        if (report.Voices.Count > 0) Heading("Voices");
        foreach (var voice in report.Voices)
        {
            Line("- " + Voice(voice));
            foreach (var note in voice.Notes) Line("    * " + note);
        }

        foreach (var group in report.Items.GroupBy(i => i.Group))
        {
            Heading($"{MoveTexts.Title(group.Key)}: {N(group.Sum(i => i.Count))}");
            foreach (var item in group)
            {
                Line($"- {Title(item)} [{MoveTexts.Title(item.Group, item.Outcome)}]");
                if (item.Detail.Length > 0) Line("    " + item.Detail);
                foreach (var reason in item.Reasons) Line("    * " + Reason(reason));
            }
        }
        foreach (var (title, lines) in Remarks(report))
        {
            Heading(title);
            foreach (var line in lines) Line("- " + line);
        }
        return text.ToString();
    }

    /// <summary>One web page without scripts or anything from outside. All text from the profile is escaped.</summary>
    public static string Html(MoveReport report)
    {
        var html = new StringBuilder();
        void Line(string line) => html.Append(line).Append('\n');
        static string E(string text) => WebUtility.HtmlEncode(text);
        void List(IEnumerable<string> lines)
        {
            Line("<ul>");
            foreach (var line in lines) Line($"<li>{E(line)}</li>");
            Line("</ul>");
        }

        Line("<!DOCTYPE html>");
        Line("<html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">");
        Line("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">");
        Line("<title>Import from another bot: report</title>");
        Line("<style>:root{color-scheme:light dark}body{font:16px/1.5 system-ui,sans-serif;max-width:60rem;overflow-wrap:anywhere;margin:2rem auto;padding:0 1rem}"
            + "table{border-collapse:collapse}td,th{padding:.3rem .8rem .3rem 0;text-align:left;vertical-align:top}td.n{text-align:right;font-weight:700}"
            + "details{margin:.5rem 0}summary{cursor:pointer;font-weight:600}.d{opacity:.75}</style></head><body>");
        Line($"<h1>Import from another bot: report</h1><p><strong>{E(MoveTexts.Headline)}</strong><br>{E(MoveTexts.NotYet)}</p>");
        List([.. Header(report), report.PrivacyNotice]);
        if (report.Warnings.Count > 0)
        {
            Line("<h2>Please read first</h2>");
            List(report.Warnings);
        }
        Line($"<h2>Your commands, timers and events: {N(report.Commands())}</h2><table>");
        foreach (var outcome in Outcomes) Line($"<tr><td class=\"n\">{N(report.Commands(outcome))}</td><th scope=\"row\">{E(MoveTexts.Title(outcome))}</th><td>{E(MoveTexts.Explain(outcome))}</td></tr>");
        Line("</table><h2>To do</h2>");
        if (report.Tasks.Count == 0) Line("<p>Nothing.</p>");
        foreach (var kind in report.Tasks.GroupBy(t => t.Kind))
        {
            Line($"<h3>{E(MoveTexts.Title(kind.Key))}</h3><ul>");
            foreach (var task in kind) Line($"<li>{E(task.Text)}{(task.Items.Count > 0 ? $"<br><span class=\"d\">For: {E(string.Join(", ", task.Items))}</span>" : "")}</li>");
            Line("</ul>");
        }
        if (report.Voices.Count > 0)
        {
            Line("<h2>Voices</h2><ul>");
            foreach (var voice in report.Voices)
            {
                Line($"<li>{E(Voice(voice))}");
                if (voice.Notes.Count > 0) List(voice.Notes);
                Line("</li>");
            }
            Line("</ul>");
        }
        Line("<h2>Everything found</h2>");
        foreach (var group in report.Items.GroupBy(i => i.Group))
        {
            Line($"<details><summary>{E(MoveTexts.Title(group.Key))}: {N(group.Sum(i => i.Count))}</summary><ul>");
            foreach (var item in group)
            {
                Line($"<li><strong>{E(Title(item))}</strong>: {E(MoveTexts.Title(item.Group, item.Outcome))}{(item.Detail.Length > 0 ? $"<br><span class=\"d\">{E(item.Detail)}</span>" : "")}");
                if (item.Reasons.Count > 0) List(item.Reasons.Select(Reason));
                Line("</li>");
            }
            Line("</ul></details>");
        }
        foreach (var (title, lines) in Remarks(report))
        {
            Line($"<h2>{E(title)}</h2>");
            List(lines);
        }
        Line("</body></html>");
        return html.ToString();
    }

    /// <summary>
    /// Counts by type and outcome and Cuebot's version, and nothing else: no names, texts, IDs, dates or paths. The kinds are
    /// the keys of Cuebot's own list.
    /// </summary>
    public static string Anonymous(MoveReport report)
    {
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');
        Line("Cuebot: anonymous summary of a report about another bot");
        Line($"Cuebot version: {report.CuebotVersion}");
        Line("Only counts. No names, texts, IDs or file paths.");
        Line();
        foreach (var group in report.Items.GroupBy(i => i.Group))
        {
            Line($"{MoveTexts.Title(group.Key)}: {N(group.Sum(i => i.Count))}");
            foreach (var outcome in group.GroupBy(i => i.Outcome).OrderBy(o => o.Key)) Line($"  {MoveTexts.Title(group.Key, outcome.Key)}: {N(outcome.Sum(i => i.Count))}");
        }
        Line();
        Line("Kinds found:");
        foreach (var kind in report.Kinds) Line($"  {kind.Key}: {N(kind.Count)}");
        Line();
        Line("Text codes (items that use one):");
        foreach (var status in Enum.GetValues<TextCodeStatus>()) Line($"  {status}: {N(report.Items.Count(i => i.TextCodes.Any(c => c.Status == status)))}");
        Line();
        Line($"Not recognised: {N(report.UnknownCount)}");
        Line($"Details that do not come over: {N(report.LeftBehindCount)}");
        Line($"Not accounted for: {N(report.NotAccountedFor)}");
        return text.ToString();
    }

    private static IEnumerable<string> Header(MoveReport report)
    {
        if (report.ProfileName.Length > 0) yield return "Profile: " + report.ProfileName;
        if (report.Saved is { } saved) yield return "Backup from: " + saved.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        yield return "Made with Cuebot " + report.CuebotVersion;
    }

    private static IEnumerable<(string Title, IReadOnlyList<string> Lines)> Remarks(MoveReport report)
    {
        if (report.Unknown.Count > 0) yield return ("Not known to Cuebot", report.Unknown);
        if (report.Notes.Count > 0) yield return ("Good to know", report.Notes);
        yield return ("Did Cuebot count everything?", [.. report.Totals.Where(t => t.Found > 0 || t.NotAccountedFor != 0)
            .Select(t => $"{MoveTexts.Title(t.Section)}: found {N(t.Found)}, in this report {N(t.Placed)}, not accounted for {N(t.NotAccountedFor)}")]);
    }

    private static string Title(MoveItem item) => item.Count == 1 ? item.Name : $"{item.Name}: {N(item.Count)}";

    /// <summary>"joanna (Amazon Polly), 3 steps. In Cuebot: … Voice alias: …"</summary>
    public static string Voice(MoveVoice voice) => $"{voice.Source} ({voice.Service}), {N(voice.Steps)} {(voice.Steps == 1 ? "step" : "steps")}."
        + (voice.Speaks.Length > 0 ? $" In Cuebot: {voice.Speaks}." : "") + (voice.Alias.Length > 0 ? $" Voice alias: \"{voice.Alias}\"." : "");

    /// <summary>"Step 2 (Sound): Works in Cuebot after you pick the file."</summary>
    public static string Reason(MoveReason reason) => reason.Where.Length > 0 ? $"{reason.Where}: {reason.Text}" : reason.Text;
}
