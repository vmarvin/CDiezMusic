using System.Net;
using System.Text;

namespace CDiezMusic.Core.Tests;

internal sealed class SkipException : Exception
{
    public SkipException(string message) : base(message) { }
}

internal sealed class CapturedRequest
{
    public string Method { get; init; } = "";
    public string Url { get; init; } = "";
    public string? Authorization { get; init; }
    public string UserAgent { get; init; } = "";
    public string Accept { get; init; } = "";
    public IReadOnlyList<string> HeaderNames { get; init; } = Array.Empty<string>();
    public string? Body { get; init; }
}

/// <summary>In-memory HTTP transport used to prove policy/header/audit behaviour without network.</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
    private readonly object _gate = new();
    private readonly List<CapturedRequest> _requests = new();

    public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

    public IReadOnlyList<CapturedRequest> Requests
    {
        get { lock (_gate) return _requests.ToArray(); }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var capture = new CapturedRequest
        {
            Method = request.Method.Method,
            Url = request.RequestUri?.ToString() ?? "",
            Authorization = request.Headers.Authorization?.ToString(),
            UserAgent = request.Headers.UserAgent.ToString(),
            Accept = string.Join(",", request.Headers.Accept.Select(a => a.MediaType)),
            HeaderNames = request.Headers.Select(h => h.Key).ToArray(),
            Body = body,
        };
        lock (_gate) _requests.Add(capture);
        return _responder(request);
    }
}

internal static class FakeResponses
{
    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Status(int status, string body = "{}") =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Xml(string xml) =>
        new(HttpStatusCode.OK) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };

    public static HttpResponseMessage Bytes(byte[] bytes, string mediaType = "audio/mpeg") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
}
