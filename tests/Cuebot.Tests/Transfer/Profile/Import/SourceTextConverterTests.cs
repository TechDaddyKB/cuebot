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
    [InlineData("$userroles $usersubdate $oops", "$userroles $usersubdate $oops", false, "userroles usersubdate oops")]
    [InlineData("$userid $usertitle $targetusernotes", "$userid $usertitle $targetusernotes", true, "targetusernotes")]
    [InlineData("$arg3:2text $unicode65536", "$arg3:2text $unicode65536", false, "arg3:2text unicode65536")]
    [InlineData("%user% ~secret~ $math(2)$", @"\%user% \~secret~ \$math(2)$", true, "")]
    // Nothing here could be read as a Cuebot variable, so it stays exactly as the streamer wrote it.
    [InlineData("50% off, 100%! $5 $1,000 ~5 min~ish", "50% off, 100%! $5 $1,000 ~5 min~ish", false, "")]
    [InlineData("100%$username%", "100%%userName%%", false, "")]
    [InlineData("$username is 5% better, 10% more", "%userName% is 5% better, 10% more", false, "")]
    [InlineData("https://a.example/?q=a%20b&u=$username#~x", "https://a.example/?q=a%20b&u=%userName%#~x", false, "")]
    [InlineData("{\"a\": \"$username\", \"b\": \"^\\d+(\\.\\d{2})?$\"}", "{\"a\": \"%userName%\", \"b\": \"^\\d+(\\.\\d{2})?$\"}", false, "")]
    // These could, alone or together with the variable written next to them.
    [InlineData("a%20b%20c", @"a\%20b%20c", true, "")]
    [InlineData("5%x$username", @"5\%x%userName%", true, "")]
    [InlineData("%a:b $username", @"\%a:b %userName%", true, "")]
    [InlineData(@"C:\\x \$5", @"C:\\\x \\$5", true, "")]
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

    [Theory]
    [InlineData("50% off, 100%! $5 $1,000 ~5 min~ish")]
    [InlineData("https://a.example/a%20b%20c?x=%7Bid%7D&y=~me~")]
    [InlineData("^\\$?\\d+%(\\.\\d{2})?$ [a-z]+$ \\\\server\\~tmp~ \\% \\~ \\\\")]
    [InlineData("{\"price\": \"$5\", \"rate\": \"%rate%\", \"n\": [1, 2]}")]
    [InlineData("if (a % b == 0 && c % d) { return `${x}`; } // ~~x~~ $upper(x)$ $parse(user)$ %user% %date% %5%5% %%user%%")]
    [InlineData("%user:N0% %user\r\n% 5%🎉% ~é~ %é% %a.b[1]%")]
    public async Task Text_without_codes_comes_out_as_it_went_in(string text)
    {
        using var bench = new SourceTextBench();
        bench.Globals.Set("secret", "never", false);
        foreach (var name in (string[])["secret", "me", "x", "tmp"]) bench.Globals.Set(name, "never", false);
        foreach (var name in (string[])["é", "a.b[1]", "5", "20b", "rate"]) bench.Args[name] = "never";
        foreach (var around in (string[])["", "$username"])
        {
            var result = new SourceTextConverter().Convert(around + text + around);
            var name = around.Length > 0 ? "ada" : "";
            // Another text of the same action may be the one that needs the old codes.
            foreach (var marked in result.NeedsResolver ? (bool?[])[true] : [null, true])
                Assert.Equal(name + text + name, await bench.Text(result.Text, marked));
        }
    }

    [Theory]
    [InlineData("$usernames", "adas")]
    [InlineData("$username1", "ada1")]
    [InlineData("$username_x", "ada_x")]
    [InlineData("$username,$username.", "ada,ada.")]
    [InlineData("($username)'s \"$username\"", "(ada)'s \"ada\"")]
    [InlineData("$username\r\n$username\n", "ada\r\nada\n")]
    [InlineData("🎉$username🎉", "🎉ada🎉")]
    [InlineData("$usernameé", "adaé")]
    [InlineData("$username$username", "adaada")]
    [InlineData("$$$username", "$$ada")]
    [InlineData("$USERNAME-$UserName", "ada-ada")]
    [InlineData("$dateyear5 $dateyearé$dateyear🎉", "20265 2026é2026🎉")]
    [InlineData("$targetusernames/$arg1textual", "adas/hiual")]
    [InlineData("$user name", "$user name")]
    public async Task Codes_end_where_the_name_ends(string text, string expected)
    {
        using var bench = new SourceTextBench();
        bench.Args["targetUserName"] = "ada";
        bench.Args["input0"] = "hi";
        var result = new SourceTextConverter().Convert(text);
        Assert.Equal(expected, await bench.Text(result.Text, result.NeedsResolver ? true : null));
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
