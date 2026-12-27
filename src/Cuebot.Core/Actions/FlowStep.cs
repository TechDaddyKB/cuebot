using Cuebot.Core.BuiltIn;

namespace Cuebot.Core.Actions;

/// <summary>
/// The running step handed to an <see cref="IFlowContainerHandler"/>: re-resolves its parameters (variables may
/// change between loop iterations) and runs its branches through the engine.
/// </summary>
public sealed class FlowStep
{
    private readonly ActionEngine _engine;
    private readonly ActionRunContext _context;

    internal FlowStep(ActionEngine engine, ActionRunContext context, ISubActionHandler handler, SubActionDefinition definition)
    {
        _engine = engine;
        _context = context;
        Handler = handler;
        Definition = definition;
    }

    public ISubActionHandler Handler { get; }
    public SubActionDefinition Definition { get; }

    /// <summary>Looks up what an imported text needs, before the settings are read again (a loop's next round).</summary>
    internal Task PrepareAsync(CancellationToken ct) => _context.Source?.PrepareAsync(_context, Handler, Definition, ct) ?? Task.CompletedTask;

    /// <summary>Parameter values resolved against the current arguments and globals.</summary>
    public ParameterValues ResolveParameters() => ActionEngine.ResolveParameters(Handler, Definition, _context);

    /// <summary>The child steps of a branch (empty when it has none).</summary>
    public IReadOnlyList<SubActionDefinition> GetBranch(string name) =>
        Definition.Branches.TryGetValue(name, out var list) ? list : [];

    /// <summary>Runs a branch's enabled steps in order.</summary>
    public Task<FlowOutcome> RunBranchAsync(string name, CancellationToken ct)
    {
        NoteBranch(name);
        return _engine.RunChainAsync(_context, GetBranch(name), ct);
    }

    /// <summary>Runs ONE enabled child of a branch, picked by <see cref="SubActionDefinition.Weight"/>.</summary>
    public Task<FlowOutcome> RunRandomChildAsync(string name, CancellationToken ct) =>
        _engine.RunRandomAsync(_context, GetBranch(name), ct);

    /// <summary>As above, but every enabled child once before any repeats, remembered under <paramref name="key"/>.</summary>
    public Task<FlowOutcome> RunRandomChildAsync(string name, RoundMemory memory, string key, CancellationToken ct) =>
        _engine.RunRandomAsync(_context, GetBranch(name), ct, memory, key);

    /// <summary>Runs all enabled children of a branch at the same time (see <see cref="ActionDefinition.ConcurrentSubActions"/>).</summary>
    public Task<FlowOutcome> RunBranchConcurrentlyAsync(string name, CancellationToken ct) =>
        _engine.RunConcurrentlyAsync(_context, GetBranch(name), ct);

    private void NoteBranch(string name)
    {
        if (_context.Trace is not { } trace) return;
        if (Handler is WhileSubAction) trace.Iterated(_context.CurrentStep);
        else if (Handler.Branches.Count != 1) trace.Took(_context.CurrentStep, name);
    }

    /// <summary>Runs the named branches at the same time, each in order, and waits until all of them are done.</summary>
    public Task<FlowOutcome> RunBranchesTogetherAsync(IEnumerable<string> names, CancellationToken ct) =>
        _engine.RunLanesAsync(_context, names.Select(GetBranch).ToArray(), ct);
}
