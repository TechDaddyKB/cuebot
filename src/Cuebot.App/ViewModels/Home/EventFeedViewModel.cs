using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.App.ViewModels.History;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.App.ViewModels.Home;

/// <summary>What a row is about, for the filters.</summary>
public enum FeedCategory { Chat, Follows, Subs, Tips, Raids, Other }

/// <summary>A filter of the feed.</summary>
public sealed record FeedFilter(string Label, string Tip, FeedCategory? Category, bool OnlyProblems = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// One thing that happened, with every event Cuebot made of it: a chat message is also "chat message on any platform",
/// maybe first words and a command. The Trigger viewer lists each of those; the Dashboard shows one readable row.
/// </summary>
public sealed partial class FeedRowViewModel : ObservableObject
{
    private readonly EventFeedViewModel _feed;
    private readonly List<BotEvent> _events = [];
    private TriggerEventRow? _main;

    internal FeedRowViewModel(EventFeedViewModel feed, BotEvent root)
    {
        _feed = feed;
        Root = root;
        Time = root.Time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>The event that came from outside.</summary>
    public BotEvent Root { get; }

    public string Time { get; }

    internal IReadOnlyList<BotEvent> Events => _events;

    internal HashSet<Guid> RunIds { get; } = [];

    /// <summary>The platform and message the row is about ("" when it is not a chat message).</summary>
    internal string MessageKey { get; private set; } = "";

    [ObservableProperty] private string _source = "";
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _user = "";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private string _outcome = "";
    [ObservableProperty] private bool _isProblem;
    [ObservableProperty] private FeedCategory _category = FeedCategory.Other;

    public ObservableCollection<string> Tags { get; } = [];

    public bool HasUser => User.Length > 0;
    public bool HasDetail => Detail.Length > 0;
    public bool HasSource => Source.Length > 0;

    /// <summary>What a screen reader says for the row.</summary>
    public string AccessibleName => string.Join(", ", new[] { Time, Source, Title, User, Detail, string.Join(", ", Tags), Outcome }.Where(t => t.Length > 0));

    public string WhyName => $"Why: {Title}{(HasUser ? " by " + User : "")} at {Time}";

    internal void Add(TriggerEventRow row)
    {
        if (_events.Contains(row.Event)) return;
        _events.Add(row.Event);
        if (ReferenceEquals(row.Event, Root)) _main = row;
        Describe();
        Refresh();
    }

    [RelayCommand]
    private void Why() => _feed.AskWhy(this);

    /// <summary>The event that explains the row best: one that started an action, else one some trigger listens for.</summary>
    internal BotEvent Explains(DispatchLog? decisions)
    {
        BotEvent? listened = null;
        foreach (var e in _events)
        {
            if (decisions?.Find(e) is not { } record) continue;
            if (record.Decisions.Any(d => d.Outcome == DispatchOutcome.Ran)) return e;
            listened ??= e;
        }
        return _events.FirstOrDefault(e => e.Type is CommandService.CooldownEvent or CommandService.DeniedEvent) ?? listened ?? Root;
    }

    private void Describe()
    {
        var args = Root.Args;
        var activity = _events.FirstOrDefault(e => e.Type == ChatHub.ActivityEvent);
        var chat = _events.FirstOrDefault(e => e.Type == ChatHub.MessageEvent);
        var main = _main;
        var type = main?.TriggerTypes.FirstOrDefault();

        Title = activity is null && chat is not null ? "Chat message" : type?.DisplayName ?? Words(Root.Type[(Root.Type.LastIndexOf('.') + 1)..]);
        Source = First(Arg(chat, "platform"), Arg(activity, "platform"), Arg(Root, "platform"), type?.Category ?? "");
        User = First(Arg(chat, "user"), Arg(activity, "user"), Arg(Root, "user"), Arg(Root, "userName"));
        Detail = OneLine(chat is not null && activity is null ? Arg(chat, "message")
            : activity is not null ? Join(Arg(activity, "title"), Arg(activity, "detail"))
            : Readable(args));
        Category = activity is not null
            ? Arg(activity, "kind") switch
            {
                nameof(FeedKind.Follow) => FeedCategory.Follows,
                nameof(FeedKind.Subscription) or nameof(FeedKind.GiftSubscription) => FeedCategory.Subs,
                nameof(FeedKind.Tip) => FeedCategory.Tips,
                nameof(FeedKind.Raid) => FeedCategory.Raids,
                _ => FeedCategory.Other,
            }
            : chat is not null || Root.Type.EndsWith(".chatMessage", StringComparison.OrdinalIgnoreCase) ? FeedCategory.Chat : FeedCategory.Other;
        MessageKey = chat is not null && Arg(chat, "messageId") is { Length: > 0 } id ? KeyOf(Arg(chat, "platform"), id) : "";

        var tags = new List<string>();
        if (_events.Any(e => e.Type == UserEvents.FirstWords)) tags.Add("first words");
        if (chat is not null && Flag(chat, "isModerator")) tags.Add("mod");
        foreach (var command in _events.Where(e => e.Type == CommandService.TriggeredEvent)) tags.Add(Arg(command, "command"));
        if (_events.Any(e => e.Type == CommandService.CooldownEvent)) tags.Add("on cooldown");
        if (_events.Any(e => e.Type == CommandService.DeniedEvent)) tags.Add("not allowed");
        if (chat is not null && Arg(chat, "amount") is { Length: > 0 } amount) tags.Add(amount);
        if (_events.Any(e => Flag(e, "isTest"))) tags.Add("test");
        var wanted = tags.Where(t => t.Length > 0).Distinct().ToList();
        if (!wanted.SequenceEqual(Tags))
        {
            Tags.Clear();
            foreach (var tag in wanted) Tags.Add(tag);
        }
        OnPropertyChanged(nameof(HasUser));
        OnPropertyChanged(nameof(HasDetail));
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(WhyName));
    }

    /// <summary>What the events started, as far as it is known now.</summary>
    internal void Refresh()
    {
        RunIds.Clear();
        int started = 0, failed = 0;
        var troubled = false;
        if (_feed.Engine is { } engine)
        {
            foreach (var e in _events)
            {
                if (engine.Decisions.Find(e) is not { } record) continue;
                foreach (var d in record.Decisions)
                {
                    if (d.Outcome == DispatchOutcome.Failed) troubled = true;
                    if (d.Outcome != DispatchOutcome.Ran) continue;
                    started++;
                    if (d.RunId is not { } id) continue;
                    RunIds.Add(id);
                    if (engine.History.Find(id)?.State == ActionRunState.Failed) failed++;
                }
            }
        }
        Outcome = failed > 0 ? started == 1 ? "1 action, it failed" : $"{started} actions, {failed} failed"
            : troubled ? "A trigger could not be checked"
            : started == 0 ? "No action ran" : started == 1 ? "1 action" : $"{started} actions";
        IsProblem = failed > 0 || troubled;
        OnPropertyChanged(nameof(AccessibleName));
    }

    internal static string KeyOf(string platform, string messageId) => platform.ToLowerInvariant() + "|" + messageId;

    internal static string Arg(BotEvent? e, string name) =>
        e is not null && e.Args.TryGetValue(name, out var value) ? VariableResolver.Format(value) : "";

    private static bool Flag(BotEvent e, string name) => e.Args.GetValueOrDefault(name) is true or "true" or "True";

    private static string First(params string[] texts) => texts.FirstOrDefault(t => t.Length > 0) ?? "";

    private static string Join(string a, string b) => b.Length == 0 ? a : a.Length == 0 ? b : $"{a}: {b}";

    private static string OneLine(string text)
    {
        text = text.ReplaceLineEndings(" ").Trim();
        return text.Length > 160 ? text[..157] + "..." : text;
    }

    /// <summary>The values worth reading of an event nobody wrote words for: "Scene name: BRB · Previous scene: Live".</summary>
    private static string Readable(IReadOnlyDictionary<string, object?> args)
    {
        if (args.TryGetValue("message", out var message) && message is string { Length: > 0 } text) return text;
        var parts = new List<string>();
        foreach (var (name, value) in args)
        {
            if (parts.Count == 3) break;
            if (value is null or bool or not (string or IFormattable) || value is Guid or DateTime or DateTimeOffset) continue;
            if (name is "user" or "userName" or "platform" or "__source" || name.EndsWith("Id", StringComparison.Ordinal) || name.StartsWith('_')) continue;
            var shown = VariableResolver.Format(value).Trim();
            if (shown.Length is 0 or > 80 || Guid.TryParse(shown, out _) || shown[0] is '{' or '[') continue;
            parts.Add($"{Words(name)}: {shown}");
        }
        return string.Join(" · ", parts);
    }

    /// <summary>"sceneName" and "scene_name" as "Scene name".</summary>
    internal static string Words(string name)
    {
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c is '_' or '.' or '-') text.Append(' ');
            else if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1])) text.Append(' ').Append(char.ToLowerInvariant(c));
            else text.Append(i == 0 ? char.ToUpperInvariant(c) : c);
        }
        return text.ToString();
    }
}

/// <summary>The Dashboard's list of what just happened: one row for each real event, newest first.</summary>
public sealed partial class EventFeedViewModel : ObservableObject
{
    public const int MaxRows = 200;

    /// <summary>Events Cuebot makes about another event, which belong in that event's row.</summary>
    private static readonly HashSet<string> Details = new(StringComparer.OrdinalIgnoreCase)
    {
        ChatHub.MessageEvent, ChatHub.ActivityEvent, CommandService.TriggeredEvent, CommandService.CooldownEvent, CommandService.DeniedEvent,
        UserEvents.FirstWords,
    };

    /// <summary>What Cuebot counts up because of an event (money spent, points).</summary>
    private static readonly string[] DetailPrefixes = ["spending.", "points."];

    private static bool IsDetail(string type) => Details.Contains(type) || DetailPrefixes.Any(p => type.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>Cuebot's own bookkeeping, and "any OBS event" beside the event itself: only worth a row when an action ran.</summary>
    private static readonly HashSet<string> Quiet = new(StringComparer.OrdinalIgnoreCase)
    {
        "obs.event", "users.presentViewers", "speech.stateChanged", VariableEvents.GlobalCreated, VariableEvents.GlobalUpdated,
        VariableEvents.GlobalDeleted, VariableEvents.UserUpdated,
    };

    public static IReadOnlyList<FeedFilter> Filters { get; } =
    [
        new("All", "Everything that happened", null),
        new("Chat", "Chat messages", FeedCategory.Chat),
        new("Follows", "New followers", FeedCategory.Follows),
        new("Subs", "Subscriptions, gifts and memberships", FeedCategory.Subs),
        new("Tips", "Tips, bits, Super Chats, Kicks and rants", FeedCategory.Tips),
        new("Raids", "Raids and hosts", FeedCategory.Raids),
        new("Other", "Everything else, like OBS and hotkeys", FeedCategory.Other),
        new("Problems", "Events where an action failed", null, OnlyProblems: true),
    ];

    private readonly LinkedList<FeedRowViewModel> _all = new();

    public EventFeedViewModel(ActionEngine? engine) => Engine = engine;

    internal ActionEngine? Engine { get; }

    public ObservableCollection<FeedRowViewModel> Rows { get; } = [];

    [ObservableProperty] private FeedFilter _filter = Filters[0];

    public bool HasRows => Rows.Count > 0;

    public string EmptyText => _all.Count == 0
        ? "Events show up here as they happen: chat, follows, scenes, hotkeys…"
        : $"Nothing under {Filter.Label} yet.";

    /// <summary>Raised to show why an event did (not) start an action, in the Trigger viewer.</summary>
    public event Action<BotEvent>? WhyRequested;

    /// <summary>Raised once for each real event.</summary>
    public event Action<BotEvent>? EventCounted;

    partial void OnFilterChanged(FeedFilter value) => Apply();

    /// <summary>An event from the bus (UI thread).</summary>
    public void Add(TriggerEventRow e)
    {
        if (RowOf(e.Event) is { } known)
        {
            known.Add(e);
            Place(known);
            RefreshSoon(known);
            return;
        }
        if (Quiet.Contains(e.Type))
        {
            // Its decisions are made by now or in a moment.
            Dispatcher.UIThread.Post(() =>
            {
                if (Engine?.Decisions.Find(e.Event)?.Decisions.Any(d => d.Outcome == DispatchOutcome.Ran) == true) AddRow(e);
            }, DispatcherPriority.Background);
            return;
        }
        AddRow(e);
    }

    private void AddRow(TriggerEventRow e)
    {
        // A detail can arrive before its own event; the row stands for that event from the start.
        var root = IsDetail(e.Type) && e.Event.Origin is { } origin ? origin : e.Event;
        var row = new FeedRowViewModel(this, root);
        row.Add(e);
        _all.AddFirst(row);
        while (_all.Count > MaxRows)
        {
            var oldest = _all.Last!.Value;
            _all.RemoveLast();
            Rows.Remove(oldest);
        }
        Place(row);
        RefreshSoon(row);
        OnPropertyChanged(nameof(EmptyText));
        EventCounted?.Invoke(root);
    }

    /// <summary>The row an event belongs to: its own, its origin's, or that of the chat message it names.</summary>
    private FeedRowViewModel? RowOf(BotEvent e)
    {
        if (_all.FirstOrDefault(r => ReferenceEquals(r.Root, e)) is { } own) return own;
        if (!IsDetail(e.Type)) return null;
        if (e.Origin is { } origin) return _all.FirstOrDefault(r => ReferenceEquals(r.Root, origin));
        // A command whose permission had to be looked up comes later, on its own.
        var id = FeedRowViewModel.Arg(e, "messageId");
        if (id.Length == 0 || e.Type is ChatHub.MessageEvent or ChatHub.ActivityEvent) return null;
        var key = FeedRowViewModel.KeyOf(FeedRowViewModel.Arg(e, "platform"), id);
        return _all.FirstOrDefault(r => r.MessageKey == key);
    }

    private void RefreshSoon(FeedRowViewModel row) => Dispatcher.UIThread.Post(() =>
    {
        row.Refresh();
        Place(row);
    }, DispatcherPriority.Background);

    /// <summary>A run finished: the row that started it says how it went (UI thread).</summary>
    public void RunFinished(Guid runId)
    {
        foreach (var row in _all)
        {
            if (!row.RunIds.Contains(runId)) continue;
            RefreshSoon(row);
            return;
        }
    }

    internal void AskWhy(FeedRowViewModel row) => WhyRequested?.Invoke(row.Explains(Engine?.Decisions));

    private bool Matches(FeedRowViewModel row) =>
        Filter.OnlyProblems ? row.IsProblem : Filter.Category is not { } category || row.Category == category;

    /// <summary>Puts one row where it belongs, or takes it out, without touching the others.</summary>
    private void Place(FeedRowViewModel row)
    {
        var shown = Rows.IndexOf(row);
        var wanted = Matches(row) && _all.Contains(row);
        if (wanted == shown >= 0) return;
        if (!wanted) Rows.RemoveAt(shown);
        else
        {
            var index = 0;
            foreach (var other in _all)
            {
                if (ReferenceEquals(other, row)) break;
                if (index < Rows.Count && ReferenceEquals(Rows[index], other)) index++;
            }
            Rows.Insert(index, row);
        }
        OnPropertyChanged(nameof(HasRows));
    }

    private void Apply()
    {
        Rows.SyncTo(_all.Where(Matches).ToArray());
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(EmptyText));
    }
}
