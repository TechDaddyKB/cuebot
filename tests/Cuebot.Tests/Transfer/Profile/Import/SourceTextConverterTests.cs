using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class SourceTextConverterTests
{
    [Theory]
    [InlineData("$user", "$user", false, "user")]
    [InlineData("$usernamex/$UsErNaMe_says", "%userName%x/%userName%_says", false, "")]
    [InlineData("$$username $5", "$%userName% $5", false, "")]
    [InlineData("$dateyearx $targetusername $arg2:9text", "$dateyearx $targetusername $arg2:9text", true, "")]
    [InlineData("$userid $userhours $oops", "$userid $userhours $oops", false, "userid userhours oops")]
    [InlineData("$arg3:2text $unicode65536", "$arg3:2text $unicode65536", false, "arg3:2text unicode65536")]
    [InlineData("%user% ~secret~ $math(2)$", @"\%user\% \~secret\~ \$math(2)$", true, "")]
    public void Conversion(string source, string stored, bool resolver, string unknown)
    {
        var result = new SourceTextConverter().Convert(source);
        Assert.Equal(stored, result.Text);
        Assert.Equal(resolver, result.NeedsResolver);
        Assert.Equal(unknown, string.Join(' ', result.Unknown));
    }

    [Fact]
    public async Task Local_names_beat_longer_builtins_and_counters_have_a_display_form()
    {
        using var fixture = new SourceFixture();
        fixture.Json["Counters"] = new JsonObject { ["hits"] = new JsonObject { ["Name"] = "hits", ["Amount"] = 2 } };
        fixture.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "play" },
            new JsonArray(SourceFixture.Step("SpecialIdentifierActionModel", 1, new() { ["SpecialIdentifierName"] = "user" })));
        using var profile = await fixture.ReadAsync();
        var converter = new SourceTextConverter(profile, profile.Commands.Single());
        Assert.Equal("%user%name ~hits:#,0.##~ ~hits~", converter.Convert("$username $hitsdisplay $hits").Text);
    }

    [Fact]
    public void No_missing_code_is_rewritten_or_promised()
    {
        var converter = new SourceTextConverter();
        foreach (var missing in TextCodes.Missing)
        {
            var result = converter.Convert("$" + missing);
            Assert.Equal(missing, Assert.Single(result.Unknown));
        }
    }
}
