using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;
using Cuebot.Core.ViewerQueues;
using Cuebot.Tests.Variables;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>An engine with real stores and a platform the test scripts, at 2026-03-04 05:06:07 UTC.</summary>
internal sealed class SourceTextBench : IDisposable
{
    internal sealed class Site(string platform) : ISourceTextProvider
    {
        public string Platform => platform;
        public List<(SourceTextQuery Query, string User)> Calls { get; } = [];
        public Dictionary<SourceTextQuery, Dictionary<string, object?>> Data { get; } = [];
        public Func<SourceTextQuery, CancellationToken, Task>? Before { get; set; }

        public async Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct)
        {
            lock (Calls) Calls.Add((query, user));
            if (Before is not null) await Before(query, ct);
            return Data.GetValueOrDefault(query) ?? [];
        }
    }

    private sealed class Adapter : IChatEventAdapter
    {
        public string Platform => "";
        public ChatMessage? ToChatMessage(BotEvent e) => e.Type == "chat" ? e.Args.GetValueOrDefault("chat") as ChatMessage : null;
        public FeedItem? ToFeedItem(BotEvent e) => null;
    }

    private sealed class DoStep(SourceTextBench bench) : ISubActionHandler
    {
        public string TypeId => "test.do";
        public string Category => "Test";
        public string DisplayName => "Do";
        public IReadOnlyList<ParameterDescriptor> Parameters => [];
        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
        {
            bench.Do?.Invoke();
            return Task.FromResult(SubActionResult.Next);
        }
    }

    /// <summary>What the "test.do" step does.</summary>
    public Action? Do { get; set; }

    /// <summary>Only a test of a platform that never answers makes this short.</summary>
    public TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(30);

    public readonly AppLog Log = new();
    public readonly EventBus Bus;
    public readonly ProfileService Profile;
    public readonly GlobalVariables Globals;
    public readonly UserRegistry Users;
    public readonly UserVariables Variables;
    public readonly QuoteStore Quotes;
    public readonly ViewerNotes Notes;
    public readonly ChatHub Chat;
    public readonly PointsService Points;
    public readonly AccountLinks Links;
    public readonly WatchTimeService Watch;
    public readonly ViewerQueue Queue;
    public readonly ActionEngine Engine;
    public readonly Site Twitch = new("Twitch");
    public readonly Site YouTube = new("YouTube");
    public readonly Dictionary<string, object?> Args = new(StringComparer.OrdinalIgnoreCase)
    {
        ["platform"] = "Twitch", ["user"] = "Ada", ["userName"] = "ada", ["userId"] = "11",
    };
    public IReadOnlyDictionary<string, object?> Final { get; private set; } = new Dictionary<string, object?>();

    public SourceTextBench(params ISubActionHandler[] more)
    {
        var env = TestEnv.Create(Log);
        Bus = new(Log);
        Profile = new(null, Log);
        Globals = new(null, Log, env);
        Chat = new(Bus, Log, [new Adapter()], []);
        Users = new(null, Bus, Log, env.Clock);
        Variables = new(null, Log, env.Clock);
        Points = new(Variables, null, Bus, Log);
        Points.AddCurrency("Coins");
        Links = new(null, Log, env.Clock);
        Watch = new(null, Bus, Log, Users, Links, time: env.Clock);
        Quotes = new(null, Log, time: env.Clock);
        Notes = new(null, Log, Links);
        Queue = new(null, Log, Bus, links: Links, time: env.Clock);
        var registry = new Registry([new SetArgumentSubAction(), new SetGlobalSubAction(), new RunActionSubAction(Profile), new WhileSubAction(),
            new SwitchSubAction(), new DoStep(this), .. more], []);
        Engine = new(Bus, Profile, registry, Globals, Log, textServices: () =>
            new(Users, Points, Quotes, Chat, Links, [Twitch, YouTube], Watch, Notes, Queue) { ReadLimit = Limit });
        Engine.RunCompleted += run => { if (run.ActionName == "Imported") Final = run.Arguments ?? Final; };
    }

    public void Saw(string platform, string name, string id, string text = "hi", ChatRoles roles = ChatRoles.None) =>
        Bus.Publish(new BotEvent("chat", new Dictionary<string, object?>
        {
            ["chat"] = new ChatMessage(platform, id, name, id, text, new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero)) { Roles = roles },
        }));

    /// <summary>What a marked action writes for this text, with everything it may have to look up first.</summary>
    public async Task<string> Text(string text, bool? marked = true)
    {
        Assert.True(await Engine.RunAsync(new ActionDefinition { Name = "Imported", SourceText = marked, SubActions = [Set("answer", text)] }, Args));
        return (string)Final["answer"]!;
    }

    public static SubActionDefinition Step(string type, params (string Key, string Value)[] values) =>
        new() { Type = type, Parameters = values.ToDictionary(v => v.Key, v => v.Value) };
    public static SubActionDefinition Set(string name, string value) => Step("core.setArgument", ("name", name), ("value", value));

    public void Dispose()
    {
        Engine.Dispose();
        Notes.Dispose();
        Queue.Dispose();
        Quotes.Dispose();
        Watch.Dispose();
        Points.Dispose();
        Variables.Dispose();
        Users.Dispose();
        Chat.Dispose();
        Globals.Dispose();
        Profile.Dispose();
    }
}
