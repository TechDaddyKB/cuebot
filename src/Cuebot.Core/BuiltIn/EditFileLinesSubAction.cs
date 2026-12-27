using System.Collections.Concurrent;
using System.Text;
using Cuebot.Core.Actions;

namespace Cuebot.Core.BuiltIn;

/// <summary>
/// Adds, inserts, replaces or removes lines of a text file (reading lines is <see cref="ReadSpecificLineSubAction"/> and
/// <see cref="ReadRandomLineSubAction"/>). The new content goes to a temporary file that then takes the old one's place,
/// so a failure never leaves half a file; line endings and a byte order mark stay as they were. Files that are not UTF-8
/// (or UTF-16 with a byte order mark) text, or larger than <see cref="MaxBytes"/>, are refused.
/// </summary>
public sealed class EditFileLinesSubAction(Random? random = null) : ISubActionHandler
{
    public const string Id = "core.editFileLines";
    public const long MaxBytes = 5 * 1024 * 1024;

    public const string Add = "Add a line at the end";
    public const string Insert = "Insert a line";
    public const string Replace = "Replace lines";
    public const string Remove = "Remove lines";

    public const string AtNumber = "Line number";
    public const string AtRandom = "Random line";
    public const string Containing = "Lines containing text";
    public const string Equal = "Lines equal to text";

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks =
        new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

    private readonly record struct Line(string Text, string Ending = "");

    public string TypeId => Id;
    public string Category => SystemCategories.Files;
    public string DisplayName => "Change lines in a file";
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        FileSteps.Path with { ResolveVariables = false },
        new("action", "Do", ParameterKind.Choice) { DefaultValue = Add, Choices = [Add, Insert, Replace, Remove] },
        new("where", "Which line", ParameterKind.Choice) { DefaultValue = AtNumber, Choices = [AtNumber, AtRandom, Containing, Equal] },
        new("lineNumber", "Line number (from 1)", ParameterKind.Number) { DefaultValue = "1" },
        new("find", "Text to look for"),
        new("every", "Every matching line", ParameterKind.Boolean) { DefaultValue = "false" },
        new("content", "New line"),
    ];

    public async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var path = FileSteps.RequirePath(p);
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Give the full path of the file.");
        path = Path.GetFullPath(path);
        // Writing through a link must change the file it points to, not replace the link.
        if (new FileInfo(path).LinkTarget is not null)
        {
            if (File.ResolveLinkTarget(path, returnFinalTarget: true) is not { Exists: true } target)
                throw new IOException("The file link has no target.");
            path = target.FullName;
        }
        // The same file can also be reached through a directory symlink or a Windows junction.
        if (Path.GetDirectoryName(path) is { } directory)
            path = Path.Combine(ResolveDirectory(directory), Path.GetFileName(path));
        var gate = Locks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EditAsync(context, p, path, ct).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
        return SubActionResult.Next;
    }

    private static string ResolveDirectory(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is null) return path;

        path = Path.Combine(ResolveDirectory(parent), Path.GetFileName(path));
        var directory = new DirectoryInfo(path);
        return directory.LinkTarget is not null && directory.ResolveLinkTarget(returnFinalTarget: true) is { Exists: true } target
            ? ResolveDirectory(target.FullName)
            : path;
    }

    private async Task EditAsync(ActionRunContext context, ParameterValues p, string path, CancellationToken ct)
    {
        var action = p["action"];
        if (action is not (Add or Insert or Replace or Remove)) throw new ArgumentException($"Unknown change '{action}'");
        var where = p["where"];
        var exists = File.Exists(path);
        context.Args["fileFound"] = exists;
        context.Args["fileChanged"] = false;
        context.Args["removedLine"] = "";
        context.Args["lineNumber"] = 0;
        if (!exists && action is Replace or Remove)
        {
            context.Log.Warn(context.Action.Name, $"File not found: {path}");
            context.Args["lineCount"] = 0;
            return;
        }

        if (exists && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new IOException("The file is read-only.");
        var (lines, encoding, newLine, endsWithNewLine) = await ReadAsync(path, exists, ct).ConfigureAwait(false);
        // One line stays one line, whatever the viewer typed.
        var content = p["content"].ReplaceLineEndings(" ");
        var changed = false;
        var rng = random ?? Random.Shared;
        if (action == Add)
        {
            lines.Add(new Line(content));
            context.Args["lineNumber"] = lines.Count;
            changed = true;
            endsWithNewLine = true;
        }
        else if (action == Insert)
        {
            var index = where switch
            {
                AtRandom => rng.Next(lines.Count + 1),
                AtNumber => Number(p) is var n && n >= 1 && n <= lines.Count + 1
                    ? n - 1
                    : n > 0 && context.Action.Review?.FromProfile == true ? lines.Count // a line past the end was the last one there
                    : throw new ArgumentException($"Cannot insert at line {Number(p)}: the file has {lines.Count} line(s)."),
                _ => throw new ArgumentException($"Insert needs \"{AtNumber}\" or \"{AtRandom}\"."),
            };
            lines.Insert(index, new Line(content));
            context.Args["lineNumber"] = index + 1;
            changed = true;
            if (!exists) endsWithNewLine = true;
        }
        else
        {
            var found = Matches(p, lines, where, rng);
            if (found.Count > 0)
            {
                context.Args["removedLine"] = lines[found[0]].Text;
                context.Args["lineNumber"] = found[0] + 1;
                changed = true;
                for (var i = found.Count - 1; i >= 0; i--)
                {
                    if (action == Replace) lines[found[i]] = lines[found[i]] with { Text = content };
                    else lines.RemoveAt(found[i]);
                }
            }
            else
            {
                context.Log.Warn(context.Action.Name, $"No line to {(action == Replace ? "replace" : "remove")} in {path}");
            }
        }

        context.Args["lineCount"] = lines.Count;
        if (!changed) return;
        var text = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            text.Append(line.Text);
            if (i < lines.Count - 1 || endsWithNewLine)
                text.Append(line.Ending.Length > 0 ? line.Ending : newLine);
        }
        await WriteAsync(path, text.ToString(), encoding, ct).ConfigureAwait(false);
        context.Args["fileChanged"] = true;
    }

    private static int Number(ParameterValues p) =>
        int.TryParse(p["lineNumber"].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)
            ? n
            : throw new ArgumentException($"'{p["lineNumber"]}' is not a line number.");

    /// <summary>The 0-based lines to change, in order.</summary>
    private static List<int> Matches(ParameterValues p, List<Line> lines, string where, Random rng)
    {
        if (where == AtNumber)
            return Number(p) is var n && n >= 1 && n <= lines.Count ? [n - 1] : [];
        if (where == AtRandom) return lines.Count > 0 ? [rng.Next(lines.Count)] : [];
        if (where is not (Containing or Equal)) throw new ArgumentException($"Unknown line choice '{where}'");
        var find = p["find"];
        // An empty search text would match every line.
        if (find.Length == 0) throw new ArgumentException("No text to look for.");
        var found = Enumerable.Range(0, lines.Count).Where(i => where == Equal
            ? lines[i].Text.Equals(find, StringComparison.OrdinalIgnoreCase)
            : lines[i].Text.Contains(find, StringComparison.OrdinalIgnoreCase));
        return [.. p.GetBool("every") ? found : found.Take(1)];
    }

    private static async Task<(List<Line> Lines, Encoding Encoding, string NewLine, bool EndsWithNewLine)> ReadAsync(
        string path, bool exists, CancellationToken ct)
    {
        Encoding encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        if (!exists) return ([], encoding, Environment.NewLine, true);
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidOperationException($"{path} is too large to change (over 5 MB).");
        var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        var skip = 0;
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) (encoding, skip) = (new UTF8Encoding(true, true), 3);
        else if (bytes is [0xFF, 0xFE, ..]) (encoding, skip) = (new UnicodeEncoding(false, true, true), 2);
        else if (bytes is [0xFE, 0xFF, ..]) (encoding, skip) = (new UnicodeEncoding(true, true, true), 2);
        string text;
        try
        {
            text = encoding.GetString(bytes, skip, bytes.Length - skip);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidOperationException($"{path} is not a UTF-8 text file, so Cuebot will not change it.");
        }
        if (text.Contains('\0')) throw new InvalidOperationException($"{path} is not a text file, so Cuebot will not change it.");

        var lines = new List<Line>();
        for (var start = 0; start < text.Length;)
        {
            var length = text.AsSpan(start).IndexOfAny('\r', '\n');
            if (length < 0)
            {
                lines.Add(new Line(text[start..]));
                break;
            }
            var end = start + length;
            var ending = text[end] switch
            {
                '\n' => "\n",
                _ when end + 1 < text.Length && text[end + 1] == '\n' => "\r\n",
                _ => "\r",
            };
            lines.Add(new Line(text[start..end], ending));
            start = end + ending.Length;
        }
        var newLine = lines.Count > 0 && lines[0].Ending.Length > 0 ? lines[0].Ending : Environment.NewLine;
        return (lines, encoding, newLine, lines.Count > 0 && lines[^1].Ending.Length > 0);
    }

    private static async Task WriteAsync(string path, string text, Encoding encoding, CancellationToken ct)
    {
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
        if (bytes.Length > MaxBytes) throw new InvalidOperationException($"{path} would become too large (over 5 MB).");
        var folder = System.IO.Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        var temp = System.IO.Path.Combine(folder, $".{System.IO.Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows() && File.Exists(path)) File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
