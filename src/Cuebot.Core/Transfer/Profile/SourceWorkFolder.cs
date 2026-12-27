using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// A private folder for the working copy of one source, which has logins in it. Only this user can open it; it lies in the
/// cache folder, which backups and diagnostics leave out, and it is deleted on <see cref="Dispose"/>. What a crash leaves
/// behind is deleted by <see cref="CleanUp"/>: a lock file next to it tells whether a folder is still in use.
/// </summary>
internal sealed class SourceWorkFolder : IDisposable
{
    public const string FolderName = "profile-reading";
    private const string LockExtension = ".lock";

    private readonly FileStream _lock;

    private SourceWorkFolder(string path, FileStream held) => (Path, _lock) = (path, held);

    public string Path { get; }

    public static string RootOf(AppPaths paths) => System.IO.Path.Combine(paths.Shared, "cache", FolderName);

    public static SourceWorkFolder Create(string root)
    {
        try
        {
            if (Linked(System.IO.Path.GetDirectoryName(root)!)) throw IsALink();
            CreatePrivate(root);
            var path = System.IO.Path.Combine(root, Guid.NewGuid().ToString("N"));
            var held = OpenLock(path + LockExtension, FileMode.CreateNew);
            try
            {
                CreatePrivate(path);
                return new SourceWorkFolder(path, held);
            }
            catch
            {
                held.Dispose();
                DeleteFree(path + LockExtension);
                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw NotWritten();
        }
    }

    public static SourceProfileException NotWritten() => new(SourceProfileFailure.NoWorkingCopy,
        "Cuebot could not write its private working copy. Check that the disk with Cuebot's data folder has free space, then try again.");

    private static SourceProfileException IsALink() => new(SourceProfileFailure.NoWorkingCopy,
        "The cache folder in Cuebot's data folder is a link to another folder, so Cuebot will not put a private working copy there. Replace the link with a normal folder, then try again.");

    public string File(string name) => System.IO.Path.Combine(Path, name);

    internal static FileStream OpenPrivate(string path, FileStreamOptions options)
    {
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }

    private static FileStream OpenLock(string path, FileMode mode) =>
        OpenPrivate(path, new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None });

    /// <summary>Deletes folders no running Cuebot uses. Returns how many; never throws.</summary>
    public static int CleanUp(string root)
    {
        var deleted = 0;
        try
        {
            if (!Directory.Exists(root) || Linked(System.IO.Path.GetDirectoryName(root)!) || Linked(root)) return 0;
            foreach (var folder in Directory.GetDirectories(root))
            {
                try
                {
                    if (Linked(folder)) continue;
                    using var free = OpenLock(folder + LockExtension, FileMode.OpenOrCreate);
                    Directory.Delete(folder, recursive: true);
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // in use
            }
            foreach (var file in Directory.GetFiles(root, "*" + LockExtension))
                if (!Directory.Exists(file[..^LockExtension.Length])) DeleteFree(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return deleted;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // the next clean-up deletes it
        _lock.Dispose();
        if (!Directory.Exists(Path)) DeleteFree(Path + LockExtension);
    }

    private static void DeleteFree(string file)
    {
        try
        {
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            System.IO.File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool Linked(string path) => new DirectoryInfo(path).LinkTarget is not null;

    private static void CreatePrivate(string path)
    {
        if (Linked(path)) throw IsALink();
        if (OperatingSystem.IsWindows()) CreatePrivateOnWindows(path);
        else
        {
            const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Directory.CreateDirectory(path, owner);
            System.IO.File.SetUnixFileMode(path, owner);   // when it was there already
        }
    }

    [SupportedOSPlatform("windows")]
    private static void CreatePrivateOnWindows(string path)
    {
        var folder = new DirectoryInfo(path);
        var rules = new DirectorySecurity();
        rules.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        using var user = WindowsIdentity.GetCurrent();
        foreach (var who in new[] { user.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            rules.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        if (folder.Exists) folder.SetAccessControl(rules);
        else
        {
            folder.Parent?.Create();
            folder.Create(rules);
        }
    }
}
