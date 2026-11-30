using System.Text;

namespace Cuebot.Update;

/// <summary><c>cuebot-update.log</c> next to the state file. Holding it open also keeps a second helper out.</summary>
internal sealed class UpdateLog : IDisposable
{
    private const long MaxBytes = 512 * 1024;
    private readonly FileStream _file;

    private UpdateLog(FileStream file) => _file = file;

    /// <summary>Null when another helper still holds the log after <paramref name="wait"/>.</summary>
    public static UpdateLog? Open(string path, TimeSpan wait)
    {
        var until = DateTime.UtcNow + wait;
        while (true)
        {
            try
            {
                var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                if (file.Length > MaxBytes) file.SetLength(0);
                file.Seek(0, SeekOrigin.End);
                return new UpdateLog(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= until) return null;
                Thread.Sleep(50);
            }
        }
    }

    public void Write(string message)
    {
        try
        {
            _file.Write(Encoding.UTF8.GetBytes($"{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z {message}{Environment.NewLine}"));
            _file.Flush();
        }
        catch (IOException)
        {
            // A full disk must not stop a rollback.
        }
    }

    public void Dispose() => _file.Dispose();
}
