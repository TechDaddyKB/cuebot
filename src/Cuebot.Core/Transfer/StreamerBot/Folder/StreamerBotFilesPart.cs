using Cuebot.Core.Actions;
using static Cuebot.Core.Transfer.StreamerBot.Folder.StreamerBotSettingsImport;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// Sounds, pictures and videos of imported steps that lie in the Streamer.bot folder: copied next to Cuebot's data, and the steps then
/// use the copies, so the old folder can go. The originals stay where they are.
/// </summary>
internal sealed class StreamerBotFilesPart(ProfileService profile, AppPaths paths) : IStreamerBotPart
{
    internal const string MediaFolder = "streamerbot-files";

    // Steps the shared table leaves out, because a missing file is fine for them.
    private static readonly Dictionary<string, string> MorePaths = new(StringComparer.OrdinalIgnoreCase) { ["core.writeFile"] = "path", ["core.fileExists"] = "path", ["core.deleteFile"] = "path", ["core.editFileLines"] = "path" };

    public string Id => "files";
    public int Order => 85;

    private sealed record Use(string Value, bool IsFolder, bool MayMove, Action<string> Rewrite);

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        if (source.Json(StreamerBotSource.Actions) is null) return null;
        return new StreamerBotPartPlan
        {
            Title = "Sounds and pictures of your actions",
            Text = source.Root is null
                ? "A backup zip has no sounds and pictures. Cuebot says which steps still need the Streamer.bot folder."
                : "Files in the Streamer.bot folder that imported actions play or show are copied to Cuebot.",
            Write = write => Task.Run(() => WriteAsync(source, write)),
        };
    }

    private async Task<StreamerBotPartDone> WriteAsync(StreamerBotSource source, StreamerBotWrite write)
    {
        var folder = Path.Combine(paths.Root, MediaFolder);
        var isNew = !Directory.Exists(folder);
        List<string> made = [];
        List<Action> restore = [];
        int moved = 0, left = 0, files = 0;
        long room = StreamerBotFiles.MostBytes;
        try
        {
            await profile.EditAsync(p =>
            {
                foreach (var action in p.Actions.Where(a => write.Actions.Contains(a.Id)))
                    foreach (var use in UsesOf(action))
                    {
                        write.Cancel.ThrowIfCancellationRequested();
                        if (source.Root is null ? !LooksInside(use.Value) : StreamerBotFiles.Resolve(source.Root, use.Value) is not { } path || StreamerBotFiles.Below(source.Root, path) is null) continue;
                        if (source.Root is not null && use.MayMove && Copy(source.Root, StreamerBotFiles.Resolve(source.Root, use.Value)!, use.IsFolder) is { } copy)
                        {
                            use.Rewrite(copy);
                            restore.Add(() => use.Rewrite(use.Value));
                            moved++;
                        }
                        else left++;
                    }
            }).ConfigureAwait(false);
            Saved();
        }
        catch
        {
            await UndoAsync().ConfigureAwait(false);
            throw;
        }
        var lines = moved == 0 ? new List<string>() : [$"{Count(files, "file", "files")} copied for {Count(moved, "step", "steps")}. The originals are still in the Streamer.bot folder."];
        return new StreamerBotPartDone(lines, UndoAsync, left == 0 ? null
            : [$"{Count(left, "imported step uses", "imported steps use")} a file or folder of Streamer.bot. Keep that folder, or choose another file in {(left == 1 ? "that step" : "those steps")}."]);

        async Task UndoAsync()
        {
            if (restore.Count > 0)
            {
                await profile.EditAsync(_ => restore.ForEach(r => r())).ConfigureAwait(false);
                Saved();
            }
            foreach (var file in made) File.Delete(file);
            if (isNew && made.Count > 0 && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            restore.Clear();
            made.Clear();
        }

        void Saved()
        {
            if (profile.TrySave() is { } error) throw new IOException($"The actions could not be saved: {error.Message}", error);
        }

        string? Copy(string root, string path, bool isFolder)
        {
            try
            {
                if (StreamerBotFiles.IsOwn(root, path) || !Path.Exists(path) || StreamerBotFiles.HasLink(root, path)) return null;
                var target = Path.Combine(folder, StreamerBotFiles.Below(root, path)!.Replace('/', Path.DirectorySeparatorChar));
                if (!isFolder) return StreamerBotFiles.IsMedia(path) && File.Exists(path) && !StreamerBotFiles.IsPrivateFile(path) ? CopyFile(path, target) : null;
                if (!Directory.Exists(path)) return null;
                var scan = StreamerBotFiles.List(path, mediaOnly: true, write.Cancel);
                if (scan.TooMuch || scan.Files.Count == 0 || scan.Bytes > room || files + scan.Files.Count > StreamerBotFiles.MostFiles) return null;
                // Another import may have left a folder with other sounds there: a random pick must only find these.
                if (Directory.Exists(target) && !(StreamerBotFiles.Same(path, target, scan.Files) && StreamerBotFiles.List(target).Files.Count == scan.Files.Count))
                    target = StreamerBotFiles.FreeName(folder, Path.GetFileName(target));
                return scan.Files.All(f => CopyFile(Path.Combine(path, f), Path.Combine(target, f)) is not null) ? target : null;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or FileNotFoundException or DirectoryNotFoundException) { return null; }
        }

        string? CopyFile(string from, string to)
        {
            if (File.Exists(to))
            {
                if (StreamerBotFiles.SameFile(from, to)) return to;
                to = StreamerBotFiles.FreeName(Path.GetDirectoryName(to)!, Path.GetFileNameWithoutExtension(to)) is var free ? free + Path.GetExtension(to) : to;
                if (File.Exists(to)) return StreamerBotFiles.SameFile(from, to) ? to : null;
            }
            var size = new FileInfo(from).Length;
            if (files >= StreamerBotFiles.MostFiles || size > room) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            made.Add(to);
            File.Copy(from, to, overwrite: false);
            (files, room) = (files + 1, room - size);
            return to;
        }
    }

    private static IEnumerable<Use> UsesOf(ActionDefinition action)
    {
        foreach (var step in TransferReferences.Walk(action.SubActions))
        {
            if (DependencyBindings.Files.TryGetValue(step.Type, out var known))
                foreach (var (key, kind) in known)
                    if (step.Parameters.TryGetValue(key, out var value) && DependencyBindings.IsLiteral(value) && !value.Contains("://", StringComparison.Ordinal))
                        // OBS reads its files itself, maybe on another computer; a program needs its other files.
                        yield return new Use(value, kind == DependencyKind.Folder, kind != DependencyKind.ObsFile && !step.Type.Equals("core.runProgram", StringComparison.OrdinalIgnoreCase), v => step.Parameters[key] = v);
            if (MorePaths.TryGetValue(step.Type, out var more) && step.Parameters.TryGetValue(more, out var path) && DependencyBindings.IsLiteral(path))
                yield return new Use(path, false, false, v => step.Parameters[more] = v);
        }
    }

    // Without the folder only the path itself can tell: a relative one, or one with a folder called "Streamer.bot".
    private static bool LooksInside(string value)
    {
        var parts = value.Trim().Trim('"').Replace('\\', '/').Split('/');
        return !(value.StartsWith('/') || value.StartsWith('\\') || value.Contains(':')) || parts.SkipLast(1).Any(p => SbJson.Normalize(p).StartsWith("streamerbot", StringComparison.Ordinal));
    }
}
