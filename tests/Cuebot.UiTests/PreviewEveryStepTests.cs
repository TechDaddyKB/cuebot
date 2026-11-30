using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Security.Cryptography;
using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cuebot.UiTests;

/// <summary>Previews every step type the app has, in a host where using a step or the network trips a wire.</summary>
public sealed class PreviewEveryStepTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-preview-all-").FullName;
    private readonly string _probeDir = Directory.CreateTempSubdirectory("cuebot-preview-probe-").FullName;
    private readonly ConcurrentQueue<string> _used = new();

    public ValueTask DisposeAsync()
    {
        Directory.Delete(_dataDir, true);
        Directory.Delete(_probeDir, true);
        return ValueTask.CompletedTask;
    }

    /// <summary>Stands in for a step: any use of it, even reading its settings, is recorded and fails.</summary>
    private sealed class Tripwire(string typeId, ConcurrentQueue<string> used) : IFlowContainerHandler, IDynamicBranchesProvider
    {
        public string TypeId => typeId;
        public string Category => "";
        public string DisplayName => "";
        public IReadOnlyList<ParameterDescriptor> Parameters => throw Used("Parameters");
        public IReadOnlyList<string> Branches => throw Used("Branches");
        public IReadOnlyList<string> GetBranches(IReadOnlyDictionary<string, string> parameters) => throw Used("GetBranches");
        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct) => throw Used("ExecuteAsync");
        public Task<FlowOutcome> ExecuteFlowAsync(ActionRunContext context, FlowStep step, CancellationToken ct) => throw Used("ExecuteFlowAsync");

        private InvalidOperationException Used(string what)
        {
            used.Enqueue($"{typeId}.{what}");
            return new InvalidOperationException($"A preview used {typeId}.{what}");
        }
    }

    private sealed class NoHttp(ConcurrentQueue<string> used) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            used.Enqueue($"HTTP {request.RequestUri}");
            throw new InvalidOperationException("A preview sent a request");
        }
    }

    /// <summary>What the framework reports about sockets, name lookups and requests.</summary>
    private sealed class NetworkEvents : EventListener
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        public ConcurrentQueue<string> Seen { get; } = new();

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name is "System.Net.Sockets" or "System.Net.NameResolution" or "System.Net.Http") EnableEvents(source, EventLevel.Informational);
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            // Only this test's own thread: other tests may use local sockets at the same time.
            if (Environment.CurrentManagedThreadId == _thread && e.EventName is not "EventCounters") Seen.Enqueue($"{e.EventSource.Name} {e.EventName}");
        }
    }

    private static Dictionary<string, string> Files(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .ToDictionary(f => f, f =>
        {
            using var file = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(file)) + File.GetLastWriteTimeUtc(f).Ticks;
        });

    [Fact]
    public async Task Previewing_every_step_type_uses_nothing_and_saves_nothing()
    {
        // The real steps, with settings that would do something, filled in from what each one declares.
        var steps = new List<SubActionDefinition>();
        await using (var real = AppHost.Create(new AppPaths(_probeDir)))
        {
            foreach (var handler in real.Get<Registry>().SubActions)
            {
                var step = new SubActionDefinition { Type = handler.TypeId };
                foreach (var p in handler.Parameters)
                    step.Parameters[p.Key] = p.Kind switch
                    {
                        ParameterKind.Number => "1",
                        ParameterKind.Boolean or ParameterKind.Choice => p.DefaultValue,
                        _ => p.Key switch { "url" => "http://127.0.0.1:9/", "file" or "path" => Path.Combine(_dataDir, "preview-made-this.txt"), "command" or "program" => "true", _ => "%user%" },
                    };
                foreach (var branch in SubActionBranches.For(handler, step)) step.Branch(branch).Add(new SubActionDefinition { Type = "core.comment" });
                steps.Add(step);
            }
        }
        Assert.True(steps.Count > 800, $"only {steps.Count} step types");
        steps.Add(new SubActionDefinition { Type = "third.party", Parameters = { ["x"] = "y" } });

        var host = AppHost.Create(new AppPaths(_dataDir), overrides: services =>
        {
            services.RemoveAll<ISubActionHandler>();
            foreach (var step in steps) services.AddSingleton<ISubActionHandler>(new Tripwire(step.Type, _used));
            services.AddSingleton(new HttpClient(new NoHttp(_used)));
        });
        try
        {
            var engine = host.Get<ActionEngine>();
            var profile = host.Get<ProfileService>();
            var globals = host.Get<GlobalVariables>();
            Assert.Equal(steps.Count, host.Get<Registry>().SubActions.Count);
            globals.Set("g", "1", persist: true);
            globals.Flush();
            profile.NotifyChanged();
            await Task.Delay(1500, TestContext.Current.CancellationToken);   // what starting up saves is saved
            profile.Flush();
            globals.Flush();

            var log = host.Get<AppLog>();
            log.EntryAdded += e => _used.Enqueue($"log: {e.Message}");
            using var events = host.Get<EventBus>().Subscribe(e => _used.Enqueue($"event {e.Type}"));
            globals.VariableChanged += c => _used.Enqueue($"global {c.Name}");
            engine.History.Changed += (_, _) => _used.Enqueue("history");
            engine.Queues.Changed += () => _used.Enqueue("queues");
            engine.RunStarted += r => _used.Enqueue($"run {r.Action.Name}");
            engine.RunCompleted += r => _used.Enqueue($"run ended {r.ActionName}");
            engine.SubActionStarting += s => _used.Enqueue($"step {s.Step.Type}");
            var before = Files(_dataDir);
            using var network = new NetworkEvents();

            var previewed = 0;
            foreach (var step in steps)
            {
                // Alone, as a branch, and inside an action another one runs.
                var condition = new SubActionDefinition { Type = "core.if", Parameters = { ["left"] = "%random%", ["right"] = "1" } };
                condition.Branch("True").Add(step);
                var action = new ActionDefinition { Name = "Preview me", SubActions = [step, condition] };
                var request = PreviewRequests.Create(action, [.. profile.Snapshot.Actions, action], globals,
                    engine.TestArguments(null, new Dictionary<string, object?> { ["user"] = "Ann", ["message"] = "Hi" }));
                var preview = ActionPreviewer.Run(request, TestContext.Current.CancellationToken);

                Assert.True(preview.Problem is null, $"{step.Type}: {preview.Problem}");
                var first = preview.Steps[0];
                Assert.Equal(step.Id, first.StepId);
                if (StepPreviews.TypeIds.Contains(step.Type))
                {
                    previewed++;
                }
                else
                {
                    Assert.Equal((PreviewState.NotPreviewed, ""), (first.State, first.Text));   // nothing of its settings is shown either
                    if (step.Type.StartsWith("code.", StringComparison.Ordinal) || step.Type == "third.party")
                        Assert.Contains(preview.Steps, s => s.MayRun);
                }
            }
            Assert.Equal(StepPreviews.TypeIds.Count, previewed);

            Assert.True(_used.IsEmpty, string.Join("\n", _used));
            Assert.True(network.Seen.IsEmpty, string.Join("\n", network.Seen));
            Assert.Empty(engine.History.Entries);
            Assert.Empty(engine.Queues.Queues.Where(q => q.Running > 0 || q.Pending > 0));
            profile.Flush();
            globals.Flush();
            await Task.Delay(1500, TestContext.Current.CancellationToken);   // longer than the delay settings are saved after
            Assert.Equal(before.OrderBy(f => f.Key), Files(_dataDir).OrderBy(f => f.Key));
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    [Fact]
    public void Nothing_a_preview_is_given_is_changed()
    {
        var globals = new GlobalVariables(null, new AppLog());
        var action = new ActionDefinition { Name = "A", SubActions = [new SubActionDefinition { Type = "core.setArgument", Parameters = { ["name"] = "user", ["value"] = "changed" } }] };
        var args = new Dictionary<string, object?> { ["user"] = "Ann" };
        var hash = ActionDefinitionHash.Of(action);
        var request = PreviewRequests.Create(action, [action], globals, args);
        ActionPreviewer.Run(request, TestContext.Current.CancellationToken);
        Assert.Equal("Ann", args["user"]);
        Assert.Equal("Ann", request.Variables["user"]);
        Assert.Equal(hash, ActionDefinitionHash.Of(action));
        Assert.NotSame(action, request.Action);
        Assert.NotSame(action.SubActions[0].Parameters, request.Action.SubActions[0].Parameters);
    }
}
