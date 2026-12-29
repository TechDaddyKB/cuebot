namespace Cuebot.Scripting.Compat;

/// <summary>
/// What Streamer.bot code gets when it asks for the folder of the program. Such code keeps its files next to Streamer.bot, often in a
/// web folder an overlay reads. The import copies those folders, so the code has to find and change the copies. Cuebot's own folder
/// would be wrong: an update replaces it.
/// </summary>
public static class ProgramFolder
{
    /// <summary>Holds the copied web folders. Null, or not there yet: the folder of the program, as .NET says it.</summary>
    internal static string? Copies { get; set; }

    /// <summary>Ends with a separator, as <see cref="AppContext.BaseDirectory"/> does.</summary>
    public static string Path => Copies is { } copies && Directory.Exists(copies) ? copies.TrimEnd('/', '\\') + System.IO.Path.DirectorySeparatorChar : AppContext.BaseDirectory;
}
