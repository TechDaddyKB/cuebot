using Cuebot.App.ViewModels;

namespace Cuebot.UiTests;

public class DebounceTests
{
    [Fact]
    public async Task Only_the_last_of_a_quick_row_rests_and_the_next_row_works_again()
    {
        var debounce = new Debounce(TimeSpan.FromMilliseconds(200));
        for (var round = 0; round < 2; round++)
        {
            var waits = Enumerable.Range(0, 5).Select(_ => debounce.RestsAsync()).ToArray();
            var rested = await Task.WhenAll(waits);
            Assert.Equal([false, false, false, false, true], rested);
        }
    }

    [Fact]
    public async Task Calls_from_many_threads_never_meet_a_disposed_source()
    {
        // Hardly any wait: ends and replacements meet as often as they can.
        var debounce = new Debounce(TimeSpan.FromMilliseconds(1));
        var rested = await Task.WhenAll(Enumerable.Range(0, 2000).Select(i => Task.Run(async () =>
        {
            if (i % 50 == 0) await Task.Delay(i / 50);
            return await debounce.RestsAsync();
        })));
        Assert.Contains(true, rested);
    }
}
