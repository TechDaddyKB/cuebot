using System.Text.Json.Nodes;
using Cuebot.Core.Logging;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>A Streamer.bot folder ready to review: its actions, commands and timers like any import, and the parts next to them.</summary>
public sealed class StreamerBotFolderPlan
{
    public required StreamerBotSource Source { get; init; }

    /// <summary>Actions, commands, queues and timers; reviewed and settled like a pasted export. Null when there are none.</summary>
    public ImportPlan? Items { get; init; }

    public required IReadOnlyList<StreamerBotPartPlan> Parts { get; init; }

    /// <summary>Where Cuebot has a different value already, take Streamer.bot's.</summary>
    public bool Replace { get; set; }
}

public sealed class StreamerBotFolderResult
{
    /// <summary>What the actions, commands and timers became; for "Enable imported items".</summary>
    public required ImportChanges Items { get; init; }

    public required IReadOnlyList<string> Lines { get; init; }
    public required IReadOnlyList<string> ToDo { get; init; }
}

/// <summary>
/// Moves a whole Streamer.bot folder: what an export text has, and everything it lacks (<see cref="IStreamerBotPart"/>). All of it
/// or nothing, always after a backup. Nothing imported runs, connects or starts because of it.
/// </summary>
public sealed class StreamerBotFolderImport(TransferService transfer, Func<IEnumerable<IStreamerBotPart>> parts, AppLog log)
{
    /// <summary>Makes a complete backup and returns its name, or null when there is nothing to back up. The app sets it.</summary>
    public Func<string?>? Backup { get; set; }

    /// <summary>The user did this one of <see cref="StreamerBotFolderResult.ToDo"/>, so it is not shown again.</summary>
    public void ToDoDone(string task) => transfer.ToDoDone(task);

    /// <summary>Reads and plans; changes nothing. Slow: not on the UI thread.</summary>
    /// <exception cref="StreamerBotFolderException">It cannot be read.</exception>
    public StreamerBotFolderPlan Open(string path, CancellationToken cancel = default)
    {
        var source = StreamerBotSource.Open(path, cancel);
        var plans = new List<StreamerBotPartPlan>();
        foreach (var part in parts().OrderBy(p => p.Order).ThenBy(p => p.Id, StringComparer.Ordinal))
        {
            cancel.ThrowIfCancellationRequested();
            if (part.Plan(source) is not { } plan) continue;
            plan.PartId = part.Id;
            plans.Add(plan);
        }
        var items = ExportOf(source) is { } export ? transfer.PreviewStreamerBot(export) : null;
        // Opening the same folder again must not give a second copy of everything; the user can still choose one.
        foreach (var item in items?.Items.Where(i => i.HasConflict) ?? []) item.Mode = ImportMode.Skip;
        log.Info("Import", $"Read a Streamer.bot folder: {items?.Items.Count ?? 0} items, {plans.Count} kinds of other data");
        return new StreamerBotFolderPlan { Source = source, Items = items, Parts = plans };
    }

    /// <summary>The folder's files as the JSON its own export has, or null when it has no actions, commands, queues or timers.</summary>
    internal static string? ExportOf(StreamerBotSource source)
    {
        var data = new JsonObject();
        Add("actions", source.Json(StreamerBotSource.Actions), "actions");
        Add("queues", source.Json(StreamerBotSource.Actions), "queues");
        Add("commands", source.Json(StreamerBotSource.Commands), "commands");
        Add("timers", SbJson.Obj(source.Json(StreamerBotSource.Settings), "timedActions"), "timers");
        if (data.Count == 0) return null;
        NameRewards(data, source);
        StreamerBotNames.AddTo(SbJson.Arr(data, "actions"), source);
        var version = SbJson.Str(source.Json(StreamerBotSource.Actions), "version");
        return new JsonObject { ["meta"] = new JsonObject { ["name"] = "Streamer.bot" }, ["version"] = version, ["data"] = data }.ToJsonString();

        void Add(string name, JsonObject? from, string list)
        {
            if (SbJson.Arr(from, list) is { Count: > 0 } items) data[name] = items.DeepClone();
        }
    }

    // Reward triggers hold only the reward's id. The folder knows the title, of a deleted reward too when somebody used it.
    private static void NameRewards(JsonObject data, StreamerBotSource source)
    {
        var names = SbJson.Objects(SbJson.Arr(source.Json(StreamerBotSource.Rewards), "rewards")).Select(r => (Id: SbJson.Str(r, "id"), Name: SbJson.Str(r, "name")))
            .Concat(source.Table(StreamerBotSource.KickDb, "channelRewards").Select(r => (Id: (string?)r.Text("_id"), Name: (string?)r.Text("title"))))
            .Concat(source.Table(StreamerBotSource.TwitchDb, "rewardRedemptions").OrderByDescending(r => r.Time("redeemedAt")).Select(r => (Id: (string?)r.Text("rewardId"), Name: (string?)r.Text("name"))))
            .Where(r => r is { Id.Length: > 0, Name.Length: > 0 }).GroupBy(r => r.Id!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Name!, StringComparer.OrdinalIgnoreCase);
        foreach (var trigger in SbJson.Objects(SbJson.Arr(data, "actions")).SelectMany(a => SbJson.Objects(SbJson.Arr(a, "triggers"))))
            if (SbJson.Str(trigger, "rewardName") is null or "" && SbJson.Str(trigger, "rewardId") is { } id && names.TryGetValue(id, out var name)) trigger["rewardName"] = name;
    }

    /// <summary>Carries it out: all of it, or nothing.</summary>
    /// <exception cref="ImportBackupException">The backup failed, so nothing was changed. Ask, then go on with <see cref="ImportOptions.ContinueWithoutBackup"/>.</exception>
    /// <exception cref="ImportFailedException">Something could not be written. It says whether everything is as it was.</exception>
    public async Task<StreamerBotFolderResult> ApplyAsync(StreamerBotFolderPlan plan, ImportOptions? options = null, CancellationToken cancel = default)
    {
        List<string> lines = [], toDo = [];
        var items = plan.Items ?? transfer.Empty();
        var changes = await transfer.ApplyAsync(items, (options ?? new()) with { Backup = Backup ?? (() => null), Also = WritePartsAsync }).ConfigureAwait(false);
        transfer.KeepToDo(toDo);
        return new StreamerBotFolderResult { Items = changes, Lines = lines, ToDo = toDo };

        async Task WritePartsAsync(ImportChanges written)
        {
            var write = new StreamerBotWrite { Replace = plan.Replace, Ids = written.Ids, Actions = [.. written.Actions.Select(a => a.Id)], Cancel = cancel };
            var undo = new Stack<Func<Task>>();
            try
            {
                foreach (var part in plan.Parts.Where(p => p.Include))
                {
                    cancel.ThrowIfCancellationRequested();
                    var done = await part.Write(write).ConfigureAwait(false);
                    undo.Push(done.Undo);
                    lines.AddRange(done.Lines);
                    toDo.AddRange((done.ToDo ?? []).Except(toDo));   // two parts can need the same thing
                }
            }
            catch (Exception ex)
            {
                var problems = new List<Exception>();
                while (undo.TryPop(out var step))
                {
                    try { await step().ConfigureAwait(false); }
                    catch (Exception undoError) { problems.Add(undoError); }
                }
                if (problems.Count > 0) throw new ImportPartsNotPutBackException(ex, problems);
                throw;
            }
        }
    }
}

/// <summary>A part failed, and so did putting back an earlier one.</summary>
public sealed class ImportPartsNotPutBackException(Exception first, IReadOnlyList<Exception> undo)
    : Exception(first.Message, new AggregateException([first, .. undo]));
