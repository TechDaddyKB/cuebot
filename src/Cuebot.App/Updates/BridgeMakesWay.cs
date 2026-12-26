using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>
/// <c>Cuebot --mcp-stdio</c> runs from the program folder for as long as the AI app that started it is open, and a folder
/// something runs from is not replaced. The bridge has nothing to do once its Cuebot has closed for an update, so it ends by
/// itself. The AI app starts it again when it connects again.
/// </summary>
internal static class BridgeMakesWay
{
    /// <summary>The helper waits 15 seconds for others (UpdaterOptions.Others).</summary>
    private static readonly TimeSpan Look = TimeSpan.FromSeconds(1);

    public static void Watch(string dataRoot, string baseDirectory, Action leave) => _ = Task.Run(async () =>
    {
        while (!IsInTheWay(dataRoot, baseDirectory)) await Task.Delay(Look).ConfigureAwait(false);
        leave();
    });

    /// <summary>A helper is about to replace the folder this runs from: an update that is staged, or going back.</summary>
    internal static bool IsInTheWay(string dataRoot, string baseDirectory)
    {
        try
        {
            return UpdateStateStore.ForData(dataRoot).TryRead(out var state)
                && state.Kind != UpdateKind.AppImage   // it runs from a mount of the old file, which stays
                && state.State is UpdatePhase.Staged or UpdatePhase.Healthy
                && !UpdateProcess.IsRunning(state.WaitPid, state.WaitPidStart)   // the Cuebot that closes; in a healthy update that goes on, the one that is open
                && UpdateStartup.RunsFrom(state, baseDirectory)
                && UpdateHelper.IsBusy(dataRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;   // the helper then says what is in the way
        }
    }
}
