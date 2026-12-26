namespace Cuebot.Core.Transfer;

/// <summary>Which step settings name a file or folder on this computer, so an editor can offer to choose it.</summary>
public static class LocalPathParameters
{
    /// <summary>True for a folder, false for a file, null for a setting that names neither.</summary>
    public static bool? IsFolder(string stepType, string key) =>
        DependencyBindings.Files.GetValueOrDefault(stepType)?.Where(f => f.Key == key).Select(f => f.Kind switch
        {
            DependencyKind.File => false,
            DependencyKind.Folder => true,
            _ => (bool?)null,   // an OBS file is on the computer OBS runs on
        }).FirstOrDefault();

    /// <summary>The step cannot do anything while this file or folder is empty (others have a use for an empty one).</summary>
    public static bool IsNeeded(string stepType, string key) => IsFolder(stepType, key) is not null
        && (stepType.StartsWith("audio.", StringComparison.OrdinalIgnoreCase) || stepType.StartsWith("core.read", StringComparison.OrdinalIgnoreCase));
}
