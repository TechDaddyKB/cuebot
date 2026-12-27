using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Engine;

public class ConditionModeTests
{
    [Theory]
    [InlineData("1", "between", "1..10", true)]
    [InlineData("10", "between", "1..10", true)]
    [InlineData("10.5", "between", "1..10", false)]
    [InlineData("-3", "between", "-5..-1", true)]
    [InlineData("0", "not between", "1..10", true)]
    [InlineData("5", "not between", "1..10", false)]
    [InlineData("abc", "between", "1..10", false)]
    [InlineData("abc", "not between", "1..10", false)]
    [InlineData("Red", "is one of", "green | red", true)]
    [InlineData("2.0", "is one of", "1|2", true)]
    [InlineData("re", "is one of", "green|red", false)]
    [InlineData("re", "is not one of", "green|red", true)]
    [InlineData("x", "is one of", "", false)]
    [InlineData("I love cats", "contains any", "dog|cat", true)]
    [InlineData("I love cats", "contains any", "dog||", false)]
    public void New_operators(string left, string op, string right, bool expected) =>
        Assert.Equal(expected, Conditions.Evaluate(left, op, right));

    [Theory]
    [InlineData("10")]
    [InlineData("a..b")]
    [InlineData("..5")]
    public void A_bad_range_is_an_error(string range) =>
        Assert.Throws<ArgumentException>(() => Conditions.Evaluate("3", "between", range));

    private static async Task<bool> Check(Dictionary<string, string> parameters)
    {
        var result = await SubActionHarness.RunAsync(new IfSubAction(), parameters);
        Assert.True(result.Success);
        return result.Branch == IfSubAction.True;
    }

    [Theory]
    [InlineData("None", "x", "y", true)]
    [InlineData("None", "a", "y", false)]
    [InlineData("Exactly one", "a", "y", true)]
    [InlineData("Exactly one", "x", "a", true)]
    [InlineData("Exactly one", "a", "a", false)]
    [InlineData("Exactly one", "x", "y", false)]
    public async Task Combine_modes(string combine, string first, string second, bool expected) =>
        Assert.Equal(expected, await Check(new()
        {
            ["left"] = first, ["operator"] = "equals", ["right"] = "a", ["combine"] = combine,
            ["left2"] = second, ["operator2"] = "equals", ["right2"] = "a",
        }));

    [Theory]
    [InlineData("equals", "Hello", "hello")]
    [InlineData("contains", "Hello", "hell")]
    [InlineData("matches regex", "Hello", "^hello$")]
    [InlineData("is one of", "Hello", "hello|bye")]
    public async Task Capital_letters_matter_only_when_asked(string op, string left, string right)
    {
        var parameters = new Dictionary<string, string> { ["left"] = left, ["operator"] = op, ["right"] = right };
        Assert.True(await Check(parameters));
        parameters["caseSensitive"] = "true";
        Assert.False(await Check(parameters));
    }

    [Fact]
    public void Decimal_ranges_and_empty_lists_are_independent_of_the_current_culture()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
            Assert.True(Conditions.Evaluate("1.5", "between", "1.4..1.6"));
            Assert.False(Conditions.Evaluate("1,5", "between", "1.4..1.6"));
            Assert.False(Conditions.Evaluate("", "contains any", " | | "));
            Assert.True(Conditions.Evaluate("", "is not one of", " | | "));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }
}
