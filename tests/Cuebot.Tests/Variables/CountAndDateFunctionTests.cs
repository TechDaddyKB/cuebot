using Cuebot.Core.Actions;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Variables;

public class CountAndDateFunctionTests
{
    private static readonly Dictionary<string, object?> Args = new() { ["m"] = "a,b,A,banana" };

    private static string Resolve(string template) =>
        VariableResolver.Resolve(template, Args, _ => null,
            new TextEnvironment { Clock = new TestClock { Now = new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero) } });

    [Theory]
    [InlineData("$count(%m%,a)$", "4")]
    [InlineData("$count(aaaa,aa)$", "2")]
    [InlineData("$count(%m%,z)$", "0")]
    [InlineData("$urldecode(a%20b%26c)$", "a b&c")]
    [InlineData("$dateto(2026-03-01 13:30)$", "1 month, 1 day, 1 hour, 30 minutes")]
    [InlineData("$datefrom(2024-12-31 12:00)$", "1 year, 1 month")]
    [InlineData("$datefrom(2026-01-31 11:59:59)$", "1 second")]
    [InlineData("$dateto(2026-01-31 12:00)$", "0 seconds")]
    [InlineData("$dateto(2020-01-01)$", "$dateto(2020-01-01)$")]
    [InlineData("$datefrom(2030-01-01)$", "$datefrom(2030-01-01)$")]
    [InlineData("$datefrom(soon)$", "$datefrom(soon)$")]
    public void New_functions(string template, string expected) => Assert.Equal(expected, Resolve(template));
}
