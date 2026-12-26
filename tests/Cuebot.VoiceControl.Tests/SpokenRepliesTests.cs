using Cuebot.Speech;
using Cuebot.Speech.Tests.Fakes;
using Cuebot.VoiceControl.Wake;

namespace Cuebot.VoiceControl.Tests;

/// <summary>What the wake word knows about the real speech queue: everything that was read out, not only its own answers.</summary>
public sealed class SpokenRepliesTests
{
    [Fact]
    public async Task Remembers_when_something_was_read_out()
    {
        await using var speech = await SpeechHarness.StartAsync();
        using var replies = new SpokenReplies(speech.Service, speech.Time);
        var start = speech.Time.GetUtcNow();
        Assert.False(replies.SpokeSince(start));

        await replies.SpeakAsync("Yes?", "Main", default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(replies.SpokeSince(start));
        Assert.False(replies.SpokeSince(start, except: "Yes?"));

        // A viewer's message right after it does count.
        await speech.Service.SpeakAsync("yes", new SpeakOptions { Alias = "Main" }, wait: true).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(replies.SpokeSince(start, except: "Yes?"));

        speech.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(replies.SpokeSince(speech.Time.GetUtcNow()));
        Assert.True(replies.SpokeSince(start));
    }
}
