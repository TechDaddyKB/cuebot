namespace Cuebot.Speech.Tests;

public class EspeakEngineTests
{
    [Fact]
    public void Looks_in_the_installer_and_homebrew_folders_outside_path()
    {
        var paths = EspeakEngine.InstalledPaths();
        if (OperatingSystem.IsMacOS()) Assert.Equal(["/opt/homebrew/bin/espeak-ng", "/usr/local/bin/espeak-ng"], paths);
        else if (OperatingSystem.IsWindows()) Assert.All(paths, p => Assert.EndsWith(Path.Combine("eSpeak NG", "espeak-ng.exe"), p, StringComparison.Ordinal));
        else Assert.Empty(paths);
    }

    private const string VoicesOutput = """
        Pty Language       Age/Gender VoiceName          File                 Other Languages
         5  af              --/M      Afrikaans          gmw/af
         5  en-gb           --/M      English_(Great_Britain) gmw/en               (en 2)
         2  en-us           --/M      English_(America)  gmw/en-US            (en 3)
         5  en-us           --/F      Duplicate          gmw/en-US-f

        """;

    [Fact]
    public void Parses_voice_table_and_skips_header_and_duplicates()
    {
        var voices = EspeakVoiceParser.Parse(VoicesOutput.Replace("\n", "\r\n"));

        Assert.Equal(
        [
            new VoiceInfo("af", "Afrikaans", "af"),
            new VoiceInfo("en-gb", "English (Great Britain)", "en-gb"),
            new VoiceInfo("en-us", "English (America)", "en-us"),
        ], voices);
    }

    [Fact]
    public void Parses_empty_output() => Assert.Empty(EspeakVoiceParser.Parse(""));

    [Theory]
    [InlineData(0, 175)]
    [InlineData(-10, 80)]
    [InlineData(10, 450)]
    [InlineData(-5, 128)]
    [InlineData(4, 285)]
    [InlineData(99, 450)]
    public void Maps_rate_to_words_per_minute(int rate, int expected) =>
        Assert.Equal(expected, EspeakEngine.RateToWordsPerMinute(rate));

    [Fact]
    public async Task Is_unavailable_when_not_installed()
    {
        var engine = new EspeakEngine(() => null);

        Assert.False(engine.IsAvailable);
        Assert.NotNull(engine.UnavailableReason);
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.GetVoicesAsync(CancellationToken.None));
    }

    [Fact]
    public void Arguments_carry_voice_rate_and_pitch()
    {
        var arguments = EspeakEngine.BuildArguments(new SynthesisRequest("text", "en-gb") { Rate = 10, Pitch = -4 });

        Assert.Equal(["-v", "en-gb", "-b", "1", "-s", "450", "-p", "30", "--stdout", "--stdin"], arguments);
        Assert.Equal(99, EspeakEngine.PitchToEspeak(20));
    }

    [Fact]
    public async Task The_last_character_is_spoken()
    {
        var engine = new EspeakEngine();
        if (!engine.IsAvailable) return;   // espeak-ng is not installed here
        async Task<int> Length(string text) => (await engine.SynthesizeAsync(new SynthesisRequest(text, "en-us"), CancellationToken.None)).Data.Length;

        Assert.True(await Length("a") > 5000);   // was 6 ms of silence
        Assert.True(await Length("It costs 25") > await Length("It costs 2") * 1.2);
    }

    [Fact]
    public async Task The_text_ends_with_a_line_break()
    {
        if (OperatingSystem.IsWindows()) return;   // a shell script stands in for espeak-ng
        var folder = Directory.CreateTempSubdirectory("cuebot-espeak-").FullName;
        try
        {
            var script = Path.Combine(folder, "espeak-ng");
            await File.WriteAllTextAsync(script, $"#!/bin/sh\ncat > '{folder}/said'\nexit 1\n", CancellationToken.None);
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            await Assert.ThrowsAnyAsync<Exception>(() => new EspeakEngine(() => script).SynthesizeAsync(new SynthesisRequest("It costs 25", "en-us"), CancellationToken.None));
            Assert.Equal("It costs 25\n", await File.ReadAllTextAsync(Path.Combine(folder, "said"), CancellationToken.None));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Chat_context_reads_neutral_and_optional_twitch_args()
    {
        var chat = ChatContext.FromEvent(new Cuebot.Core.Events.BotEvent("chat.message", new Dictionary<string, object?>
        {
            ["platform"] = "Twitch",
            ["user"] = "Alice",
            ["userId"] = "1",
            ["userName"] = "alice",
            ["message"] = "hi",
            ["messageId"] = "m",
            ["isModerator"] = "true",
            ["isSubscriber"] = true,
            ["emotes"] = "25:0-1",
            ["emoteNames"] = "Kappa, PogChamp",
            ["msgType"] = "highlighted-message",
            ["isSharedChat"] = true,
        }))!;

        Assert.Equal(("Twitch", "Alice", "1", "alice", "hi", "m"), (chat.Platform, chat.User, chat.UserId, chat.UserName, chat.Message, chat.MessageId));
        Assert.True(chat.IsModerator && chat.IsSubscriber && chat.IsHighlighted && chat.IsSharedChat);
        Assert.False(chat.IsVip || chat.IsBroadcaster);
        Assert.Equal(["Kappa", "PogChamp"], chat.EmoteNames);
        Assert.Equal("25:0-1", chat.EmoteRanges);
        Assert.Null(ChatContext.FromEvent(new Cuebot.Core.Events.BotEvent("chat.message")));
        Assert.Equal("rumble", ChatContext.FromEvent(new Cuebot.Core.Events.BotEvent("rumble.chatMessage",
            new Dictionary<string, object?> { ["user"] = "x", ["message"] = "y" }))!.Platform);
    }
}
