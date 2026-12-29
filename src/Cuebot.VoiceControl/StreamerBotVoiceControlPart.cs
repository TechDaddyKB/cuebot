using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.VoiceControl;

/// <summary>Voice commands and how sure the recognition has to be. Cuebot does not start listening because of the import.</summary>
public sealed class StreamerBotVoiceControlPart(VoiceControlService voice, JsonFile<VoiceControlSettings> file) : IStreamerBotPart
{
    private const string ToDo = "Start listening in \"Voice Control\" and check the microphone there. Cuebot uses its own speech recognition, so try your commands once.";

    public string Id => "voice-control";
    public int Order => 76;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var from = StreamerBotNames.Settings(source, "speechToText");
        var all = StreamerBotNames.VoiceCommands(source);
        var wasOn = SbJson.Bool(from, "autoStart") == true;
        // The block is always there; without commands and never started it is only what Streamer.bot starts with.
        if (from is null || all.Count == 0 && !wasOn) return null;
        var commands = Readable(all);
        List<string> notes = [];
        if (all.Count > commands.Count)
            notes.Add($"{StreamerBotSettingsImport.Count(all.Count - commands.Count, "voice command has", "voice commands have")} no phrase, or the same name as another one, and stay out.");
        if (StreamerBotSettingsImport.Plan("Voice control", file, () => Read(from, commands, wasOn), notes) is not { } plan) return null;
        return new StreamerBotPartPlan
        {
            Title = plan.Title, Text = plan.Text, Clashes = plan.Clashes, Notes = plan.Notes,
            Write = async write =>
            {
                var done = await plan.Write(write).ConfigureAwait(false);
                voice.CommandEdited();   // the page and a running recognition read the list again
                return done with
                {
                    Undo = async () =>
                    {
                        await done.Undo().ConfigureAwait(false);
                        voice.CommandEdited();
                    },
                };
            },
        };
    }

    private sealed record Item(Guid Id, string Name, string Phrase, JsonObject From);

    private static List<Item> Readable(IReadOnlyList<JsonObject> all)
    {
        List<Item> items = [];
        foreach (var from in all)
        {
            if (SbJson.Str(from, "command", "phrase", "text")?.Trim() is not { Length: > 0 } phrase) continue;
            var name = StreamerBotNames.NameOf(from) is { Length: > 0 } given ? given : phrase;
            var id = Guid.TryParse(SbJson.Str(from, "id"), out var known) && known != Guid.Empty ? known : Guid.NewGuid();
            if (!items.Any(i => i.Id == id || i.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) items.Add(new Item(id, name, phrase, from));
        }
        return items;
    }

    private List<StreamerBotSetting> Read(JsonObject from, List<Item> commands, bool wasOn)
    {
        var now = file.Value;
        List<StreamerBotSetting> all =
        [
            StreamerBotSetting.Of("language and confidence", now, s =>
            {
                if (SbJson.Str(from, "locale")?.Trim() is { Length: > 0 } locale) s.Locale = locale;
                if (Percent(from) is { } percent) s.ConfidenceThreshold = percent;
                if (SbJson.Bool(from, "logSpokenText") is { } log) s.LogDictation = log;
            }, s => s.AutoStart = false, ToDo, wasOn && !now.AutoStart),
        ];
        foreach (var item in commands)
        {
            void Take(VoiceCommand c)
            {
                (c.Name, c.Phrase) = (item.Name, item.Phrase);
                c.Enabled = SbJson.Bool(item.From, "enabled") ?? c.Enabled;
                c.Location = LocationOf(item.From) ?? c.Location;
                c.StopAfter = SbJson.Bool(item.From, "stopAfter") ?? c.StopAfter;
                c.OverrideGlobal = SbJson.Bool(item.From, "overrideGlobalConfidence") ?? c.OverrideGlobal;
                if (Percent(item.From) is { } percent) c.ConfidenceThreshold = percent;
            }
            if ((now.Commands.FirstOrDefault(c => c.Id == item.Id) ?? now.Commands.FirstOrDefault(c => c.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase))) is { } same)
                all.Add(StreamerBotSetting.Of("commands", same, Take));
            else
                all.Add(StreamerBotSetting.Change("commands", clash: false, () =>
                {
                    var command = new VoiceCommand { Id = item.Id };
                    Take(command);
                    file.Value.Commands.Add(command);
                }, ToDo));
        }
        return all;
    }

    /// <summary>Saved from 0 to 1. 0 is what Streamer.bot starts with, and would let Cuebot's recognition take every noise.</summary>
    private static int? Percent(JsonObject from) => SbJson.Num(from, "confidenceThreshold") is > 0 and <= 1 and var value ? (int)Math.Round(value * 100) : null;

    /// <summary>0 exact, 1 start, 2 anywhere, like Cuebot's.</summary>
    private static CommandLocation? LocationOf(JsonObject from) =>
        Enum.TryParse<CommandLocation>(SbJson.Str(from, "type"), ignoreCase: true, out var location) && Enum.IsDefined(location) ? location : null;
}
