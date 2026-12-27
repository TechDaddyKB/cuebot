namespace Cuebot.Core.Actions.Preview;

/// <summary>A setting a step preview reads: key, default and (for a list) the options, as the real step declares them.</summary>
public sealed record PreviewSetting(string Key, string Default = "", params string[] Choices)
{
    /// <summary>A list whose options depend on the computer (the platforms with a chat).</summary>
    public bool OpenList { get; init; }

    /// <summary>The step fills in the variables itself (<see cref="ParameterDescriptor.ResolveVariables"/> is off): read it with <see cref="PreviewCall.Raw"/>.</summary>
    public bool Raw { get; init; }
}

/// <summary>
/// What one step type would do, worked out from its settings and the preview's variables. This is not
/// <see cref="ISubActionHandler"/> and shares no execute path with it: a step type can only be previewed when it has one
/// of these in <see cref="StepPreviews"/>, and nothing outside this namespace can add one.
/// </summary>
internal interface IStepPreview
{
    string TypeId { get; }
    IReadOnlyList<PreviewSetting> Settings { get; }

    /// <summary>The ways the step can end, each with the variables it leaves.</summary>
    PreviewFlow Preview(PreviewCall call);
}

/// <summary>The steps that can be previewed. Every other type is "not previewed".</summary>
public static class StepPreviews
{
    private static readonly Dictionary<string, IStepPreview> All =
        FlowPreviews.All.Concat(VariablePreviews.All).Concat(EffectPreviews.All).ToDictionary(p => p.TypeId, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> TypeIds { get; } = All.Keys.Order(StringComparer.Ordinal).ToArray();

    /// <summary>The settings a preview reads, so a test can compare them with the real step's.</summary>
    public static IReadOnlyList<PreviewSetting> Settings(string typeId) => All[typeId].Settings;

    /// <summary>The steps whose preview is a planned effect (a chat message, a change in OBS).</summary>
    public static IReadOnlyList<string> EffectTypeIds { get; } = EffectPreviews.All.Select(p => p.TypeId).Order(StringComparer.Ordinal).ToArray();

    internal static IStepPreview? Find(string typeId) => All.GetValueOrDefault(typeId);
}

/// <summary>The ways a step or a chain of steps can end. One way: certain. Several: which one is not known.</summary>
internal sealed class PreviewFlow
{
    public enum End
    {
        Completed,
        Stop,
        Break,
        Continue,
        Fail,
    }

    private const string Differs = "depends on which way the action goes";
    private readonly PreviewScope?[] _ends = new PreviewScope?[5];

    public PreviewScope? this[End end] => _ends[(int)end];

    public bool Certain
    {
        get
        {
            var ways = 0;
            foreach (var scope in _ends)
                if (scope is not null) ways++;
            return ways == 1;
        }
    }

    public bool Only(End end) => Certain && this[end] is not null;

    public PreviewFlow Add(End end, PreviewScope? scope)
    {
        if (scope is null) return this;
        ref var slot = ref _ends[(int)end];
        slot = slot is null ? scope : PreviewScope.Merge(slot, scope, Differs);
        return this;
    }

    public PreviewFlow Add(PreviewFlow other)
    {
        for (var i = 0; i < _ends.Length; i++) Add((End)i, other._ends[i]);
        return this;
    }

    /// <summary>The same, for a list that carries on after a failure: failing is one more way to come to its end.</summary>
    public PreviewFlow CarriedOn()
    {
        if (this[End.Fail] is not { } failed) return this;
        var flow = new PreviewFlow();
        for (var end = End.Completed; end < End.Fail; end++) flow.Add(end, this[end]);
        return flow.Add(End.Completed, failed);
    }

    /// <summary>The variables however it ended; null when it has no end.</summary>
    public PreviewScope? Any()
    {
        PreviewScope? any = null;
        foreach (var scope in _ends)
            if (scope is not null) any = any is null ? scope : PreviewScope.Merge(any, scope, Differs);
        return any;
    }

    public static PreviewFlow Done(PreviewScope scope) => new PreviewFlow().Add(End.Completed, scope);
}
