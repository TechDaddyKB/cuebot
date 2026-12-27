using System.Text.Json;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>Reads the command rows: once for webhook ids and logins, once for the commands.</summary>
internal sealed class SourceCommandReader(SourceDatabase database, SourceReadLog log, SourceProfileLimits limits, string profileId)
{
    private const string Table = "Commands";
    private const long WebhookTypeId = 10;

    private bool _present;
    private bool _hasType;

    /// <summary>
    /// The new id of each webhook. The old one is half of a public address that runs the command, so it does not enter the model.
    /// </summary>
    public IReadOnlyDictionary<Guid, Guid> Prepare(HashSet<string> secrets, CancellationToken cancel)
    {
        var webhooks = new Dictionary<Guid, Guid>();
        var columns = database.Columns(Table);
        _present = columns is not null && columns.Contains("ID") && columns.Contains("Data");
        if (!_present) return webhooks;
        _hasType = columns!.Contains("TypeID");
        foreach (var row in Rows(cancel))
        {
            var webhook = _hasType && row.Integer(2) == WebhookTypeId;
            if (row.Bytes(1) is not { } bytes)
            {
                if (webhook && Guid.TryParse(row.Text(0), out var lone)) webhooks.TryAdd(lone, SourceProfileIds.Derive(profileId, lone.ToString("D")));
                continue;
            }
            webhook |= bytes.AsSpan().IndexOf("WebhookCommandModel"u8) >= 0;
            if (!webhook && bytes.AsSpan().IndexOf("AitumActionModel"u8) < 0) continue;
            Guid? inner = null;
            if (Parse(bytes) is { } json)
            {
                using (json)
                {
                    CollectStreamKeys(json.RootElement, secrets);
                    if (SourceCleaner.Property(json.RootElement, "ID") is { } value && value.TryGetGuidLoose(out var own)) inner = own;
                }
            }
            if (!webhook) continue;
            var saved = Guid.TryParse(row.Text(0), out var id) ? id : inner;
            if (saved is not { } old || old == Guid.Empty) continue;
            var changed = SourceProfileIds.Derive(profileId, old.ToString("D"));
            webhooks.TryAdd(old, changed);
            if (inner is { } other && other != Guid.Empty) webhooks.TryAdd(other, changed);
        }
        return webhooks;
    }

    public IReadOnlyList<SourceCommand> Read(SourceCleaner cleaner, Action<long> progress, CancellationToken cancel)
    {
        const SourceSection section = SourceSection.Commands;
        log.State(section, _present ? SourceSectionState.Read : SourceSectionState.Missing);
        var commands = new List<SourceCommand>();
        if (!_present) return commands;
        var ids = new HashSet<SourceId>();
        long rows = 0, size = 0;
        foreach (var row in Rows(cancel))
        {
            if (++rows > limits.Commands) throw SourceProfileException.TooLarge("The list of commands");
            var command = Read(row);
            log.Row(section, command is not null);
            if (command is not null) commands.Add(command);
            progress(rows);
        }
        return commands;

        SourceCommand? Read(SourceRow row)
        {
            var saved = Guid.TryParse(row.Text(0), out var rowId) ? cleaner.Changed(rowId) : Guid.Empty;
            var type = _hasType ? row.Integer(2) : null;
            var bytes = row.Bytes(1);
            size += bytes?.Length ?? 0;
            if (size > limits.CommandBytes) throw SourceProfileException.TooLarge("The list of commands");
            using var json = bytes is null ? null : Parse(bytes);
            if (json is null || json.RootElement.ValueKind != JsonValueKind.Object)
            {
                log.Problem(row.IsTooLarge(1) ? SourceProblemCode.TooLarge : SourceProblemCode.Unreadable, SourceId.Of(section, saved));
                return null;
            }
            var own = cleaner.IdIn(json.RootElement) is { } inner && inner != Guid.Empty ? inner : saved;
            if (own == Guid.Empty)
            {
                log.Problem(SourceProblemCode.NoId, new SourceId(section, ""));
                return null;
            }
            var id = SourceId.Of(section, own);
            if (own != saved) log.Problem(SourceProblemCode.IdMismatch, id);
            if (!ids.Add(id))
            {
                log.Problem(SourceProblemCode.DuplicateId, id);
                for (var copy = 2; !ids.Add(id); copy++) id = SourceId.Of(section, own).Inside("copy", copy);
            }
            var command = cleaner.Command(json.RootElement, id, type == WebhookTypeId)!;
            if (type is not null && command.Type is { } inside && inside.Number != type) log.Problem(SourceProblemCode.TypeMismatch, id);
            return command;
        }
    }

    private IEnumerable<SourceRow> Rows(CancellationToken cancel) => database.Rows(Table, _hasType ? ["ID", "Data", "TypeID"] : ["ID", "Data"], limits.RowBytes, cancel);

    private JsonDocument? Parse(byte[] bytes)
    {
        try
        {
            return JsonDocument.Parse(bytes, SourceCleaner.Json(limits));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One kind of step can hold the stream key.</summary>
    private static void CollectStreamKeys(JsonElement json, HashSet<string> secrets)
    {
        if (json.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in json.EnumerateArray()) CollectStreamKeys(item, secrets);
        }
        else if (json.ValueKind == JsonValueKind.Object)
        {
            if (SourceCleaner.Property(json, "$type") is { ValueKind: JsonValueKind.String } label && SourceSchema.ShortName(SourceCleaner.String(label)) == "AitumActionModel"
                && SourceCleaner.Property(json, "ActionType") is { } type && SourceCleaner.Whole(type) is 20
                && SourceCleaner.Property(json, "Value") is { ValueKind: JsonValueKind.String } value && SourceCleaner.String(value) is { Length: > 0 } key) secrets.Add(key);
            foreach (var property in json.EnumerateObject()) CollectStreamKeys(property.Value, secrets);
        }
    }
}
