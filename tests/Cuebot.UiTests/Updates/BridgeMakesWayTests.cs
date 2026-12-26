using Cuebot.App.Updates;
using Cuebot.Update;

namespace Cuebot.UiTests.Updates;

/// <summary>The <c>--mcp-stdio</c> bridge of an AI app ends when the folder it runs from is about to be replaced, and only then.</summary>
public sealed class BridgeMakesWayTests : IDisposable
{
    private readonly FakeInstall _install = new();

    public void Dispose() => _install.Dispose();

    private bool IsInTheWay() => BridgeMakesWay.IsInTheWay(_install.Data, _install.Lib);

    /// <summary>A helper that works holds its log open.</summary>
    private FileStream Helper()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(UpdatePaths.LogFile(_install.Data))!);
        return new FileStream(UpdatePaths.LogFile(_install.Data), FileMode.Create, FileAccess.Write, FileShare.Read);
    }

    [Theory]
    [InlineData(UpdatePhase.Staged, true)]
    [InlineData(UpdatePhase.Healthy, true)]   // going back
    [InlineData(UpdatePhase.Starting, false)]
    [InlineData(UpdatePhase.RolledBack, false)]
    [InlineData(UpdatePhase.Failed, false)]
    public void It_leaves_when_the_helper_waits_for_the_folder(UpdatePhase phase, bool leaves)
    {
        _install.Write(phase);
        Assert.False(IsInTheWay());   // no helper is at work: an update that was interrupted, or done long ago
        using (Helper()) Assert.Equal(leaves, IsInTheWay());
    }

    [Fact]
    public void It_stays_while_its_Cuebot_is_open_and_when_another_one_is_updated()
    {
        using var helper = Helper();
        Assert.False(IsInTheWay());   // no update at all
        var state = _install.Write(UpdatePhase.Staged);
        Assert.False(BridgeMakesWay.IsInTheWay(_install.Data, Path.Combine(_install.Root, "another", "lib")));
        UpdateHelper.WaitForThisProcess(state);
        _install.Store.Write(state);
        Assert.False(IsInTheWay());
    }
}
