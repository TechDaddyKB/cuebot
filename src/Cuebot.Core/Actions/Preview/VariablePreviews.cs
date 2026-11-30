using System.Globalization;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Actions.Preview;

/// <summary>Steps that set the run's own variables, on the preview's copy of them. Reading a global uses the snapshot.</summary>
internal static class VariablePreviews
{
    public static IReadOnlyList<IStepPreview> All { get; } =
        [new SetVariablePreview(), new GetGlobalPreview(), new RandomNumberPreview(), new PickColorPreview(), new SplitTextPreview()];

    internal static string RequireName(string name, string what)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) throw new PreviewFailException($"{what} is empty");
        if (!VariableNames.IsValid(trimmed)) throw new PreviewFailException($"{what} '{trimmed}' contains spaces");
        return trimmed;
    }
}

internal sealed class SetVariablePreview : IStepPreview
{
    public string TypeId => "core.setArgument";
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("name"), new("value"), new("autoType", "false")];

    public PreviewFlow Preview(PreviewCall call)
    {
        var name = VariablePreviews.RequireName(call.Known("name"), "Argument name");
        var value = call.Text("value");
        call.Say($"%{name}% = {FlowPreviews.Quote(value)}");
        call.Scope.Set(name, !value.Known ? PreviewValue.Not(value.Unavailable!)
            : PreviewValue.Of(call.KnownBool("autoType") ? VariableValues.AutoType(value.Display) : value.Display));
        return PreviewFlow.Done(call.Scope);
    }
}

internal sealed class GetGlobalPreview : IStepPreview
{
    public string TypeId => "core.getGlobal";
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("name"), new("destination"), new("defaultValue"), new("autoType", "true")];

    public PreviewFlow Preview(PreviewCall call)
    {
        var name = VariablePreviews.RequireName(call.Known("name"), "Variable name");
        var destination = call.Known("destination").Trim().Length > 0 ? VariablePreviews.RequireName(call.Known("destination"), "Argument name") : name;
        var autoType = call.KnownBool("autoType", true);
        if (call.Global(name) is { } value)
        {
            if (value is { Known: true, Value: string text } && autoType) value = PreviewValue.Of(VariableValues.AutoType(text));
            call.Scope.Set(destination, value);
            call.Say(value.Known ? $"%{destination}% = {FlowPreviews.Quote(VariableResolver.Format(value.Value))}" : $"%{destination}% = [~{name}~: {value.Unavailable}]");
            if (value.Known) call.Note("The global variable as it is now");
            return PreviewFlow.Done(call.Scope);
        }
        var fallback = call.Text("defaultValue");
        if (!fallback.Known) call.Scope.Set(destination, PreviewValue.Not(fallback.Unavailable!));
        else if (fallback.Display.Length > 0) call.Scope.Set(destination, PreviewValue.Of(autoType ? VariableValues.AutoType(fallback.Display) : fallback.Display));
        call.Say(fallback.Display.Length > 0 ? $"%{destination}% = {FlowPreviews.Quote(fallback)}" : "");
        call.Note($"There is no global variable '{name}' now");
        return PreviewFlow.Done(call.Scope);
    }
}

internal sealed class RandomNumberPreview : IStepPreview
{
    public string TypeId => "core.randomNumber";
    public IReadOnlyList<PreviewSetting> Settings { get; } =
        [new("type", RandomNumberSubAction.Between, RandomNumberSubAction.Between, RandomNumberSubAction.NextFloat), new("name", "random"), new("min", "1"), new("max", "100")];

    public PreviewFlow Preview(PreviewCall call)
    {
        call.Note("Random, so no number is picked.");
        if (string.Equals(call.Known("type").Trim(), RandomNumberSubAction.NextFloat, StringComparison.OrdinalIgnoreCase))
        {
            call.Scope.Set("randomFloat", PreviewValue.Not("random"));
            call.Scope.Set("randomPercent", PreviewValue.Not("random"));
            call.Say("%randomFloat% = one of 0 to 1");
            return PreviewFlow.Done(call.Scope);
        }
        var name = call.Known("name").Trim() is { Length: > 0 } given ? given : "random";
        var (min, max) = (call.Text("min"), call.Text("max"));
        if (!min.Known || !max.Known)
        {
            call.Say($"%{name}% = a random number");
            call.Scope.Set(name, PreviewValue.Not("random"));
            return PreviewFlow.Done(call.Scope);
        }
        var low = Number(min.Display, 1);
        var high = Math.Max(low, Number(max.Display, 100));
        call.Say($"%{name}% = one of {low} to {high}");
        call.Scope.Set(name, low == high ? PreviewValue.Of(low) : PreviewValue.Not($"one of {low} to {high}"));
        return PreviewFlow.Done(call.Scope);
    }

    private static int Number(string text, int fallback) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;
}

internal sealed class PickColorPreview : IStepPreview
{
    public string TypeId => "core.pickColor";
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("color", "#FF9146FF"), new("name", "color")];

    public PreviewFlow Preview(PreviewCall call)
    {
        var color = call.Known("color");
        var name = call.Known("name").Trim().Trim('%');
        if (name.Length == 0) name = "color";
        if (!PickColorSubAction.TryParse(color, out var a, out var r, out var g, out var b)) throw new PreviewFailException($"'{color}' is not a colour (use #RRGGBB)");
        call.Scope.Set(name + ".color.a", PreviewValue.Of((int)a));
        call.Scope.Set(name + ".color.r", PreviewValue.Of((int)r));
        call.Scope.Set(name + ".color.g", PreviewValue.Of((int)g));
        call.Scope.Set(name + ".color.b", PreviewValue.Of((int)b));
        call.Scope.Set(name + ".html", PreviewValue.Of($"#{r:X2}{g:X2}{b:X2}"));
        call.Scope.Set(name + ".htmlalpha", PreviewValue.Of($"#{a:X2}{r:X2}{g:X2}{b:X2}"));
        call.Scope.Set(name + ".obs", PreviewValue.Of((long)(((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r)));
        call.Say($"%{name}.html% = \"#{r:X2}{g:X2}{b:X2}\"");
        return PreviewFlow.Done(call.Scope);
    }
}

internal sealed class SplitTextPreview : IStepPreview
{
    private const int MaxWords = 500;

    public string TypeId => "core.getInput";
    public IReadOnlyList<PreviewSetting> Settings { get; } = [new("input", "%rawInput%"), new("separator")];

    public PreviewFlow Preview(PreviewCall call)
    {
        var text = call.Known("input");
        if (text == "%rawInput%") text = "";
        var separator = call.Known("separator");
        var parts = string.IsNullOrEmpty(separator)
            ? text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            : text.Split(separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > MaxWords) throw new PreviewUnavailableException($"more than {MaxWords} parts");
        var sure = true;
        for (var i = parts.Length; i - parts.Length < MaxWords && call.Scope.Arg($"input{i}") is { } old; i++)
        {
            // The real step stops at the first one that is missing; behind one that may be missing, nothing is sure.
            if (sure) call.Scope.Remove($"input{i}");
            else call.Scope.Set($"input{i}", PreviewValue.Not("may have been removed"));
            sure &= old.Known;
        }
        for (var i = 0; i < parts.Length; i++) call.Scope.Set($"input{i}", PreviewValue.Of(parts[i]));
        call.Scope.Set("inputCount", PreviewValue.Of(parts.Length));
        call.Say(parts.Length == 0 ? "No parts" : string.Join(", ", parts.Take(10).Select((p, i) => $"%input{i}% = {FlowPreviews.Quote(p)}")) + (parts.Length > 10 ? ", ..." : ""));
        return PreviewFlow.Done(call.Scope);
    }
}
