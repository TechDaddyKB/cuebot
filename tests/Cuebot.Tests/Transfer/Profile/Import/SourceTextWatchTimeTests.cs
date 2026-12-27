using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the old codes printed about watch time.</summary>
public sealed class SourceTextWatchTimeTests : IDisposable
{
    private readonly SourceTextBench _bench = new();
    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Hours_minutes_and_regulars_as_before()
    {
        _bench.Watch.UpdateSettings(s => s.RegularHours = 12);
        _bench.Watch.SetMany([new("twitch", "11", "ada", 725)]);
        Assert.Equal("12 Hours & 5 Mins|12|5|True", await _bench.Text("$usertime|$userhours|$usermins|$userisregular"));
        _bench.Args["userId"] = "12";   // nothing yet, and Cuebot knows it
        Assert.Equal("0 Hours & 0 Mins|0|0|False", await _bench.Text("$usertime|$userhours|$usermins|$userisregular"));
    }

    [Fact]
    public async Task Linked_accounts_count_together()
    {
        _bench.Links.Link(new("twitch", "11", "ada"), new("kick", "9", "ada"));
        _bench.Watch.SetMany([new("twitch", "11", "ada", 50), new("kick", "9", "ada", 20)]);
        Assert.Equal("1 Hours & 10 Mins", await _bench.Text("$usertime"));
    }

    [Fact]
    public async Task Never_used_the_codes_stay_visible_instead_of_a_guess()
    {
        const string text = "$usertime $userhours $userisregular $top5time $toptimeusername $randomregularusername";
        Assert.Equal(text, await _bench.Text(text));
        _bench.Watch.UpdateSettings(s => s.Enabled = true);
        Assert.Equal("0 Hours & 0 Mins No users found", await _bench.Text("$usertime $top5time"));
    }

    [Fact]
    public async Task Leaders_and_the_first_of_them()
    {
        _bench.Watch.SetMany([new("twitch", "1", "bo", 61), new("youtube", "UCaB", "cy $username", 600), new("twitch", "2", "di", 1)]);
        Assert.Equal("#1) cy $username - 10 Hours & 0 Mins, #2) bo - 1 Hours & 1 Mins", await _bench.Text("$top2time"));
        Assert.Equal("cy $username UCaB 10", await _bench.Text("$toptimeusername $toptimeuseryoutubeid $toptimeuserhours"));
        Assert.Equal("$top0time $toptimeuserroles", await _bench.Text("$top0time $toptimeuserroles"));
    }

    [Fact]
    public async Task Random_regulars_are_here_or_any_on_the_platform()
    {
        _bench.Watch.UpdateSettings(s => (s.Enabled, s.RegularHours) = (true, 1));
        _bench.Watch.SetMany([new("twitch", "1", "bo", 61), new("kick", "2", "cy", 600), new("twitch", "3", "di", 1)]);
        Assert.Equal("bo $randomregularusername", await _bench.Text("$randomanyregularusername $randomregularusername"));
    }

    [Theory]
    [InlineData("usertime", TextCodeStatus.Answered)]
    [InlineData("userhours", TextCodeStatus.Answered)]
    [InlineData("usermins", TextCodeStatus.Answered)]
    [InlineData("userisregular", TextCodeStatus.Answered)]
    [InlineData("top10time", TextCodeStatus.Differs)]
    [InlineData("targetuserhours", TextCodeStatus.Answered)]
    [InlineData("toptimeusername", TextCodeStatus.Differs)]
    [InlineData("randomregularuserhours", TextCodeStatus.Answered)]
    [InlineData("usertitle", TextCodeStatus.Answered)]
    [InlineData("targetusernotes", TextCodeStatus.Answered)]
    [InlineData("userid", TextCodeStatus.Answered)]
    [InlineData("userisspecialtyexcluded", TextCodeStatus.NotYet)]
    [InlineData("top10subscribers", TextCodeStatus.NotYet)]
    public void The_report_says_which_ones_work(string code, TextCodeStatus status) =>
        Assert.Equal(new TextCode(code, status), TextCodes.Read(code, new TextCodeNames()));
}
