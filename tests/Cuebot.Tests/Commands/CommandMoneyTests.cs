using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Tests.Commands;

/// <summary>Whatever viewers do at the same time, points are only ever moved: none appear and none get lost.</summary>
public sealed class CommandMoneyTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
    private readonly UserVariables _vars;
    private readonly PointsService _points;
    private readonly AccountLinks _links;
    private readonly CommandRequirements _service;

    private static readonly (string Platform, string Id)[] Accounts =
        [("Twitch", "1"), ("Twitch", "2"), ("Twitch", "3"), ("Kick", "8"), ("Kick", "9"), ("YouTube", "7")];

    public CommandMoneyTests()
    {
        _vars = new(null, _log, _clock);
        _links = new(null, _log, _clock);
        _points = new(_vars, null, new EventBus(_log), _log, time: _clock, links: _links);
        _points.AddCurrency("stars");
        _service = new(_points, _clock, links: _links);
        _links.Link(new("Twitch", "1", "alice"), new("Kick", "9", "fox"));
        _links.Link(new("Kick", "9", "fox"), new("YouTube", "7", "al"));
    }

    private CommandAdmission Admit(CommandDefinition command, (string Platform, string Id) who, string words = "") =>
        _service.CheckAndCharge(command, Chat.Message("!play", userId: who.Id, platform: who.Platform).Args,
            new("!play", words, words == "" ? [] : words.Split(' ')));

    private static CommandDefinition Command(params List<CommandRequirement> rules) => new() { ExtraRules = new() { Requirements = rules } };
    private static CommandRequirement Cost(long amount, string? currency = null) => new() { Kind = RequirementKind.Cost, Amount = amount, Currency = currency };

    private decimal Total()
    {
        var all = _vars.Snapshot();
        Assert.DoesNotContain(all, v => PointsService.ToLong(v.Value) < 0);
        return all.Sum(v => (decimal)PointsService.ToLong(v.Value));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Any_mix_of_payments_and_refunds_keeps_the_sum_equal(int seed)
    {
        var random = new Random(seed);
        foreach (var (platform, id) in Accounts)
        {
            _points.Set(platform, id, "v" + id, random.Next(60));
            _points.Set(platform, id, "v" + id, random.Next(60), "stars");
        }
        CommandDefinition[] commands =
        [
            Command(Cost(7), Cost(5, "stars"), Cost(4)),
            Command(new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 3, RunForEachViewer = true }, Cost(6), Cost(3, "stars")),
            Command(Cost(2), new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 2 }),
            Command(new CommandRequirement { Kind = RequirementKind.Cost, Cost = CommandCost.Minimum, Amount = 1 }, Cost(9, "stars")),
        ];
        var expected = Total();
        var paid = new List<(CommandAdmission Admission, decimal Taken)>();
        for (var i = 0; i < 600; i++)
        {
            var before = Total();
            if (paid.Count > 0 && random.Next(3) == 0)
            {
                var (admission, taken) = paid[random.Next(paid.Count)];
                paid.Remove((admission, taken));
                if (random.Next(2) == 0) admission.Refund();
                else foreach (var run in admission.Runs) admission.Refund(run);
                Assert.Equal(before + taken, Total());
                admission.Refund();
                foreach (var run in admission.Runs) admission.Refund(run);
                Assert.Equal(before + taken, Total());
            }
            else
            {
                string[] words = ["", "8", "-3", "0", "9223372036854775807", "99999999999999999999", "all", "50%", "1k"];
                var result = Admit(commands[random.Next(commands.Length)], Accounts[random.Next(Accounts.Length)], words[random.Next(words.Length)]);
                if (result.Allowed) paid.Add((result, before - Total()));
                else Assert.Equal(before, Total());
            }
            Assert.Equal(expected, Total() + paid.Sum(p => p.Taken));
        }
        Assert.NotEmpty(paid);
        foreach (var (admission, _) in paid) admission.Refund();
        Assert.Equal(expected, Total());
    }

    [Fact]
    public async Task Parallel_commands_refunds_and_gifts_keep_the_sum_equal()
    {
        foreach (var (platform, id) in Accounts) _points.Set(platform, id, "v" + id, 500);
        var expected = Total();
        var single = Command(Cost(7), Cost(4));
        var group = Command(new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 2, RunForEachViewer = true }, Cost(5));
        var open = 0L;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            var random = new Random(worker);
            for (var i = 0; i < 150; i++)
            {
                var who = Accounts[random.Next(Accounts.Length)];
                if (random.Next(5) == 0)
                {
                    if (_points.TrySpend(who.Platform, who.Id, null, 3, out _)) _points.Add(who.Platform, who.Id, null, 3);
                    continue;
                }
                var grouped = random.Next(2) == 0;
                var result = Admit(grouped ? group : single, who);
                if (!result.Allowed) continue;
                if (random.Next(3) > 0) Parallel.Invoke(result.Refund, result.Refund, () => result.Refund(result.Runs[0]));
                else Interlocked.Add(ref open, grouped ? 10 : 11);
            }
        })));
        Assert.True(open > 0);
        Assert.Equal(expected, Total() + open);
    }

    [Fact]
    public void Refunding_one_viewer_of_a_group_leaves_the_others_and_the_shared_wait()
    {
        _points.Set("Twitch", "2", "bob", 10);
        _points.Set("Twitch", "3", "cat", 10);
        var command = Command(new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 2, RunForEachViewer = true }, Cost(4),
            new CommandRequirement { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.PersonInGroup, Name = "games", Seconds = 60 },
            new CommandRequirement { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Command, Seconds = 20 });
        Admit(command, ("Twitch", "2"));
        var admission = Admit(command, ("Twitch", "3"));
        admission.Refund(admission.Runs[0]);
        Assert.Equal((10L, 6L), (_points.Get("Twitch", "2"), _points.Get("Twitch", "3")));
        var other = Command(new CommandRequirement { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.PersonInGroup, Name = "GAMES", Seconds = 1 });
        Assert.True(Admit(other, ("Twitch", "2")).Allowed);
        Assert.False(Admit(other, ("Twitch", "3")).Allowed);
        _clock.Advance(1);
        Assert.Equal(3, Admit(command, ("Twitch", "2")).Failure!.Index);
        admission.Refund(admission.Runs[1]);
        Assert.Equal(10, _points.Get("Twitch", "3"));
        Assert.True(Admit(command, ("Twitch", "3")).Waiting);
    }

    [Fact]
    public void An_earlier_viewer_who_can_no_longer_pay_only_loses_their_place()
    {
        foreach (var id in new[] { "1", "2", "3" }) _points.Set("Twitch", id, "v" + id, 10);
        var command = Command(new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 3 },
            new CommandRequirement { Kind = RequirementKind.Cost, Amount = 8, FailureReply = "You are too poor." });
        Admit(command, ("Twitch", "1"));
        Admit(command, ("Twitch", "2"));
        _points.Remove("Twitch", "1", null, 5);
        _points.Remove("Twitch", "2", null, 5);
        var third = Admit(command, ("Twitch", "3"));
        Assert.True(third.Waiting);
        Assert.Equal(2, third.Needed);
        Assert.Equal(20, Total());
        _points.Add("Twitch", "1", null, 5);
        _points.Add("Twitch", "2", null, 5);
        Assert.True(Admit(command, ("Twitch", "1")).Waiting);
        Assert.True(Admit(command, ("Twitch", "2")).Allowed);
        Assert.Equal(6, Total());
    }

    [Fact]
    public void A_refund_never_brings_back_an_erased_viewer_or_a_reset_balance()
    {
        _points.Set("Twitch", "2", "bob", 10);
        _points.Set("Twitch", "3", "cat", 10);
        var bob = Admit(Command(Cost(4)), ("Twitch", "2"));
        var cat = Admit(Command(Cost(4)), ("Twitch", "3"));
        ((IViewerDataStore)_vars).Forget(v => v.UserId == "2");
        _points.Delete("Twitch", "3");
        bob.Refund();
        cat.Refund();
        Assert.Empty(_vars.Snapshot());
    }

    [Fact]
    public void Huge_and_negative_amounts_are_refused_and_a_full_wallet_never_overflows()
    {
        _points.Set("Twitch", "2", "bob", long.MaxValue);
        var twice = Admit(Command(Cost(long.MaxValue), Cost(1)), ("Twitch", "2"));
        Assert.Equal(1, twice.Failure!.Index);
        Assert.NotNull(Admit(Command(Cost(-5)), ("Twitch", "2")).Failure);
        var all = Admit(Command(Cost(long.MaxValue)), ("Twitch", "2"));
        _points.Add("Twitch", "2", "bob", 50);
        all.Refund();
        Assert.Equal(long.MaxValue, _points.Get("Twitch", "2"));
    }

    public void Dispose()
    {
        _points.Dispose();
        _vars.Dispose();
        _log.Dispose();
    }
}
