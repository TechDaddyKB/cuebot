using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Cuebot.Update;

/// <summary>Reads and writes one <c>update-state.json</c>. Writes replace the file as a whole and reach the disk first.</summary>
public sealed class UpdateStateStore(string path)
{
    public string Path { get; } = System.IO.Path.GetFullPath(path);

    /// <summary>Where an unreadable state file is kept.</summary>
    public string CorruptPath => Path + ".corrupt";

    public static UpdateStateStore ForData(string dataFolder) => new(UpdatePaths.StateFile(dataFolder));

    /// <summary>
    /// The state, or null when there is none, it is unreadable (the file is then kept as <see cref="CorruptPath"/>) or a
    /// newer Cuebot wrote it (left alone).
    /// </summary>
    public UpdateState? Read()
    {
        byte[]? bytes = Retry(() =>
        {
            try
            {
                using var file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var buffer = new MemoryStream();
                file.CopyTo(buffer);
                return buffer.ToArray();
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        });
        if (bytes is null) return null;
        try
        {
            // The schema first: a newer file may hold values this version cannot parse, and is not corrupt.
            using (var document = JsonDocument.Parse(bytes))
            {
                var schema = document.RootElement.TryGetProperty("schema", out var value) ? value.GetInt32() : 0;
                if (schema > UpdateState.CurrentSchema) return null;
                if (schema == UpdateState.CurrentSchema && document.Deserialize(UpdateJson.Default.UpdateState) is { } state) return state;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            // Kept aside below.
        }
        try
        {
            File.Move(Path, CorruptPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It stays where it is, still unreadable.
        }
        return null;
    }

    public bool TryRead([NotNullWhen(true)] out UpdateState? state)
    {
        try
        {
            state = Read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state = null;
        }
        return state is not null;
    }

    /// <summary>Stamps <see cref="UpdateState.UpdatedAt"/> and replaces the file.</summary>
    public void Write(UpdateState state)
    {
        state.UpdatedAt = DateTimeOffset.UtcNow;
        var folder = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(folder);
        var temp = $"{Path}.{Environment.ProcessId}.tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, state, UpdateJson.Default.UpdateState);
                file.Flush(flushToDisk: true);
            }
            Retry(() =>
            {
                File.Move(temp, Path, overwrite: true);
                return true;
            });
            UnixFiles.SyncFolder(folder);
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>On Windows the other side (or a scanner) can hold the file for a moment.</summary>
    private static T Retry<T>(Func<T> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (Exception ex) when (attempt < 40 && ex is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(25);
            }
        }
    }
}
