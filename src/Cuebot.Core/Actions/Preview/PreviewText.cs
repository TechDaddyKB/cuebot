using System.Globalization;
using System.Text;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Actions.Preview;

/// <summary>A resolved text; <see cref="Unavailable"/> says why when a part of it is, and <see cref="Display"/> marks that part.</summary>
internal readonly record struct PreviewString(string Display, string? Unavailable)
{
    public bool Known => Unavailable is null;
}

/// <summary>
/// Fills in text the way <see cref="VariableResolver"/> does (same parser, formats and functions), from a
/// <see cref="PreviewScope"/>. What is random or not known becomes a marked gap; problems are never logged.
/// </summary>
internal sealed class PreviewText(PreviewRequest request, SortedSet<string> globalsRead)
{
    private const string IsRandom = "random";

    public PreviewString Resolve(string template, PreviewScope scope)
    {
        if (string.IsNullOrEmpty(template) || !VariableResolver.HasMarkers(template)) return new PreviewString(template ?? "", null);
        // Parse, not Get: the cache belongs to real runs.
        var parsed = TextTemplate.Parse(template);
        return parsed.Literal is { } literal ? new PreviewString(literal, null) : Render(parsed.Nodes, scope);
    }

    /// <summary>The text of an imported action: its old codes are gaps, since most of them ask a platform or a store.</summary>
    public PreviewString ResolveSource(string template, PreviewScope scope)
    {
        if (string.IsNullOrEmpty(template)) return new PreviewString("", null);
        if (template.Length > PreviewLimits.Text) return Gap("text", "too long to preview");
        var text = new StringBuilder();
        string? unavailable = null;
        foreach (var piece in SourceTextPieces.Pieces(template))
        {
            var part = piece.Kind switch
            {
                SourceTextPiece.Native => Resolve(piece.Text, scope),
                SourceTextPiece.Code => Gap(piece.Text, "an old code that only a run can fill in"),
                _ => new PreviewString(piece.Text, null),
            };
            unavailable ??= part.Unavailable;
            text.Append(part.Display);
            if (text.Length > PreviewLimits.Text) return Gap("text", "too long to preview");
        }
        return new PreviewString(text.ToString(), unavailable);
    }

    private PreviewString Render(TemplateNode[] nodes, PreviewScope scope)
    {
        var text = new StringBuilder();
        string? unavailable = null;
        foreach (var node in nodes)
        {
            var part = node switch
            {
                LiteralNode literal => new PreviewString(literal.Text, null),
                VariableNode v => Variable(v, scope),
                FunctionNode f => Function(f, scope),
                _ => new PreviewString("", "not known"),
            };
            unavailable ??= part.Unavailable;
            text.Append(part.Display);
            if (text.Length > PreviewLimits.Text) return Gap("text", "too long to preview");
        }
        return new PreviewString(text.ToString(), unavailable);
    }

    private static PreviewString Gap(string what, string why) => new($"[{what}: {why}]", why);

    private PreviewString Variable(VariableNode node, PreviewScope scope)
    {
        if (Find(node.Global, node.Name, node.Format, scope, out var format) is not { } value) return new PreviewString(node.Raw, null);
        if (!value.Known) return Gap(node.Raw, value.Unavailable!);
        var culture = request.Culture;
        if (node.Culture is { } name)
        {
            try
            {
                culture = CultureInfo.GetCultureInfo(name, predefinedOnly: true);
            }
            catch (CultureNotFoundException)
            {
                return new PreviewString(node.Raw, null);
            }
        }
        if (format is not null && IsHuge(format)) return Gap(node.Raw, "too long to preview");
        return ValueFormatter.TryFormat(value.Value, format, culture, out var text) ? new PreviewString(text, null) : new PreviewString(node.Raw, null);
    }

    /// <summary>A format such as N999999999 makes a text of that length.</summary>
    private static bool IsHuge(string format)
    {
        var digits = 0;
        foreach (var c in format)
        {
            digits = char.IsAsciiDigit(c) ? digits + 1 : 0;
            if (digits > 3) return true;
        }
        return format.Length > 100;
    }

    /// <summary>The variable's value, null when there is none (the text then stays as written).</summary>
    private PreviewValue? Find(bool global, string name, string? format, PreviewScope scope, out string? apply)
    {
        apply = format;
        if (global) return FindGlobal(name, scope) is { } g ? g.Known ? PreviewValue.Of(VariableResolver.Format(g.Value)) : g : null;
        if (scope.Arg(name) is { } arg) return arg;
        switch (name.ToLowerInvariant())
        {
            case "guid" or "randomdecimal":
                return PreviewValue.Not(IsRandom);
            case "random":
                long min = 1, max = 100;
                if (format is not null && !BuiltInVariables.TryParseRange(format, out min, out max)) return null;
                return PreviewValue.Not(string.Create(CultureInfo.InvariantCulture, $"one of {min} to {max}"));
        }
        return BuiltInVariables.TryGet(name, ref apply, request.Now, NoRandom.Instance, out var value) ? PreviewValue.Of(value) : null;
    }

    /// <summary>A global as it was when the preview started, unless a step before may have changed it.</summary>
    public PreviewValue? FindGlobal(string name, PreviewScope scope)
    {
        if (scope.Global(name) is { } changed) return changed;
        if (!request.Globals.TryGetValue(name, out var value)) return null;
        globalsRead.Add(name);
        return PreviewValue.From(value);
    }

    private PreviewString Function(FunctionNode node, PreviewScope scope)
    {
        var values = new string[node.Args.Length];
        string? unavailable = null;
        for (var i = 0; i < values.Length; i++)
        {
            var part = Render(node.Args[i], scope);
            unavailable ??= part.Unavailable;
            values[i] = part.Display;
        }
        var function = node.Function;
        var written = $"${function.Name}({string.Join(",", values)})$";
        if (unavailable is not null) return new PreviewString(written, unavailable);
        try
        {
            TextFunctions.CheckCount(function, values.Length);
            switch (function.Name)
            {
                case "math":
                    return new PreviewString(TextFunctions.EvaluateMath(values[0], NoRandom.Instance), null);
                case "pick":
                    return values.Distinct(StringComparer.Ordinal).Count() == 1 ? new PreviewString(values[0], null)
                        : new PreviewString($"[one of: {string.Join(" / ", values)}]", IsRandom);
                case "parse":
                    return Parse(values[0], written, scope);
                case "replace" when values[1].Length > 0 && (long)(values[0].Length / values[1].Length + 1) * values[2].Length > PreviewLimits.Text:
                    return Gap("$replace$", "too long to preview");
                default:
                    var text = TextFunctions.Pure(function.Name, values);
                    return text.Length > PreviewLimits.Text ? Gap($"${function.Name}$", "too long to preview") : new PreviewString(text, null);
            }
        }
        catch (TextFunctionException)
        {
            return new PreviewString(written, null);   // a run leaves it in the text, too
        }
        catch (NoRandom.UsedException)
        {
            return Gap(written, IsRandom);
        }
    }

    private PreviewString Parse(string text, string written, PreviewScope scope)
    {
        var (sigil, name, format) = TextFunctions.ParseName(text);
        foreach (var global in new[] { false, true })
        {
            if (sigil == (global ? '%' : '~')) continue;
            if (Find(global, name, format, scope, out var apply) is not { } value) continue;
            if (!value.Known) return Gap(written, value.Unavailable!);
            if (apply is not null && IsHuge(apply)) return Gap(written, "too long to preview");
            if (ValueFormatter.TryFormat(value.Value, apply, request.Culture, out var result)) return new PreviewString(result, null);
        }
        return new PreviewString(written, null);
    }

    /// <summary>Randomness has no answer in a preview: whoever asks for it gets "unavailable".</summary>
    private sealed class NoRandom : Random
    {
        public static readonly NoRandom Instance = new();

        public sealed class UsedException : Exception;

        public override int Next() => throw new UsedException();
        public override int Next(int maxValue) => throw new UsedException();
        public override int Next(int minValue, int maxValue) => throw new UsedException();
        public override long NextInt64() => throw new UsedException();
        public override long NextInt64(long maxValue) => throw new UsedException();
        public override long NextInt64(long minValue, long maxValue) => throw new UsedException();
        public override double NextDouble() => throw new UsedException();
        public override float NextSingle() => throw new UsedException();
        public override void NextBytes(byte[] buffer) => throw new UsedException();
        public override void NextBytes(Span<byte> buffer) => throw new UsedException();
        protected override double Sample() => throw new UsedException();
    }
}
