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
    public static ProgramLock? Shared(string target) => Open(target, FileAccess.Read, FileShare.Read);

    /// <summary>Null when a Cuebot runs from the program, or another update is at work on it.</summary>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be written, so nothing there can be updated either.</exception>
    public static ProgramLock? Exclusive(string target) => Open(target, FileAccess.ReadWrite, FileShare.None);

    private static ProgramLock? Open(string target, FileAccess access, FileShare share)
    {
        var path = PathFor(target);
        if (UpdatePaths.IsLink(path)) throw new UnauthorizedAccessException($"{path} is a link.");
        try
        {
            return new ProgramLock(new FileStream(path, FileMode.OpenOrCreate, access, share));
        }
        catch (IOException ex) when (ex is not (DirectoryNotFoundException or FileNotFoundException or PathTooLongException))
        {
            // Read-only file systems report an I/O error as well; nothing is updated there.
            return null;
        }
        catch (IOException ex)
        {
            throw new UnauthorizedAccessException(ex.Message, ex);
        }
    }

    public void Dispose() => _file.Dispose();
}
