using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Credits;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>Which extra emotes are shown.</summary>
internal sealed class StreamerBotEmotesPart(JsonFile<EmoteSettings> file) : IStreamerBotPart
{
    public string Id => "emotes";
    public int Order => 77;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var (twitch, kick) = (StreamerBotNames.Settings(source, "twitch"), StreamerBotNames.Settings(source, "kick"));
        // Only what is on comes over: Cuebot shows all three from the start, and one that was off there may never have been chosen.
        return StreamerBotSettingsImport.Plan("Emotes", file, () =>
        [
            StreamerBotSetting.Of("7TV, BetterTTV and FrankerFaceZ", file.Value, s =>
            {
                s.SevenTv |= SbJson.Bool(twitch, "emoteHandlerSevenTv") == true || SbJson.Bool(kick, "emoteHandlerSevenTv") == true;
                s.Bttv |= SbJson.Bool(twitch, "emoteHandlerBetterTtv") == true;
                s.Ffz |= SbJson.Bool(twitch, "emoteHandlerFrankerFaceZ") == true;
            }),
        ]);
    }
}

/// <summary>When the credits start over.</summary>
internal sealed class StreamerBotCreditsPart(CreditsCollector credits) : IStreamerBotPart
{
    public string Id => "credits";
    public int Order => 78;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var from = StreamerBotNames.Settings(source, "credits");
        var hours = SbJson.Int(from, "autoReset") is >= 0 and <= 8760 and var h ? h : (int?)null;
        List<string> notes = [];
        if (new[] { "creditEvents", "rolesPresent", "groupPresent", "topEvents" }.Any(l => SbJson.Arr(from, l) is { Count: > 0 }))
            notes.Add("Which events, roles and groups are in the credits is not brought over: Cuebot sorts its credits in sections of its own. Choose them in \"Credits\".");
        var now = credits.Settings.AutoResetHours;
        var differs = hours is not null && hours != now;
        if (!differs && notes.Count == 0) return null;
        return new StreamerBotPartPlan
        {
            Title = "Credits",
            Text = differs ? $"Start over after {StreamerBotSettingsImport.Count(hours!.Value, "hour", "hours")} without anything new." : "Cuebot has the same settings already.",
            Clashes = differs && now != new CreditsSettings().AutoResetHours ? 1 : 0, Notes = notes,
            Write = write =>
            {
                var before = credits.Settings.AutoResetHours;
                if (hours is not { } value || value == before) return Done("Credits: Cuebot has the same settings already.", () => { });
                if (!write.Replace && before != new CreditsSettings().AutoResetHours) return Done("Credits: kept what you have in Cuebot.", () => { });
                credits.ImportSettings(s => s.AutoResetHours = value);
                return Done("Credits: brought over when they start over.", () => credits.ImportSettings(s => s.AutoResetHours = before));
            },
        };

        static Task<StreamerBotPartDone> Done(string line, Action undo) => Task.FromResult(new StreamerBotPartDone([line], () =>
        {
            undo();
            return Task.CompletedTask;
        }));
    }
}
