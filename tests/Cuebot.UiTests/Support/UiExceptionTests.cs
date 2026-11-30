using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Diagnostics;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Support;
using Cuebot.App.Views;
using Cuebot.App.Views.Extras.Desktop;
using Cuebot.Core;
using Cuebot.Core.Desktop.Notifications;
using Cuebot.Core.Logging;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests.Support;

/// <summary>R1 of the review follow-up: an unhandled UI-thread exception does not end Cuebot mid-stream.</summary>
public sealed class UiExceptionTests : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-uiex-").FullName;
    private readonly AppPaths _paths;
    private readonly List<SurvivedError> _toasts = [];
    private readonly List<Exception> _fatal = [];
    private readonly AppLog _log = new();
    private DateTimeOffset _now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private bool _windowUp = true;
    private Window? _window;
    private AppHost? _host;

    public UiExceptionTests() => _paths = new AppPaths(_dir);

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { }
    }

    private UiExceptionHandler Handler() => new()
    {
        IsWindowUp = () => _windowUp,
        WriteFatal = _fatal.Add,
        WriteSurvived = ex => CrashCapture.WriteCrash(_paths, ex, "UI thread", false, [], _now, "Wayland"),
        Log = write => write(_log),
        Notify = _toasts.Add,
        Clock = () => _now,
        Windows = () => _window is null ? [] : [_window],
    };

    private static Exception Thrown(Exception ex)
    {
        try { throw ex; }
        catch (Exception caught) { return caught; }
    }

    private static Exception Boom() => Thrown(new InvalidOperationException("Page broke"));

    // ---- The real dispatcher ----

    [AvaloniaFact]
    public async Task Exceptions_from_posts_async_void_commands_and_clicks_do_not_end_the_app()
    {
        var handler = Handler();
        _window = new Window { Width = 300, Height = 200 };
        var button = new Button { Content = "x", Width = 100, Height = 40, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        button.Click += (_, _) => throw new InvalidOperationException("click");
        _window.Content = new StackPanel { Children = { button } };
        _window.Show();
        handler.Attach(Dispatcher.UIThread);
        try
        {
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("post"));
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(_log.Recent(), e => e.Message.EndsWith(": post", StringComparison.Ordinal));

            AsyncVoid();
            await Pump();
            new AsyncRelayCommand(async () =>
            {
                await Task.Yield();
                throw new NotSupportedException("command");
            }).Execute(null);
            await Pump();

            _window.MouseDown(new Point(20, 20), MouseButton.Left);
            _window.MouseUp(new Point(20, 20), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally { handler.Detach(Dispatcher.UIThread); }

        var files = Directory.GetFiles(new CrashStore(_paths).Folder).Select(f => CrashStore.Read(f)!).ToArray();
        // Same clock, so files of one millisecond overwrite each other; every failure is in the log.
        Assert.All(files, f => Assert.False(f.Terminating));
        var logged = string.Join("\n", _log.Recent().Select(e => e.Message));
        foreach (var message in new[] { "post", "async void", "command", "click" }) Assert.Contains(message, logged);
        Assert.Empty(_fatal);
        Assert.Single(_toasts);   // within ToastGap: one toast, not four
        _window.Close();

        static async void AsyncVoid()
        {
            await Task.Yield();
            throw new ArgumentException("async void");
        }

        static async Task Pump()
        {
            for (var i = 0; i < 5; i++)
            {
                await Task.Delay(5);
                Dispatcher.UIThread.RunJobs();
            }
        }
    }

    private sealed class BadLayout : Control
    {
        public bool Fails { get; set; }
        public bool FailsOnce { get; set; }
        public int Measured { get; private set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            Measured++;
            var fails = Fails || FailsOnce;
            FailsOnce = false;
            return fails ? throw new InvalidOperationException("layout") : new Size(10, 10);
        }
    }

    /// <summary>Avalonia itself never lays a window out again after a layout pass threw; this also pins the members the recovery needs.</summary>
    [AvaloniaFact]
    public void A_failed_layout_pass_does_not_freeze_the_window()
    {
        var handler = Handler();
        var bad = new BadLayout();
        _window = new Window { Content = new StackPanel { Children = { bad } }, Width = 300, Height = 200 };
        _window.Show();
        handler.Attach(Dispatcher.UIThread);
        try
        {
            // One failure: the window lays out later changes as before, without help.
            bad.FailsOnce = true;
            Relayout();
            Assert.EndsWith(": layout", Assert.Single(_log.Recent()).Message);
            var later = new TextBlock { Text = "later" };
            ((StackPanel)_window.Content!).Children.Add(later);
            Relayout();
            Assert.True(later.Bounds.Height > 0);
            Assert.Equal(3, bad.Measured);

            _now += TimeSpan.FromMinutes(1);
            bad.Fails = true;
            Relayout();
            Assert.Equal(2, _log.Recent().Count);
            bad.Fails = false;
            _now += TimeSpan.FromMinutes(1);
            handler.RecoverLayout();   // in case the quick tries ran out: what the timer does
            var before = bad.Measured;
            var other = new TextBlock { Text = "new" };
            ((StackPanel)_window.Content!).Children.Add(other);
            Relayout();
            Assert.True(bad.Measured > before);
            Assert.True(other.Bounds.Height > 0);
            Assert.Single(_toasts);

            // A layout that keeps failing waits instead of failing in a loop, so it never ends Cuebot...
            _now += TimeSpan.FromMinutes(1);
            bad.Fails = true;
            before = bad.Measured;
            for (var i = 0; i < 200; i++)
            {
                _now += TimeSpan.FromMilliseconds(10);
                Relayout();
            }
            Assert.InRange(bad.Measured - before, 1, UiExceptionHandler.LayoutTries + 1);
            Assert.Empty(_fatal);

            // ...and works again once the failing page is gone.
            var page = new TextBlock { Text = "another page" };
            _window.Content = page;
            handler.RecoverLayout();   // what the timer does
            Relayout();
            Assert.True(page.Bounds.Height > 0);
        }
        finally { handler.Detach(Dispatcher.UIThread); }

        void Relayout()
        {
            bad.InvalidateMeasure();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Before_the_main_window_is_up_an_exception_is_fatal()
    {
        _windowUp = false;
        var handler = Handler();
        handler.Attach(Dispatcher.UIThread);
        try
        {
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("start"));
            Assert.Equal("start", Assert.Throws<InvalidOperationException>(() => Dispatcher.UIThread.RunJobs()).Message);
        }
        finally { handler.Detach(Dispatcher.UIThread); }
        Assert.Equal("start", Assert.Single(_fatal).Message);
        Assert.Empty(_toasts);
        Assert.False(Directory.Exists(new CrashStore(_paths).Folder));   // the fatal writer makes the file
    }

    // ---- What stays fatal ----

    [Fact]
    public void Out_of_memory_stack_overflow_and_memory_corruption_stay_fatal_also_when_wrapped()
    {
        foreach (var ex in new Exception[]
                 {
                     new OutOfMemoryException(), new InsufficientMemoryException(), new StackOverflowException(), new AccessViolationException(), new SEHException(),
                     new TargetInvocationException(new OutOfMemoryException()), new AggregateException(new IOException(), new AccessViolationException()),
                     new TypeInitializationException("T", new OutOfMemoryException()),
                 })
        {
            Assert.True(UiExceptionGuard.IsFatal(ex), ex.GetType().Name);
            Assert.False(Handler().Survive(ex));
        }
        Assert.False(UiExceptionGuard.IsFatal(new TargetInvocationException(new IOException())));
        Assert.False(UiExceptionGuard.IsFatal(new InsufficientExecutionStackException()));
        Assert.Empty(_toasts);
    }

    [Fact]
    public void The_same_failure_in_a_loop_is_fatal_but_a_slow_repeat_is_not()
    {
        var slow = Handler();
        for (var i = 0; i < 500; i++)
        {
            _now += TimeSpan.FromMilliseconds(100);   // ten a second, as in a busy chat
            Assert.True(slow.Survive(Boom()));
        }
        Assert.Empty(_fatal);

        var loop = Handler();
        var survived = 0;
        while (survived < 1000 && loop.Survive(Boom()))
        {
            survived++;
            _now += TimeSpan.FromMilliseconds(16);
        }
        Assert.Equal(UiExceptionGuard.RepeatLimit, survived);
        Assert.Single(_fatal);
    }

    [Fact]
    public void A_loop_that_alternates_between_failures_is_fatal_too()
    {
        var handler = Handler();
        Func<Exception>[] kinds = [() => Thrown(new IOException()), () => Thrown(new ArgumentException()), () => Thrown(new FormatException()), () => Thrown(new TimeoutException())];
        var survived = 0;
        while (survived < 1000 && handler.Survive(kinds[survived % kinds.Length]())) survived++;
        Assert.Equal(UiExceptionGuard.TotalLimit, survived);
    }

    [Fact]
    public void A_failure_that_keeps_coming_is_exposed_until_it_has_stopped_for_a_while()
    {
        var handler = Handler();
        Assert.False(handler.IsFailing);
        Assert.True(handler.Survive(Boom()));
        Assert.True(handler.Survive(Thrown(new FormatException())));
        Assert.True(handler.Survive(Boom()));
        Assert.False(handler.IsFailing);   // now and then is not "keeps failing"
        for (var i = 0; i < 5; i++)
        {
            _now += UiExceptionHandler.LayoutRetry;   // a layout that is tried again every two seconds
            Assert.True(handler.Survive(Boom()));
            Assert.True(handler.IsFailing);
        }
        _now += UiExceptionGuard.FailingWindow - TimeSpan.FromSeconds(1);
        Assert.True(handler.IsFailing);
        _now += TimeSpan.FromSeconds(1);
        Assert.False(handler.IsFailing);
    }

    // ---- Files, log and toasts ----

    [Fact]
    public void One_file_per_failure_throttled_log_lines_and_toasts()
    {
        var handler = Handler();
        for (var i = 0; i < 20; i++)
        {
            Assert.True(handler.Survive(Boom()));
            _now += TimeSpan.FromSeconds(1);
        }
        var file = Assert.Single(Directory.GetFiles(new CrashStore(_paths).Folder));
        Assert.EndsWith(".handled.json", file);
        Assert.Equal(file, Assert.Single(_toasts).Path);
        Assert.Equal(2, _log.Recent().Count);
        Assert.Contains("9 more times", _log.Recent()[1].Message);
        Assert.Contains(file, _log.Recent()[0].Message);

        Assert.True(handler.Survive(Thrown(new FormatException("other"))));   // a second failure, but too soon for a toast
        Assert.Single(_toasts);
        _now += UiExceptionGuard.ToastGap;
        Assert.True(handler.Survive(Thrown(new FormatException("other"))));
        Assert.Equal(2, _toasts.Count);
        _now += UiExceptionGuard.SameToastGap;
        Assert.True(handler.Survive(Boom()));
        Assert.Equal(3, _toasts.Count);
    }

    [Fact]
    public void A_failing_report_never_makes_a_survivable_error_fatal()
    {
        var handler = new UiExceptionHandler
        {
            IsWindowUp = () => true,
            WriteFatal = _fatal.Add,
            WriteSurvived = _ => throw new IOException("disk full"),
            Log = _ => throw new ObjectDisposedException("log"),
            Notify = _ => throw new InvalidOperationException("toast"),
            Windows = () => [],
        };
        Assert.True(handler.Survive(Boom()));
        Assert.Empty(_fatal);
        Assert.False(handler.Survive(new OutOfMemoryException()));   // nor a fatal one survivable
        for (var i = 1; i < UiExceptionGuard.RepeatLimit; i++) Assert.True(handler.Survive(Boom()));
        Assert.False(handler.Survive(Boom()));
    }

    [Fact]
    public void Survived_errors_are_never_the_closed_unexpectedly_prompt_and_never_push_out_a_crash()
    {
        var store = new CrashStore(_paths);
        var crash = CrashCapture.WriteCrash(_paths, Boom(), "UI thread", true, [], _now, "Wayland");
        for (var i = 1; i <= CrashStore.Keep + 5; i++)
            CrashCapture.WriteCrash(_paths, Boom(), "UI thread", false, [], _now.AddMinutes(i), "Wayland");
        Assert.Equal(crash, store.LatestUnseen());
        Assert.Equal(CrashStore.Keep + 1, Directory.GetFiles(store.Folder).Length);
        Assert.False(CrashStore.Read(store.Latest()!)!.Terminating);
        store.MarkAllSeen();
        Assert.Null(store.LatestUnseen());
        Assert.Equal(CrashStore.Keep, Directory.GetFiles(store.Folder, "*.handled.json").Length);   // kept for the report form
    }

    // ---- The toast and the report form ----

    private sealed class FakeToasts : IToastPresenter
    {
        public List<(DesktopNotification Notification, Action Activated)> Shown { get; } = [];
        public bool IsAvailable => true;
        public void Show(DesktopNotification notification, Action activated) => Shown.Add((notification, activated));
    }

    [AvaloniaFact]
    public void The_toast_opens_the_report_form_and_sends_nothing_by_itself()
    {
        var toasts = new FakeToasts();
        // Automatic sending is on: it is for crashes, so a survived error must not use it.
        File.WriteAllText(Path.Combine(_dir, "reports.json"), "{ \"sendCrashesAutomatically\": true }");
        var path = CrashCapture.WriteCrash(_paths, Boom(), "UI thread", false, [], _now, "Wayland");
        var host = _host = AppHost.Create(_paths, overrides: s => s.AddSingleton<IToastPresenter>(toasts));
        var vm = new MainWindowViewModel(host);
        Assert.True(vm.Support.Report.SendCrashesAutomatically);
        Assert.False(vm.Support.CrashBanner.IsVisible);
        Assert.Null(vm.Support.CrashBanner.Automatic);
        var shown = false;
        vm.ShowWindowRequested += () => shown = true;

        vm.ShowSurvivedError(new SurvivedError(path));
        var (toast, activate) = Assert.Single(toasts.Shown);
        Assert.Equal("Send report", toast.ActionLabel);
        Assert.Contains("kept running", toast.Message);
        Assert.Same(vm.Dashboard, vm.SelectedPage);

        activate();
        Assert.True(shown);
        Assert.Same(vm.Support, vm.SelectedPage);
        Assert.Equal(SupportViewModel.ReportTab, vm.Support.SelectedTab);
        var report = vm.Support.Report;
        Assert.True(report.IncludeCrash);
        Assert.Equal("Error: InvalidOperationException: Page broke", report.Title);
        Assert.Equal("Cuebot showed an error and kept running.", report.Actual);
        Assert.Contains("Page broke", report.Preview);
        Assert.False(report.IsBusy);
        Assert.False(report.HasIssue);
        Assert.True(File.Exists(path));

        // Without a file there is nothing to report, so no button.
        vm.ShowSurvivedError(new SurvivedError(null));
        Assert.Equal("", toasts.Shown[1].Notification.ActionLabel);
    }

    [AvaloniaFact]
    public void The_toast_button_activates_it()
    {
        var activated = 0;
        var toast = AvaloniaToastPresenter.CreateWindow(new DesktopNotification("Something went wrong", "Cuebot hit an error and kept running.") { ActionLabel = "Send report" },
            () => activated++);
        toast.Show();
        Dispatcher.UIThread.RunJobs();
        var button = toast.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ToastAction");
        Assert.Equal("Send report", button.Content);
        var at = button.TranslatePoint(new Point(5, 5), toast)!.Value;
        toast.MouseDown(at, MouseButton.Left);
        toast.MouseUp(at, MouseButton.Left);
        Assert.Equal(1, activated);
        toast.Close();

        var plain = AvaloniaToastPresenter.CreateWindow(new DesktopNotification("Hi", "there"));
        plain.Show();
        Assert.DoesNotContain(plain.GetVisualDescendants().OfType<Button>(), b => b.Name == "ToastAction");
        plain.Close();
    }

    // ---- Half-changed state ----

    private sealed class BadPage() : PageViewModel("Bad")
    {
        public override void OnLeft() => throw new InvalidOperationException("leaving");
        public override void OnEntered() => throw new InvalidOperationException("entering");
    }

    [AvaloniaFact]
    public void A_page_that_fails_while_it_opens_or_closes_does_not_stop_the_page_change()
    {
        var handler = Handler();
        var host = _host = AppHost.Create(_paths);
        var vm = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = vm, Width = 1200, Height = 800 };
        window.Show();
        var bad = new BadPage();
        var changed = 0;
        vm.PropertyChanged += (_, e) => changed += e.PropertyName == nameof(vm.SelectedPage) ? 1 : 0;
        handler.Attach(Dispatcher.UIThread);
        try
        {
            vm.SelectedPage = bad;
            Assert.Equal(1, changed);
            vm.SelectedPage = vm.Support;
            Assert.Equal(2, changed);
            Dispatcher.UIThread.RunJobs();
        }
        finally { handler.Detach(Dispatcher.UIThread); }
        var logged = string.Join("\n", _log.Recent().Select(e => e.Message));
        Assert.Contains("entering", logged);
        Assert.Contains("leaving", logged);
        window.Close();
    }
}
