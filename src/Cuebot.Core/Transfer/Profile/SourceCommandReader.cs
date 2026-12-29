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
    public IReadOnlyDictionary<Guid, Guid> Prepare(JsonElement settings, HashSet<string> secrets, CancellationToken cancel)
    {
        var webhooks = new Dictionary<Guid, Guid>();
        Collect(settings, secrets, webhooks, profileId);
        var columns = database.Columns(Table);
        _present = columns is not null && columns.Contains("ID") && columns.Contains("Data");
        if (!_present) return webhooks;
        _hasType = columns!.Contains("TypeID");
        long rows = 0, size = 0;
        foreach (var row in Rows(cancel))
        {
            var bytes = row.Bytes(1);
            size += bytes?.Length ?? 0;
            if (++rows > limits.Commands || size > limits.CommandBytes) throw SourceProfileException.TooLarge("The list of commands");
            var saved = Guid.TryParse(row.Text(0), out var id) ? id : Guid.Empty;
            var webhook = _hasType && row.Integer(2) == WebhookTypeId;
            using var json = bytes is null ? null : Parse(bytes);
            if (json is not null) Collect(json.RootElement, secrets, webhooks, profileId, saved, webhook);
            else
            {
                if (webhook && saved != Guid.Empty) webhooks.TryAdd(saved, SourceProfileIds.Derive(profileId, saved.ToString("D")));
                if (bytes is not null) CollectPrefix(bytes, secrets);
            }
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

    // Read labels as JSON, including escapes. A nested command has its own id, not its parent's.
    internal static void Collect(JsonElement json, HashSet<string> secrets, Dictionary<Guid, Guid> webhooks, string profileId, Guid saved = default, bool webhook = false)
    {
        if (json.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in json.EnumerateArray()) Collect(item, secrets, webhooks, profileId);
            return;
        }
        if (json.ValueKind != JsonValueKind.Object) return;
        var kind = SourceCleaner.Property(json, "$type") is { ValueKind: JsonValueKind.String } label ? SourceSchema.ShortName(SourceCleaner.String(label)) : null;
        if (webhook || kind == "WebhookCommandModel" || SourceCleaner.Property(json, "Type") is { } type && SourceCleaner.Whole(type) == WebhookTypeId
            && SourceCleaner.Property(json, "IsEnabled") is not null && SourceCleaner.Property(json, "Actions") is not null)
        {
            var own = SourceCleaner.Property(json, "ID") is { } value && value.TryGetGuidLoose(out var id) ? id : Guid.Empty;
            var old = saved == Guid.Empty ? own : saved;
            var changed = SourceProfileIds.Derive(profileId, old.ToString("D"));
            if (old != Guid.Empty) webhooks.TryAdd(old, changed);
            if (own != Guid.Empty) webhooks.TryAdd(own, changed);
        }
        var privateValue = kind == "AitumActionModel" && SourceCleaner.Property(json, "ActionType") is { } mode
            && SourceCleaner.Whole(mode) is 19 or 20;
        foreach (var property in json.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
            {
                Collect(property.Value, secrets, webhooks, profileId);
                continue;
            }
            string name;
            try { name = property.Name; }
            catch (InvalidOperationException) { continue; }
            if (privateValue && name == "Value" || SecretNames.IsNeverRead(name))
                Remember(secrets, SourceCleaner.String(property.Value));
            else if (SecretNames.SoundsSecret(name) && SourceCleaner.String(property.Value) is { } text && !SecretScanner.IsPlaceholder(text))
                Remember(secrets, text);
        }
    }

    // A truncated command can still identify a key pasted into a different, readable command.
    private void CollectPrefix(byte[] bytes, HashSet<string> secrets)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = limits.JsonDepth, CommentHandling = JsonCommentHandling.Skip });
        try
        {
            while (reader.Read())
                if (reader.TokenType == JsonTokenType.PropertyName && IsSecret(reader.GetString()!) && reader.Read() && reader.TokenType == JsonTokenType.String)
                    Remember(secrets, reader.GetString());
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }   // counted on the second pass
    }

    private static bool IsSecret(string name) => SecretNames.IsNeverRead(name) || SecretNames.SoundsSecret(name);

    private static void Remember(HashSet<string> secrets, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (text.Length > 65536 || secrets.Count > 4096) throw SourceProfileException.TooLarge("The list of private values");
        secrets.Add(text);
        if (text.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            secrets.Add(text[(text.IndexOf(' ') + 1)..].Trim());
    }
}
