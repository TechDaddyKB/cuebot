using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>One app or server whose settings come over together.</summary>
public sealed class StreamerBotSetting
{
    private Action _write = () => { };

    /// <summary>"VTube Studio".</summary>
    public required string Name { get; init; }

    /// <summary>What the user has to do once its values were written.</summary>
    public string? ToDo { get; init; }

    /// <summary>Streamer.bot started or connected it by itself, and Cuebot does not: worth saying even when nothing has to be written.</summary>
    public bool WasOn { get; init; }

    /// <summary>Streamer.bot has something else than Cuebot.</summary>
    public bool Differs { get; private init; }

    /// <summary>Writing it would take away something the user set in Cuebot.</summary>
    public bool Clash { get; private init; }

    /// <summary>Compares a settings object with what Streamer.bot has.</summary>
    /// <param name="take">Puts Streamer.bot's values into a settings object. It also runs on a copy, to compare.</param>
    /// <param name="stop">Switches off starting or connecting by itself; runs only when values are written.</param>
    public static StreamerBotSetting Of<T>(string name, T current, Action<T> take, Action<T>? stop = null, string? toDo = null, bool wasOn = false) where T : class, new()
    {
        var next = Json.Clone(current);
        take(next);
        var (now, then, fresh) = (Fields(current), Fields(next), Fields(new T()));
        var changed = now.Where(f => !JsonNode.DeepEquals(f.Value, then[f.Key])).Select(f => f.Key).ToList();
        return new StreamerBotSetting
        {
            Name = name, ToDo = toDo, WasOn = wasOn, Differs = changed.Count > 0,
            // A value that is still what Cuebot starts with was not chosen by anyone.
            Clash = changed.Any(f => !JsonNode.DeepEquals(now[f], fresh[f])),
            _write = () =>
            {
                take(current);
                stop?.Invoke(current);
            },
        };
    }

    /// <summary>Something new in a list, or a change that is worked out elsewhere.</summary>
    public static StreamerBotSetting Change(string name, bool clash, Action write, string? toDo = null) =>
        new() { Name = name, Differs = true, Clash = clash, _write = write, ToDo = toDo };

    public void Write() => _write();

    private static JsonObject Fields<T>(T value) => JsonSerializer.SerializeToNode(value, Json.Options)!.AsObject();
}

/// <summary>What the settings parts share: reading Streamer.bot's fields, and writing a settings file so that it can be put back.</summary>
public static class StreamerBotSettingsImport
{
    public static int? Port(JsonObject? settings, params string[] names) =>
        SbJson.Int(settings, names.Length > 0 ? names : ["port"]) is { } port and > 0 and <= 65535 ? port : null;

    /// <summary>An address, or null when there is none or it is the same computer as <paramref name="current"/> written another way.</summary>
    public static string? Address(JsonObject? settings, string current, params string[] names) =>
        SbJson.Str(settings, names.Length > 0 ? names : ["address", "host"])?.Trim() is { Length: > 0 } address && !(IsThisComputer(address) && IsThisComputer(current)) ? address : null;

    public static bool IsThisComputer(string address) => address.Trim().ToLowerInvariant() is "" or "localhost" or "127.0.0.1" or "::1" or "[::1]";

    /// <summary>"3 viewers", "1 viewer".</summary>
    public static string Count(int count, string one, string many) => $"{count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";

    /// <summary>A part whose settings all live in one settings file. Null when there is nothing to bring over or to say.</summary>
    /// <param name="read">Compares with the settings as they are now; it runs again right before writing.</param>
    public static StreamerBotPartPlan? Plan<T>(string title, JsonFile<T> file, Func<IReadOnlyList<StreamerBotSetting>> read, IReadOnlyList<string>? notes = null,
        IReadOnlyList<string>? toDo = null) where T : class, new()
    {
        var settings = read();
        if (!settings.Any(s => s.Differs || s.WasOn) && notes is null or [] && toDo is null or []) return null;
        var differ = settings.Where(s => s.Differs).ToList();
        return new StreamerBotPartPlan
        {
            Title = title,
            Text = differ.Count > 0 ? $"Settings of {Names(differ)}." : "Cuebot has the same settings already.",
            Clashes = differ.Count(s => s.Clash),
            Notes = notes ?? [],
            Write = write =>
            {
                var now = read();
                var taken = now.Where(s => s.Differs && (write.Replace || !s.Clash)).ToList();
                var kept = now.Where(s => s.Differs && !taken.Contains(s)).ToList();
                var undo = taken.Count == 0 ? () => Task.CompletedTask : Save(file, () => taken.ForEach(s => s.Write()));
                List<string> lines = [];
                if (taken.Count > 0) lines.Add($"{title}: brought over {Names(taken)}.");
                if (kept.Count > 0) lines.Add($"{title}: kept what you have in Cuebot for {Names(kept)}.");
                if (lines.Count == 0) lines.Add($"{title}: Cuebot has the same settings already.");
                return Task.FromResult(new StreamerBotPartDone(lines, undo,
                    [.. now.Where(s => s.ToDo is not null && (taken.Contains(s) || s.WasOn)).Select(s => s.ToDo!).Distinct(), .. toDo ?? []]));
            },
        };
    }

    private static string Names(IReadOnlyList<StreamerBotSetting> settings)
    {
        var names = settings.Select(s => s.Name).Distinct().ToList();
        return names.Count == 1 ? names[0] : string.Join(", ", names.SkipLast(1)) + " and " + names[^1];
    }

    /// <summary>
    /// Changes a settings file and saves it to disk. When that fails everything is put back and it throws; otherwise it returns how to
    /// put it back. The objects in the file stay the same ones, because the services hold on to them.
    /// </summary>
    public static Func<Task> Save<T>(JsonFile<T> file, Action change) where T : class, new()
    {
        var restore = Remember(file.Value);
        try
        {
            change();
            Write();
        }
        catch
        {
            restore();
            file.SaveNow();
            throw;
        }
        return () =>
        {
            restore();
            Write();
            return Task.CompletedTask;
        };

        void Write()
        {
            file.ScheduleSave();
            if (file.TrySave() is { } error) throw new IOException($"{Path.GetFileName(file.FilePath)} could not be saved: {error.Message}", error);
        }
    }

    private static Action Remember(object settings)
    {
        var steps = new List<Action>();
        foreach (var property in settings.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p is { CanRead: true, SetMethod.IsPublic: true } && p.GetIndexParameters().Length == 0))
        {
            var value = property.GetValue(settings);
            steps.Add(() => property.SetValue(settings, value));
            if (value is IList { IsFixedSize: false } list)
            {
                var items = list.Cast<object?>().ToArray();
                steps.Add(() =>
                {
                    list.Clear();
                    foreach (var item in items) list.Add(item);
                });
                steps.AddRange(items.Where(IsSettings).Select(i => Remember(i!)));
            }
            else if (IsSettings(value)) steps.Add(Remember(value!));
        }
        return () => steps.ForEach(s => s());
    }

    private static bool IsSettings(object? value) => value?.GetType() is { IsClass: true } type && type.Namespace?.StartsWith("Cuebot", StringComparison.Ordinal) == true;
}
