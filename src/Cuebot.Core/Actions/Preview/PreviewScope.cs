namespace Cuebot.Core.Actions.Preview;

/// <summary>A variable's value in a preview: known, or unavailable and why.</summary>
internal readonly record struct PreviewValue(object? Value, string? Unavailable)
{
    public bool Known => Unavailable is null;

    public static PreviewValue Of(object? value) => new(value, null);
    public static PreviewValue Not(string why) => new(null, why);

    /// <summary>A value from outside: only plain values, so showing one never runs someone's code.</summary>
    public static PreviewValue From(object? value) => value switch
    {
        string { Length: > PreviewLimits.Text } => Not("too long to preview"),
        null or string or bool or int or long or double or decimal or float or short or byte or sbyte or ushort or uint or ulong
            or DateTime or DateTimeOffset or TimeSpan or Guid => Of(value),
        _ => Not("not a plain value"),
    };
}

/// <summary>
/// The variables at one point of a preview, separate from every real run. What a step that is not previewed may have
/// changed is unavailable; nothing is guessed.
/// </summary>
internal sealed class PreviewScope
{
    private readonly Dictionary<string, PreviewValue> _args;
    private readonly Dictionary<string, PreviewValue> _globals;
    private string? _otherArgs;
    private string? _otherGlobals;

    public PreviewScope() : this(new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase))
    {
    }

    private PreviewScope(Dictionary<string, PreviewValue> args, Dictionary<string, PreviewValue> globals)
    {
        _args = args;
        _globals = globals;
    }

    public PreviewScope Clone() =>
        new(new Dictionary<string, PreviewValue>(_args, StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, PreviewValue>(_globals, StringComparer.OrdinalIgnoreCase))
        {
            _otherArgs = _otherArgs, _otherGlobals = _otherGlobals,
        };

    /// <summary>Null when the variable does not exist.</summary>
    public PreviewValue? Arg(string name) =>
        _args.TryGetValue(name, out var v) ? v : _otherArgs is { } why ? PreviewValue.Not(why) : null;

    /// <summary>What is known about a global other than its value when the preview started; null when nothing changed it.</summary>
    public PreviewValue? Global(string name) =>
        _globals.TryGetValue(name, out var v) ? v : _otherGlobals is { } why ? PreviewValue.Not(why) : null;

    public void Set(string name, PreviewValue value)
    {
        if (_args.Count >= PreviewLimits.Variables && !_args.ContainsKey(name)) throw new PreviewLimitException("it uses too many variables");
        _args[name] = value;
    }

    public void Remove(string name) => _args.Remove(name);

    public void LoseArgs(string why)
    {
        _args.Clear();
        _otherArgs = why;
    }

    public void LoseGlobal(string name, string why) => _globals[name] = PreviewValue.Not(why);

    public void LoseGlobals(string why)
    {
        _globals.Clear();
        _otherGlobals = why;
    }

    /// <summary>What is true after either of two ways to get here.</summary>
    public static PreviewScope Merge(PreviewScope a, PreviewScope b, string why)
    {
        var merged = new PreviewScope { _otherArgs = a._otherArgs ?? b._otherArgs, _otherGlobals = a._otherGlobals ?? b._otherGlobals };
        Merge(a._args, b._args, merged._args, why);
        foreach (var name in a._globals.Keys) merged._globals[name] = a._globals[name];
        foreach (var name in b._globals.Keys) merged._globals.TryAdd(name, b._globals[name]);
        return merged;
    }

    private static void Merge(Dictionary<string, PreviewValue> a, Dictionary<string, PreviewValue> b, Dictionary<string, PreviewValue> to, string why)
    {
        foreach (var (name, value) in a)
        {
            if (!b.TryGetValue(name, out var other)) to[name] = PreviewValue.Not(why);
            else to[name] = Same(value, other) ? value : PreviewValue.Not(value.Unavailable ?? other.Unavailable ?? why);
        }
        foreach (var name in b.Keys)
            if (!a.ContainsKey(name)) to[name] = PreviewValue.Not(why);
    }

    private static bool Same(PreviewValue a, PreviewValue b) => a.Known == b.Known && (!a.Known || Equals(a.Value, b.Value));

    /// <summary>Whether both know the same (the reasons may differ).</summary>
    public bool Matches(PreviewScope other) =>
        (_otherArgs is null) == (other._otherArgs is null) && (_otherGlobals is null) == (other._otherGlobals is null)
        && Same(_args, other._args) && Same(_globals, other._globals);

    private static bool Same(Dictionary<string, PreviewValue> a, Dictionary<string, PreviewValue> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var (name, value) in a)
            if (!b.TryGetValue(name, out var other) || !Same(value, other)) return false;
        return true;
    }

    /// <summary>Takes over what another scope no longer knows about globals.</summary>
    public void LoseGlobalsLike(PreviewScope other)
    {
        _otherGlobals ??= other._otherGlobals;
        foreach (var (name, value) in other._globals) _globals.TryAdd(name, value);
    }

    /// <summary>Applies what a lane changed compared with <paramref name="before"/>; as unavailable when <paramref name="lost"/> says why.</summary>
    public void TakeChanges(PreviewScope before, PreviewScope lane, string? lost)
    {
        if (lane._otherArgs is { } why && before._otherArgs is null)
        {
            LoseArgs(why);
        }
        foreach (var (name, value) in lane._args)
        {
            if (!before._args.TryGetValue(name, out var old) || !Same(old, value)) Set(name, lost is null ? value : PreviewValue.Not(lost));
        }
        foreach (var name in before._args.Keys)
        {
            if (lane._args.ContainsKey(name)) continue;
            if (lane._otherArgs is { } gone) Set(name, PreviewValue.Not(gone));
            else if (lost is null) Remove(name);
            else Set(name, PreviewValue.Not(lost));
        }
        LoseGlobalsLike(lane);
    }
}

/// <summary>A preview that would get too big stops here.</summary>
internal sealed class PreviewLimitException(string why) : Exception(why);

/// <summary>The step's settings make it fail (as the real step would say).</summary>
internal sealed class PreviewFailException(string why) : Exception(why);

/// <summary>A setting the step cannot be previewed without is unavailable.</summary>
internal sealed class PreviewUnavailableException(string why) : Exception(why);
