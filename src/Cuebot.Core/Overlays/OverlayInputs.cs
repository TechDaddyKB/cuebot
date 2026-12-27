using Cuebot.Core.Actions;
using Cuebot.Core.Media;

namespace Cuebot.Core.Overlays;

internal static class OverlayInputs
{
    public static double Number(ParameterValues p, string key, double min, double max)
    {
        var value = p.GetDouble(key, double.NaN);
        if (!double.IsFinite(value) || value < min || value > max)
            throw new ArgumentException(FormattableString.Invariant($"Use a number from {min} to {max} for {key}."));
        return value;
    }

    public static string Text(ParameterValues p) => p["text"].Length <= 4096 ? p["text"]
        : throw new ArgumentException("Use at most 4,096 characters of text.");

    public static string Color(ParameterValues p) => p["color"] is { Length: 7 } c && c[0] == '#' && c.Skip(1).All(char.IsAsciiHexDigit)
        ? c : throw new ArgumentException("Use a colour like #ff9900.");

    public static string Media(ParameterValues p, AssetStore assets, string kind)
    {
        var url = p["media"].Trim();
        if (url.Length is 0 or > 2048 || url.Any(char.IsControl) || url.Contains('\\'))
            throw new ArgumentException("Choose a media file or paste a web link.");
        if (url.StartsWith("/assets/", StringComparison.Ordinal))
        {
            var name = url[8..];
            if (!AssetStore.IsAssetName(name)) throw new ArgumentException("Choose a file from the overlay library.");
            if (assets.PathOf(name) is not { } path)
                throw new FileNotFoundException("This overlay file is missing. Choose the file again.").AsMiss(StepMiss.InputFileMissing);
            if (new FileInfo(path).Length > AssetStore.MaxBytes)
                throw new InvalidDataException($"Files for overlays can be at most {AssetStore.MaxBytes / (1024 * 1024)} MB");
            var ok = AssetStore.ExtensionOf(name) switch
            {
                "png" or "jpg" or "jpeg" or "gif" or "webp" or "avif" or "apng" => kind == "Image",
                "mp4" or "webm" or "mov" => kind == "Video",
                "mp3" or "ogg" or "oga" or "wav" or "m4a" or "flac" or "opus" => kind == "Sound",
                _ => false,
            };
            return ok ? url : throw new ArgumentException("Choose a file of the right kind.");
        }
        return WebLink(url) ?? throw new ArgumentException("Use an HTTP or HTTPS link, or choose a file with Browse.");
    }

    internal static string? WebLink(string url) =>
        !url.Any(char.IsControl) && !url.Contains('\\') && Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0 && uri.Host.Length > 0 && uri.IsWellFormedOriginalString()
            && uri.AbsoluteUri.Length <= 2048 ? uri.AbsoluteUri : null;

    public static OverlayItem Item(ParameterValues p, AssetStore assets)
    {
        var kind = p["kind"];
        var content = kind switch
        {
            "Text" => Text(p),
            "Image" or "Video" or "Sound" => Media(p, assets, kind),
            "YouTube" when p["youtube"].Length <= 2048 && MediaRequests.VideoId(p["youtube"]) is { } id => id,
            _ => throw new ArgumentException("Choose what to show and check the video link."),
        };
        if (!OverlayLayerTypes.EnterAnimations.Contains(p["enter"]) || !OverlayLayerTypes.ExitAnimations.Contains(p["exit"]) ||
            p["overlap"] is not ("Together" or "Replace" or "Queue") || p["position"] is not ("Percent" or "Pixels"))
            throw new ArgumentException("Choose a listed animation, position and overlap.");
        bool percent = p["position"] == "Percent", media = kind is "Video" or "Sound" or "YouTube";
        var seconds = Number(p, "seconds", 0, 600);
        if (seconds < 0.01 && (!media || seconds != 0)) throw new ArgumentException("Use at least 0.01 seconds, or 0 for media length.");
        return new(kind, content, kind == "Text" ? Color(p) : "", kind == "Text" ? Number(p, "fontSize", 1, 500) : 0,
            percent, Coordinate("x"), Coordinate("y"), Size("width"), Size("height"),
            media ? Number(p, "volume", 0, 100) : 0, media ? Number(p, "start", 0, 86400) : 0,
            kind is "Video" or "Sound" && seconds > 0 && p.GetBool("loop"), p["enter"], p["exit"], seconds);

        double Coordinate(string key) => Number(p, key, percent ? 0 : -16000, percent ? 100 : 16000);
        double Size(string key) => Number(p, key, kind == "YouTube" ? 1 : 0, OverlayStore.MaxSize);
    }
}
