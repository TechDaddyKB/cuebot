namespace Cuebot.StreamApps;

/// <summary>Timeouts and intervals of the stream-app connections; tests use short ones.</summary>
public sealed record StreamAppsTimings(TimeSpan ConnectTimeout, TimeSpan RequestTimeout, TimeSpan ReconnectDelay, TimeSpan MaxReconnectDelay)
{
    public static StreamAppsTimings Default { get; } = new(
        ConnectTimeout: TimeSpan.FromSeconds(5),
        RequestTimeout: TimeSpan.FromSeconds(10),
        ReconnectDelay: TimeSpan.FromSeconds(2),
        MaxReconnectDelay: TimeSpan.FromSeconds(30));
}

/// <summary>A command was sent while the app is not connected.</summary>
public sealed class StreamAppNotConnectedException(string name) : InvalidOperationException($"{name} is not connected.");

/// <summary>The app could not be found yet (e.g. not open); the connection keeps looking when reconnecting is on.</summary>
public sealed class StreamAppUnavailableException(string message) : Exception(message);

/// <summary>The app does not offer what was asked for (e.g. an API version too old, an unknown scene).</summary>
public sealed class StreamAppRequestException(string message) : Exception(message);

internal static class StreamAppErrors
{
    /// <summary>The app is not open: there was no connection, so it cannot have got the request.</summary>
    public static bool NobodyAnswers(HttpRequestException error) =>
        error.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError;
}

/// <summary>Visible / Hidden / Toggle style switches (labels differ per sub-action, values parse leniently).</summary>
public enum SwitchMode { Toggle, On, Off }

