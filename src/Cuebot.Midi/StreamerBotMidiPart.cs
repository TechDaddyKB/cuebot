using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Midi.Backends;
using static Cuebot.Core.Transfer.StreamerBot.Folder.StreamerBotSettingsImport;

namespace Cuebot.Midi;

/// <summary>MIDI devices of a Streamer.bot folder. They come over closed; steps and triggers find them by name.</summary>
public sealed class StreamerBotMidiPart(MidiService midi, JsonFile<MidiSettings> file) : IStreamerBotPart
{
    public string Id => "midi";
    public int Order => 75;

    private sealed record Found(MidiDirection Direction, string Name, JsonObject From, MidiConnection? Into, StreamerBotSetting? Setting);

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var (inputs, outputs) = (StreamerBotNames.MidiInputs(source), StreamerBotNames.MidiOutputs(source));
        if (inputs.Count + outputs.Count == 0) return null;
        var found = Read(inputs, outputs);
        List<string> notes = [];
        if (inputs.Count + outputs.Count - found.Count is > 0 and var left) notes.Add($"{Count(left, "MIDI device has", "MIDI devices have")} no name, or the same name as another one, and stay out.");
        if (inputs.Any(i => i.Any(f => f.Value is JsonArray { Count: > 0 }))) notes.Add("What a MIDI device listens for (notes and controls) is not brought over, because Streamer.bot does not document how it is saved. Learn it again in \"MIDI & Controllers\".");
        return new StreamerBotPartPlan
        {
            Title = "MIDI devices", Text = $"{Count(found.Count, "MIDI device", "MIDI devices")} with name and port.",
            Clashes = found.Count(f => f.Setting?.Clash == true), Notes = notes, Write = write => Task.FromResult(Write(Read(inputs, outputs), write)),
        };
    }

    private List<Found> Read(IReadOnlyList<JsonObject> inputs, IReadOnlyList<JsonObject> outputs)
    {
        List<Found> found = [];
        foreach (var (direction, list, now) in new[] { (MidiDirection.Input, inputs, midi.Inputs), (MidiDirection.Output, outputs, midi.Outputs) })
            foreach (var from in list)
            {
                var name = StreamerBotNames.NameOf(from) is { Length: > 0 } given ? given : Device(from);
                if (name.Length == 0 || found.Any(f => f.Direction == direction && f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                var into = now.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                found.Add(new Found(direction, name, from, into, into is null ? null : StreamerBotSetting.Of(name, into.Config, c => Take(from, c), c => c.AutoOpen = false)));
            }
        return found;
    }

    private static string Device(JsonObject from) => SbJson.Str(from, "device", "deviceName", "productName", "port")?.Trim() ?? "";

    private static void Take(JsonObject from, MidiDeviceConfig to)
    {
        if (Device(from) is { Length: > 0 } device) to.Device = device;
        if (SbJson.Bool(from, "reopenOnClose", "reopen", "autoReopen") is { } again) to.ReopenOnClose = again;
        if (SbJson.Int(from, "retryInterval") is > 0 and var seconds) to.RetryIntervalSeconds = Math.Min(seconds, 3600);
    }

    private StreamerBotPartDone Write(List<Found> found, StreamerBotWrite write)
    {
        var added = found.Where(f => f.Into is null).ToList();
        var changed = found.Where(f => f.Setting is { Differs: true } s && (write.Replace || !s.Clash)).ToList();
        var kept = found.Count(f => f.Setting is { Differs: true }) - changed.Count;
        List<MidiConnection> made = [];
        Func<Task> undo;
        try
        {
            undo = Save(file, () =>
            {
                changed.ForEach(f => f.Setting!.Write());
                foreach (var f in added)
                {
                    var config = new MidiDeviceConfig { Name = f.Name, AutoOpen = false };
                    Take(f.From, config);
                    made.Add(midi.AddDevice(f.Direction, config));
                }
            });
        }
        catch
        {
            made.ForEach(midi.RemoveDevice);
            throw;
        }
        List<string> lines = [];
        var written = added.Count + changed.Count;
        if (written > 0) lines.Add($"{Count(written, "MIDI device", "MIDI devices")} brought over, closed.");
        if (kept > 0) lines.Add($"{Count(kept, "MIDI device", "MIDI devices")} kept as they are in Cuebot.");
        if (lines.Count == 0) lines.Add("MIDI devices: Cuebot has the same ones already.");
        return new StreamerBotPartDone(lines, () =>
        {
            made.ForEach(midi.RemoveDevice);
            return undo();
        }, written == 0 ? null : ["Open your MIDI devices in \"MIDI & Controllers\". Close Streamer.bot first: many devices work with one program at a time."]);
    }
}
