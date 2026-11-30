namespace Cuebot.Update;

/// <summary>
/// One lock file next to the program: every running Cuebot holds it shared, whatever data folder it uses, and unpacking an
/// update or swapping holds it exclusively. So a program folder is never changed under a Cuebot that runs from it.
/// </summary>
public sealed class ProgramLock : IDisposable
{
    private readonly FileStream _file;

    private ProgramLock(FileStream file) => _file = file;

    public static string PathFor(string target)
    {
        target = Path.TrimEndingDirectorySeparator(target);
        return Path.Combine(Path.GetDirectoryName(target) ?? target, $".{Path.GetFileName(target)}.update-lock");
    }

    /// <summary>Null when somebody holds it exclusively.</summary>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be written, so nothing there can be updated either.</exception>
    /// <exception cref="IOException">The lock could not be had for another reason, such as a full disk.</exception>
    public static ProgramLock? Shared(string target) => Open(target, FileAccess.Read, FileShare.Read);

    /// <summary>Null when a Cuebot runs from the program, or another update is at work on it.</summary>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be written, so nothing there can be updated either.</exception>
    /// <exception cref="IOException">The lock could not be had for another reason, such as a full disk.</exception>
    public static ProgramLock? Exclusive(string target) => Open(target, FileAccess.ReadWrite, FileShare.None);

    private static ProgramLock? Open(string target, FileAccess access, FileShare share)
    {
        var path = PathFor(target);
        if (UpdatePaths.IsLink(path)) throw new UnauthorizedAccessException($"{path} is a link.");
        try
        {
            return new ProgramLock(new FileStream(path, FileMode.OpenOrCreate, access, share));
        }
        catch (IOException ex) when (IsHeld(ex))
        {
            return null;
        }
        catch (IOException ex) when (ex is DirectoryNotFoundException or FileNotFoundException or PathTooLongException || IsReadOnly(ex))
        {
            throw new UnauthorizedAccessException(ex.Message, ex);
        }
    }

    /// <summary>Only this means that somebody has the lock.</summary>
    internal static bool IsHeld(IOException ex) => OperatingSystem.IsWindows()
        ? (ex.HResult & 0xFFFF) is 32 or 33                                // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
        : ex.HResult == (OperatingSystem.IsMacOS() ? 35 : 11);             // EWOULDBLOCK

    /// <summary>A disk image, an app macOS runs from a temporary place, a read-only mount: nothing is updated there.</summary>
    internal static bool IsReadOnly(IOException ex) => OperatingSystem.IsWindows() ? (ex.HResult & 0xFFFF) == 19 : ex.HResult == 30;   // ERROR_WRITE_PROTECT, EROFS

    public void Dispose() => _file.Dispose();
}
