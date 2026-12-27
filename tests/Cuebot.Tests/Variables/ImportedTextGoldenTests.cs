using Cuebot.Core.Actions;
using Cuebot.Core.Variables;

namespace Cuebot.Tests.Variables;

/// <summary>
/// Pins how the text of imported steps is read today: %arguments%, ~globals~ and $functions()$. Values put in are never
/// read a second time.
/// </summary>
public sealed class ImportedTextGoldenTests
{
    private static readonly Dictionary<string, object?> Args = new(StringComparer.OrdinalIgnoreCase)
    {
        ["user"] = "Alice", ["rawInput"] = "%user% $upper(x)$ ~secret~", ["n"] = 2, ["flag"] = true, ["price"] = 1.5,
        ["line2"] = "second", ["i"] = "2", ["match[1]"] = "m", ["empty"] = "",
    };

    private static string? Global(string name) => name == "secret" ? "%user%" : null;

    [Theory]
    [InlineData("Hi %user%!", "Hi Alice!")]
    [InlineData("%USER%", "Alice")]
    [InlineData("%nobody% 50% 100%", "%nobody% 50% 100%")]
    [InlineData("~secret~ ~nothing~", "%user% ~nothing~")]
    [InlineData("%rawInput%", "%user% $upper(x)$ ~secret~")]
    [InlineData("$upper(%rawInput%)$", "%USER% $UPPER(X)$ ~SECRET~")]
    [InlineData("%n% %flag% %price% %price:N2% %match[1]%", "2 true 1.5 1.50 m")]
    [InlineData("$upper(%user%)$ $lower(%user%)$ $length(%user%)$", "ALICE alice 5")]
    [InlineData("$trim(  a  )$|$urlencode(a b&c)$", "a|a%20b%26c")]
    [InlineData("$replace(%user%,li,LI)$ $substring(%user%,1,3)$ $substring(%user%,-2)$", "ALIce lic ce")]
    [InlineData("$math(%n% * 3 + 1)$", "7")]
    [InlineData("$parse(line%i%)$", "second")]
    [InlineData("$parse(rawInput)$", "%user% $upper(x)$ ~secret~")]
    [InlineData("$upper($lower(%user%)$)$", "ALICE")]
    [InlineData("$pick(only)$", "only")]
    [InlineData("\\$upper(%user%)$", "$upper(Alice)$")]
    [InlineData("$unknown(%user%)$", "$unknown(Alice)$")]
    [InlineData("$math(nonsense +)$", "$math(nonsense +)$")]
    // The "does not exist" test of an imported If: equal exactly when there is no such argument.
    [InlineData("$parse(nobody)$", "$parse(nobody)$")]
    [InlineData("\\$parse(nobody)$", "$parse(nobody)$")]
    [InlineData("$parse(empty)$", "")]
    public void Text_resolves_as_before(string template, string expected) =>
        Assert.Equal(expected, VariableResolver.Resolve(template, Args, Global));
}
