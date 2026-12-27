namespace CDiezMusic.Core;

/// <summary>Base type for Core errors. Messages never contain tokens, query strings or signed URLs.</summary>
public class YandexMusicException : Exception
{
    public YandexMusicException(string message, Exception? inner = null) : base(message, inner) { }
    public string? Method { get; init; }
    public string? Path { get; init; }
    public int? StatusCode { get; init; }
}

/// <summary>Non-success HTTP response from the Yandex Music API, or a malformed error body.</summary>
public sealed class YandexApiException : YandexMusicException
{
    public YandexApiException(string message, int? statusCode, string? errorName = null, string? method = null, string? path = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        ErrorName = errorName;
        Method = method;
        Path = path;
    }

    public string? ErrorName { get; }
}

/// <summary>OAuth device-flow error (terminal non-pending OAuth error).</summary>
public sealed class YandexAuthException : YandexMusicException
{
    public YandexAuthException(string message, string? errorCode = null, string? errorDescription = null, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        ErrorCode = errorCode;
        ErrorDescription = errorDescription;
        StatusCode = statusCode;
    }

    public string? ErrorCode { get; }
    public string? ErrorDescription { get; }
}

/// <summary>Raised by the privacy handler before any request leaves the process.</summary>
public sealed class EndpointBlockedException : YandexMusicException
{
    public EndpointBlockedException(string host, string path, string reason, string? method = null)
        : base($"Request blocked by privacy policy: {method ?? "GET"} {host}{path} ({reason})")
    {
        Host = host;
        Path = path;
        Reason = reason;
        Method = method;
    }

    public string Host { get; }
    public string Reason { get; }
}

/// <summary>No playable stream item or an invalid download-info response.</summary>
public sealed class StreamUnavailableException : YandexMusicException
{
    public StreamUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>The configured proxy cannot be used (e.g. only a PAC/AutoConfigURL is present). Fail-closed.</summary>
public sealed class ProxyConfigurationException : Exception
{
    public ProxyConfigurationException(string message, Exception? inner = null) : base(message, inner) { }
}
