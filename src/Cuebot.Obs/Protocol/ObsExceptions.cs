using Cuebot.Core.Actions;

namespace Cuebot.Obs.Protocol;

/// <summary>The connection to OBS could not be established or was lost.</summary>
public class ObsConnectionException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>OBS rejected the password (or a password is required but none was configured).</summary>
public sealed class ObsAuthenticationException(string message) : ObsConnectionException(message);

/// <summary>OBS answered a request with a failure status.</summary>
public sealed class ObsRequestException : Exception
{
    internal const int ResourceNotFound = 600;

    /// <summary>OBS is still loading, changing the scene collection or closing; the request was not run and may be tried again.</summary>
    internal const int NotReady = 207;

    public ObsRequestException(string requestType, int code, string? comment)
        : base($"OBS request '{requestType}' failed (code {code}){(string.IsNullOrEmpty(comment) ? "" : $": {comment}")}")
    {
        (RequestType, Code, Comment) = (requestType, code, comment);
        if (code == ResourceNotFound) this.AsMiss(StepMiss.TargetNotFound);
    }

    public string RequestType { get; }

    /// <summary>obs-websocket <c>RequestStatus</c> code, e.g. 600 for "resource not found".</summary>
    public int Code { get; }

    public string? Comment { get; }
}
