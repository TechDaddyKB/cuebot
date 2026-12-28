namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>What the streamer set and the import did not use, named under the item it belongs to.</summary>
public sealed partial class MoveReportBuilder
{
    private readonly SourceReads? _reads;
    private readonly IReadOnlySet<SourceId> _planned;
    private readonly HashSet<SourceCommand> _untouched = new(ReferenceEqualityComparer.Instance);

    /// <summary>One item, or one part of it. An item that does not come over has a reason that stands for all of it.</summary>
    private void Details(Draft draft, SourceFields fields, string where)
    {
        if (_reads is null || draft.Id is not { } id || !_planned.Contains(id)) return;
        var left = new List<string>();
        Unused(fields, left);
        if (left.Count == 0) return;
        draft.AddDetails(where, left);
        _detailCount += left.Count;
    }

    private long _detailCount;

    private void Unused(SourceFields fields, List<string> left)
    {
        if (_reads!.Covers(fields)) return;
        var at = -1;
        foreach (var (name, value) in fields)
        {
            at++;
            if (SourceDetails.IsInternal(fields.Record, name)) continue;
            if (_reads.Saw(fields, at)) Inside(fields.Record, name, value, left);
            else
            {
                Untouched(value);
                if (SourceDetails.IsSet(fields.Record, name, value)) Add(left, SourceDetails.Label(fields.Record, name));
            }
        }
    }

    private void Inside(string? type, string name, SourceValue value, List<string> left)
    {
        foreach (var item in value.Items) Inside(type, name, item, left);
        if (value.Kind != SourceValueKind.Map) return;
        // The keys of a dictionary are private. Its values can still be records with their own options.
        if (value.Fields.Record is null)
        {
            foreach (var (_, entry) in value.Fields) Inside(type, name, entry, left);
        }
        else if (_reads!.Reached(value.Fields)) Unused(value.Fields, left);
        else if (SourceDetails.IsSet(value.Fields)) Add(left, SourceDetails.Label(type, name));
    }

    private void Untouched(SourceValue value)
    {
        if (value.Command is { } command) _untouched.Add(command);
        foreach (var item in value.Items) Untouched(item);
        if (value.Kind == SourceValueKind.Map)
            foreach (var (_, inner) in value.Fields) Untouched(inner);
    }

    private static void Add(List<string> left, string label)
    {
        if (!left.Contains(label, StringComparer.Ordinal)) left.Add(label);
    }
}
