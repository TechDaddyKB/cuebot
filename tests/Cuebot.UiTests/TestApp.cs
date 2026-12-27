using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cuebot.UiTests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
// Avalonia resets its dispatcher before every test, and the first thread to read Dispatcher.UIThread after that owns
// it. A plain [Fact] running alongside can take it from the headless session, which fails the next [AvaloniaFact] with
// "a different thread owns it". Parallel classes also stalled the thread pool for seconds on a loaded machine, past
// the timeouts of the sign-in, watchdog and single-instance tests. BindingErrors is process-wide too.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Cuebot.UiTests;

public static class TestApp
{
    public static readonly BindingErrorSink BindingErrors = new();

    public static AppBuilder BuildAvaloniaApp()
    {
        Logger.Sink = BindingErrors;
        var builder = AppBuilder.Configure<Cuebot.App.App>()
            .UseSkia()
            .UseHarfBuzz()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        var platform = builder.RuntimePlatformServicesInitializer;
        return builder.UseRuntimePlatformSubsystem(() =>
        {
            ClaimDispatcher();
            BindingErrors.Clear();   // each test sees its own errors, not what an earlier test left
            platform?.Invoke();
        }, builder.RuntimePlatformServicesName ?? "");
    }

    /// <summary>
    /// The first step of each test's setup, right after Avalonia reset its dispatcher. Without it the session first reads
    /// Dispatcher.UIThread only once the platform services and Skia are up, and a late callback on a background thread
    /// (a service of the previous test that logs or reports a status as it ends) could become the owner meanwhile.
    /// </summary>
    /// <remarks>
    /// Such a callback can still get in between that reset and this call. It is then reset once more, as it would have
    /// been had it come just before, and noted as a diagnostic message. A thread that keeps taking it fails the test.
    /// </remarks>
    private static void ClaimDispatcher()
    {
        for (var attempt = 1; ; attempt++)
        {
            var dispatcher = Dispatcher.UIThread;
            if (dispatcher.CheckAccess()) return;
            var problem = $"Thread {dispatcher.Thread.ManagedThreadId} ('{dispatcher.Thread.Name}') took Dispatcher.UIThread before the test's " +
                "own thread did: something an earlier test started is still running.";
            if (attempt == 10) throw new InvalidOperationException(problem);
            TestContext.Current.SendDiagnosticMessage(problem);
            ResetBeforeUnitTests(null);
        }
    }

    /// <summary>The reset Avalonia.Headless does before every test.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ResetBeforeUnitTests")]
    private static extern void ResetBeforeUnitTests(Dispatcher? dispatcher);

    /// <summary>Saves the window's last rendered frame as a PNG (the screenshots the tests leave behind).</summary>
    /// <remarks>
    /// Always save through this. Avalonia's Skia bitmap encodes a view of its own pixels and nothing keeps the bitmap
    /// alive meanwhile, so with <c>CaptureRenderedFrame()?.Save(...)</c> a GC can finalize it and free the pixels
    /// mid-encode: a SIGSEGV that ends the test process, and the runner then reports the tests that ran as if they
    /// were all of them. Holding the frame until the save returns (and disposing it) closes that window.
    /// </remarks>
    public static void SaveFrame(TopLevel window, string path)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(path, PngBitmapEncoderOptions.Default);
    }
}

/// <summary>Collects binding and XAML errors so tests can fail on broken bindings.</summary>
public sealed class BindingErrorSink : ILogSink
{
    private readonly List<string> _errors = [];

    public IReadOnlyList<string> Errors
    {
        get { lock (_errors) return _errors.ToArray(); }
    }

    public void Clear()
    {
        lock (_errors) _errors.Clear();
    }

    public bool IsEnabled(LogEventLevel level, string area) =>
        level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
        Log(level, area, source, messageTemplate, []);

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (!IsEnabled(level, area)) return;
        var message = propertyValues.Length == 0 ? messageTemplate : $"{messageTemplate} | {string.Join(" | ", propertyValues)}";
        lock (_errors) _errors.Add($"[{area}] {message}");
    }
}
