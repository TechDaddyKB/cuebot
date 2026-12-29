using System.Text.Json.Nodes;
using Cuebot.Core.SystemTools;
using static Cuebot.Core.Transfer.StreamerBot.Folder.StreamerBotSettingsImport;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>File watchers, file tails and the programs process triggers wait for. They come over switched off.</summary>
internal sealed class StreamerBotWatchersPart(WatcherService watchers) : IStreamerBotPart
{
    public string Id => "watchers";
    public int Order => 76;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var (folders, tails, programs) = (StreamerBotNames.FileWatchers(source), StreamerBotNames.FileTails(source), StreamerBotNames.WatchedPrograms(source));
        if (folders.Count + tails.Count + programs.Count == 0) return null;
        var wanted = Wanted(source, folders, tails, programs);
        var unreadable = folders.Count + tails.Count + programs.Count - wanted.Count;
        List<string> notes = [];
        if (unreadable > 0) notes.Add($"{Count(unreadable, "watcher has", "watchers have")} no path Cuebot can use, or the same name as another one, and stay out.");
        if (folders.Any(f => SbJson.Bool(f, "asJson") == true))
            notes.Add("Cuebot's file watchers hand over a changed file as lines, not as JSON values. Use \"JSON get value\" steps for those.");
        return new StreamerBotPartPlan
        {
            Title = "Watchers",
            Text = $"{Count(wanted.Count, "watcher", "watchers")} for files, folders and programs. They come over switched off.",
            Clashes = Compare(wanted).Count(c => c.Clash),
            Notes = notes,
            Write = write =>
            {
                List<StreamerBotSetting> taken = [];
                var kept = 0;
                // Compared with the live definitions, so inside the service's lock.
                var undo = watchers.Import(s =>
                {
                    var now = Compare(wanted, s);
                    taken = [.. now.Where(c => c.Differs && (write.Replace || !c.Clash))];
                    kept = now.Count(c => c.Differs) - taken.Count;
                    taken.ForEach(c => c.Write());
                });
                List<string> lines = [];
                if (taken.Count > 0) lines.Add($"{Count(taken.Count, "watcher", "watchers")} brought over, switched off.");
                if (kept > 0) lines.Add($"{Count(kept, "watcher", "watchers")} kept as they are in Cuebot.");
                if (lines.Count == 0) lines.Add("Watchers: Cuebot has the same ones already.");
                return Task.FromResult(new StreamerBotPartDone(lines, undo, taken.Count == 0 ? null : ["Switch on the watchers you need in \"Watchers\"."]));
            },
        };
    }

    private sealed record Want(string Name, Guid Id, Func<WatcherSettings, StreamerBotSetting> Compare);

    private static List<Want> Wanted(StreamerBotSource source, IReadOnlyList<JsonObject> folders, IReadOnlyList<JsonObject> tails, IReadOnlyList<string> programs)
    {
        List<Want> all = [];
        foreach (var from in folders)
        {
            if (PathOf(source, from, "folderPath", "path", "folder") is not { } folder) continue;
            Add<FileWatcherDefinition>(from, "File watcher", s => s.FileWatchers, w =>
            {
                w.Folder = folder;
                if (SbJson.Str(from, "filter", "filters") is { } filter) w.Filter = filter is "*" or "*.*" ? "" : filter;
                w.IncludeSubfolders = SbJson.Bool(from, "includeSubdirectories") ?? w.IncludeSubfolders;
            });
        }
        foreach (var from in tails)
            if (PathOf(source, from, "filePath", "path", "file") is { } file)
                Add<FileTailDefinition>(from, "File tail", s => s.FileTails, w => w.FilePath = file);
        foreach (var program in programs)
            Add<ProcessWatcherDefinition>(new JsonObject { ["name"] = program }, program, s => s.ProcessWatchers, w => w.ProcessName = program);
        return all;

        void Add<T>(JsonObject from, string what, Func<WatcherSettings, List<T>> list, Action<T> take) where T : WatcherDefinition, new()
        {
            var name = StreamerBotNames.NameOf(from) is { Length: > 0 } given ? given : $"{what} {all.Count + 1}";
            var id = Guid.TryParse(SbJson.Str(from, "id"), out var known) && known != Guid.Empty ? known : Guid.NewGuid();
            // Triggers find a watcher by its name.
            if (all.Any(w => w.Id == id || w.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
            all.Add(new Want(name, id, settings =>
            {
                void Take(T w)
                {
                    w.Name = name;
                    take(w);
                }
                var now = list(settings);
                if ((now.FirstOrDefault(w => w.Id == id) ?? now.FirstOrDefault(w => w.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) is { } same)
                    return StreamerBotSetting.Of(name, same, Take, w => w.Enabled = false);
                return StreamerBotSetting.Change(name, clash: false, () =>
                {
                    var watcher = new T { Id = id, Enabled = false };
                    Take(watcher);
                    now.Add(watcher);
                });
            }));
        }
    }

    private static string? PathOf(StreamerBotSource source, JsonObject from, params string[] names)
    {
        if (SbJson.Str(from, names)?.Trim() is not { Length: > 0 } text) return null;
        // A path of another computer still tells the user what to watch.
        return StreamerBotFiles.Resolve(source.IsZip ? null : source.Root, text) ?? (text.Contains(':') || text.StartsWith(@"\\", StringComparison.Ordinal) ? text : null);
    }

    private List<StreamerBotSetting> Compare(List<Want> wanted) =>
        Compare(wanted, new WatcherSettings { FileWatchers = [.. watchers.FileWatchers], FileTails = [.. watchers.FileTails], ProcessWatchers = [.. watchers.ProcessWatchers] });

    private static List<StreamerBotSetting> Compare(List<Want> wanted, WatcherSettings settings) => [.. wanted.Select(w => w.Compare(settings))];
}
