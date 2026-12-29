using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;

namespace Cuebot.UiTests;

/// <summary>
/// Somebody has to say for every step type whether an imported action needs a tick for it (TestData/step-approval.txt:
/// the type, then its kind, or "-" when approving the action as a whole is enough).
/// </summary>
public sealed class StepApprovalCoverageTests : IAsyncLifetime
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-approval-").FullName;
    private readonly AppHost _host;

    public StepApprovalCoverageTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, true);
    }

    private static Dictionary<string, string> Listed() =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "step-approval.txt"))
            .Where(line => line.Length > 0)
            .Select(line => line.Split(' '))
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal);

    private static string Kind(string type) => StepApproval.KindOf(type)?.ToString() ?? "-";

    [Fact]
    public void Every_registered_step_type_is_classified_by_name()
    {
        var listed = Listed();
        var missing = _host.Get<Registry>().SubActions.Select(h => h.TypeId).Where(type => !listed.ContainsKey(type))
            .Order(StringComparer.Ordinal).Select(type => $"{type} {Kind(type)}").ToArray();
        Assert.True(missing.Length == 0,
            "Decide whether these need their own tick (StepApproval.KindOf), then add them to TestData/step-approval.txt:\n" + string.Join('\n', missing));
    }

    [Fact]
    public void The_list_says_what_the_app_does()
    {
        var wrong = Listed().Where(entry => Kind(entry.Key) != entry.Value)
            .Select(entry => $"{entry.Key}: listed {entry.Value}, app {Kind(entry.Key)}").ToArray();
        Assert.True(wrong.Length == 0, string.Join('\n', wrong));
    }
}
