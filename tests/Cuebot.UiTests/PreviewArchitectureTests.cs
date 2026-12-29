using System.Reflection;
using System.Runtime.CompilerServices;
using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;

namespace Cuebot.UiTests;

/// <summary>Proof from the compiled code that a preview (F8) has nothing it could act with.</summary>
public sealed class PreviewArchitectureTests : IAsyncLifetime
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-preview-arch-").FullName;
    private readonly AppHost _host;

    public PreviewArchitectureTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, true);
    }

    private static readonly Assembly Core = typeof(ActionPreviewer).Assembly;
    private static readonly string Namespace = typeof(ActionPreviewer).Namespace!;

    private static MethodBase[] PreviewCode() =>
        Core.GetTypes().Where(t => !t.IsNested && t.Namespace == Namespace).SelectMany(IlScan.Methods).ToArray();

    /// <summary>The only other code of ours a preview may reach: text, maths, comparing, and the plain definitions.</summary>
    private static readonly HashSet<string> PureTypes =
    [
        "Cuebot.Core.Actions.ActionDefinition", "Cuebot.Core.Actions.SubActionDefinition", "Cuebot.Core.Actions.Conditions",
        "Cuebot.Core.Actions.VariableResolver",
        "Cuebot.Core.BuiltIn.IfSubAction", "Cuebot.Core.BuiltIn.SwitchSubAction", "Cuebot.Core.BuiltIn.ParallelSubAction",
        "Cuebot.Core.BuiltIn.PickColorSubAction", "Cuebot.Core.BuiltIn.SendSignalSubAction",
        "Cuebot.Core.Variables.BuiltInVariables", "Cuebot.Core.Variables.FunctionNode", "Cuebot.Core.Variables.LiteralNode",
        "Cuebot.Core.Variables.TemplateNode", "Cuebot.Core.Variables.VariableNode", "Cuebot.Core.Variables.MathConstants",
        "Cuebot.Core.Variables.MathEvaluator", "Cuebot.Core.Variables.MathException", "Cuebot.Core.Variables.MathSpecialFunctions",
        "Cuebot.Core.Variables.TextFunction", "Cuebot.Core.Variables.TextFunctionException", "Cuebot.Core.Variables.TextFunctions",
        "Cuebot.Core.Variables.TextTemplate", "Cuebot.Core.Variables.ValueFormatter", "Cuebot.Core.Variables.VariableNames",
        "Cuebot.Core.Variables.VariableValues",
        "Cuebot.Core.Transfer.Profile.Import.SourceTextPieces", "Cuebot.Core.Transfer.Profile.Import.SourceTextPiece",
    ];

    /// <summary>The framework types a preview may use: values, collections, text, search patterns, a stopwatch.</summary>
    private static readonly HashSet<string> PlainFramework =
    [
        "System.Action", "System.ArgumentException", "System.Array", "System.Boolean", "System.Char", "System.DateTimeOffset", "System.Decimal",
        "System.Double", "System.Exception", "System.Func", "System.Guid", "System.IDisposable", "System.IFormattable", "System.IndexOutOfRangeException",
        "System.Int32", "System.Int64", "System.Math", "System.MemoryExtensions", "System.NotSupportedException", "System.Nullable", "System.Object",
        "System.Random", "System.ReadOnlySpan", "System.Span", "System.String", "System.StringComparer", "System.TimeSpan", "System.UInt32",
        "System.ValueTuple", "System.Buffers.SearchValues", "System.Diagnostics.Stopwatch", "System.Globalization.CultureInfo",
        "System.Globalization.StringInfo", "System.Linq.Enumerable", "System.Linq.IGrouping", "System.Text.StringBuilder",
        "System.Threading.CancellationToken", "System.Collections.Concurrent.ConcurrentDictionary",
        "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler", "System.Runtime.CompilerServices.RuntimeHelpers",
    ];

    /// <summary>Single members of types that could do more.</summary>
    private static readonly HashSet<string> PlainMembers =
        ["System.Environment.get_CurrentManagedThreadId", "System.Type.GetTypeFromHandle", "System.Type.op_Equality", "System.AppContext.TryGetSwitch", "System.AppContext.GetData", "System.Uri.EscapeDataString"];

    private static string Name(Type type)
    {
        while (type.DeclaringType is { } outer) type = outer;
        var name = type.FullName ?? $"{type.Namespace}.{type.Name}";
        return name.Split('`')[0];
    }

    private static bool IsPlain(MemberInfo member)
    {
        var type = member.DeclaringType!;
        if (type.IsArray) return true;
        var name = Name(type);
        return PlainFramework.Contains(name) || PlainMembers.Contains($"{name}.{member.Name}")
            || name.StartsWith("System.Collections.", StringComparison.Ordinal) || name.StartsWith("System.Text.RegularExpressions.", StringComparison.Ordinal);
    }

    [Fact]
    public void Everything_a_preview_can_reach_is_pure_logic()
    {
        var (ours, outside) = IlScan.Reach(PreviewCode());

        var other = ours.Select(m => m.DeclaringType!).Where(t => t.Namespace != Namespace).Select(Name)
            // What the compiler makes: collection expressions, generated search patterns, switch tables.
            .Where(n => !n.Contains("<", StringComparison.Ordinal) && !PureTypes.Contains(n)).Distinct().Order().ToArray();
        Assert.True(other.Length == 0, "A preview can reach code that is not on the list:\n" + string.Join("\n", other));

        var bad = outside.Where(m => !IsPlain(m)).Select(m => $"{m.DeclaringType}.{m.Name}").Distinct().Order().ToArray();
        Assert.True(bad.Length == 0, "A preview can reach framework code that is not on the list:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void No_step_handler_engine_service_or_log_is_within_reach()
    {
        var (ours, _) = IlScan.Reach(PreviewCode());
        Assert.DoesNotContain(ours, m => m.Name is "ExecuteAsync" or "ExecuteFlowAsync");
        // Handler classes only lend static helpers; none is ever made or called.
        Assert.DoesNotContain(ours, m => !m.IsStatic && typeof(ISubActionHandler).IsAssignableFrom(m.DeclaringType));
        Type[] active = [typeof(ActionEngine), typeof(Registry), typeof(ActionRunContext), typeof(FlowStep), typeof(AppLog), typeof(EventBus), typeof(ActionHistory),
            typeof(QueueService), typeof(GlobalVariables), typeof(ProfileService), typeof(ISubActionHandler), typeof(DispatchLog)];
        Assert.DoesNotContain(ours, m => active.Contains(m.DeclaringType));
        Assert.DoesNotContain(ours, m => m.GetParameters().Any(p => active.Contains(p.ParameterType)));
        foreach (var type in Core.GetTypes().Where(t => t.Namespace == Namespace))
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Assert.DoesNotContain(type.GetFields(all), f => active.Contains(f.FieldType));
        }
    }

    [Fact]
    public void A_preview_is_given_copies_and_nothing_that_can_be_called()
    {
        Type[] plain = [typeof(ActionDefinition), typeof(ActionDefinition[]), typeof(System.Globalization.CultureInfo), typeof(DateTimeOffset),
            typeof(Dictionary<string, object?>), typeof(string)];
        Assert.All(typeof(PreviewRequest).GetProperties(), p => Assert.Contains(p.PropertyType, plain));
        Assert.True(typeof(PreviewRequest).IsSealed && typeof(ActionDefinition).IsSealed && typeof(SubActionDefinition).IsSealed);
        // Nobody else can add a preview: the interface and the list are closed to other assemblies.
        Assert.False(Core.GetType(Namespace + ".IStepPreview")!.IsPublic);
        Type[] entry = [typeof(ActionPreviewer), typeof(StepPreviews), typeof(UnpreviewedSteps)];
        Assert.All(entry.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)), m =>
            Assert.All(m.GetParameters(), p => Assert.True(p.ParameterType == typeof(string) || p.ParameterType == typeof(PreviewRequest) || p.ParameterType == typeof(CancellationToken))));
    }

    [Fact]
    public void The_scan_sees_effects_where_there_are_some()
    {
        // Without this, the two tests above could pass because the scan is blind.
        var (_, program) = IlScan.Reach(IlScan.Methods(typeof(RunProgramSubAction)));
        Assert.Contains(program, m => m.DeclaringType == typeof(System.Diagnostics.Process));
        var (text, _) = IlScan.Reach([typeof(VariableResolver).GetMethod("Resolve", [typeof(string), typeof(IReadOnlyDictionary<string, object>),
            typeof(Func<string, string>), typeof(Cuebot.Core.Variables.TextEnvironment)])!]);
        Assert.Contains(text, m => m.DeclaringType == typeof(AppLog));
        var (run, files) = IlScan.Reach(IlScan.Methods(typeof(WriteFileSubAction)));
        Assert.Contains(run, m => m.Name == "ExecuteAsync");
        Assert.Contains(files, m => m.DeclaringType!.Namespace == "System.IO");
        Assert.Contains(files, m => !IsPlain(m));
    }

    [Fact]
    public void Previews_read_their_settings_the_way_the_real_steps_declare_them()
    {
        var registry = _host.Get<Registry>();
        foreach (var id in StepPreviews.TypeIds)
        {
            var handler = registry.GetSubAction(id);
            Assert.True(handler is not null, $"{id} is not a step");
            var real = handler.Parameters.ToDictionary(p => p.Key);
            foreach (var s in StepPreviews.Settings(id))
            {
                Assert.True(real.TryGetValue(s.Key, out var d), $"{id} has no setting '{s.Key}'");
                Assert.True(d.DefaultValue == s.Default, $"{id}.{s.Key} starts with '{d.DefaultValue}', its preview with '{s.Default}'");
                Assert.True(s.OpenList ? d.Kind == ParameterKind.Choice : d.Choices.SequenceEqual(s.Choices), $"{id}.{s.Key} offers {string.Join("/", d.Choices)}");
                Assert.True(d.ResolveVariables != s.Raw && d.Kind != ParameterKind.Code, $"{id}.{s.Key} is not filled in by the engine");
            }
            Assert.True(real.Count == StepPreviews.Settings(id).Count, $"{id}: its preview misses a setting");
        }
    }

    /// <summary>Steps listed as leaving the variables alone really have no code that could change them, stop the action or pick a branch.</summary>
    [Fact]
    public void Inert_steps_never_touch_the_run()
    {
        var registry = _host.Get<Registry>();
        var inert = registry.SubActions.Where(h => WhyNotInert(h) is null).Select(h => h.TypeId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var id in UnpreviewedSteps.Inert)
        {
            var handler = registry.GetSubAction(id);
            Assert.True(handler is not null, $"{id} is not a step");
            Assert.True(inert.Contains(id), $"{id} is listed as inert, but {WhyNotInert(handler)}");
            Assert.DoesNotContain(id, StepPreviews.TypeIds);
        }
        // The same for planned effects, except those that declare what they fill.
        string[] fills = ["wheel.spin", "wheel.get", "wheel.cancelPending", "wheel.resetOdds", "overlays.layer", "overlays.showOnce", "chatGame.cancel", "chatGame.close", "chatGame.status", "viewerQueue.clear", "viewerQueue.open", "chat.send", "twitch.sendMessage", "kick.sendMessage", "kick.replyToMessage", "obs.randomSceneSource", "obs.randomGroupSource", "obs.setSourceOrder",
            "obs.addSceneItem", "obs.duplicateSceneItem", "obs.setRandomFilterState"];
        foreach (var id in StepPreviews.EffectTypeIds.Except(fills))
            Assert.True(inert.Contains(id), $"{id} is previewed as if it changed no variable, but {WhyNotInert(registry.GetSubAction(id)!)}");

        Assert.NotNull(WhyNotInert(registry.GetSubAction("core.setArgument")!));
        Assert.NotNull(WhyNotInert(registry.GetSubAction("core.stop")!));
        Assert.NotNull(WhyNotInert(registry.GetSubAction("core.setGlobal")!));
        Assert.NotNull(WhyNotInert(registry.GetSubAction("core.runAction")!));
        Assert.NotNull(WhyNotInert(registry.GetSubAction("code.csharp")!));
        Assert.NotNull(WhyNotInert(registry.GetSubAction("twitch.clearChat")!));
        Assert.NotNull(WhyNotInert(registry.GetSubAction("obs.getCurrentScene")!));
    }

    /// <summary>What a step may use of its run: these only read, or write to the log and the run history (NoteStep).</summary>
    private static readonly HashSet<string> RunMembers = ["get_Action", "get_Log", "get_Depth", "get_RunId", "NoteStep"];
    private static readonly Type[] CanChangeVariables = [typeof(GlobalVariables), typeof(ActionEngine), typeof(EventBus), typeof(ActionRunContext), typeof(IServiceProvider)];

    private static string? WhyNotInert(ISubActionHandler handler)
    {
        if (handler is IFlowContainerHandler or IDynamicBranchesProvider || handler.Branches.Count > 0) return "it has branches";
        var methods = new HashSet<MethodBase>();
        for (var t = handler.GetType(); t is not null && IlScan.IsOurs(t.Assembly); t = t.BaseType)
            foreach (var m in IlScan.Methods(t)) methods.Add(m);
        if (AddDelegates(handler, methods, 0, new HashSet<object>(ReferenceEqualityComparer.Instance)) is { } held) return held;

        foreach (var method in methods)
        {
            foreach (var (_, member) in IlScan.References(method))
            {
                if (member is MethodBase called && called.DeclaringType == typeof(ActionRunContext) && !RunMembers.Contains(called.Name))
                    return $"{method.Name} uses the run's {called.Name}";
                if (member is MethodBase result && (result.DeclaringType == typeof(SubActionResult) && result.Name is not "get_Next"))
                    return $"{method.Name} uses SubActionResult.{result.Name}";
                // Handing the run on to other code ends what can be seen here.
                if (member is MethodBase passed && !typeof(Delegate).IsAssignableFrom(passed.DeclaringType)
                    && passed.GetParameters().Any(p => p.ParameterType == typeof(ActionRunContext) || p.ParameterType == typeof(FlowStep))
                    && !methods.Any(m => m.MetadataToken == passed.MetadataToken && m.Module == passed.Module))
                    return $"{method.Name} hands the run to {passed.DeclaringType?.Name}.{passed.Name}";
            }
        }
        return null;
    }

    /// <summary>Adds the code behind the delegates a handler (or the record that describes it) holds; says what it holds that rules it out.</summary>
    private static string? AddDelegates(object holder, HashSet<MethodBase> methods, int depth, HashSet<object> seen)
    {
        if (depth > 3 || !seen.Add(holder)) return null;
        for (var t = holder.GetType(); t is not null && IlScan.IsOurs(t.Assembly); t = t.BaseType)
        {
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var types = field.FieldType.IsGenericType ? field.FieldType.GetGenericArguments().Append(field.FieldType) : [field.FieldType];
                var isDelegate = typeof(Delegate).IsAssignableFrom(field.FieldType);
                if (!isDelegate && types.Any(CanChangeVariables.Contains)) return $"it holds {field.FieldType.Name}";
                switch (field.GetValue(holder))
                {
                    case Delegate d when d.Method.GetParameters().Any(p => p.ParameterType == typeof(ActionRunContext)):
                        methods.Add(d.Method);
                        if (d.Method.GetCustomAttribute<StateMachineAttribute>() is { } machine)
                            foreach (var m in IlScan.Methods(machine.StateMachineType)) methods.Add(m);
                        if (d.Target is { } target && target.GetType().IsDefined(typeof(CompilerGeneratedAttribute), false)
                            && AddDelegates(target, methods, depth + 1, seen) is { } captured) return captured;
                        break;
                    case { } value when value.GetType().Name.EndsWith("Spec", StringComparison.Ordinal) || value.GetType().IsDefined(typeof(CompilerGeneratedAttribute), false):
                        if (AddDelegates(value, methods, depth + 1, seen) is { } inner) return inner;
                        break;
                }
            }
        }
        return null;
    }
}
