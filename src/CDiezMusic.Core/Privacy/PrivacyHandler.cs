using System.Diagnostics;

namespace CDiezMusic.Core;

/// <summary>
/// The single HTTP chokepoint: every request (API, OAuth, images, signed stream XML/media,
/// redirects) passes through here. It enforces <see cref="EndpointPolicy"/> before any I/O,
/// strips non-minimal/tracking headers, follows redirects manually with per-hop policy checks,
/// and records an audit entry containing no query/body/token/signed URL.
/// </summary>
public sealed class PrivacyHandler : DelegatingHandler
{
    public const int MaxRedirects = 5;
    public const string DefaultUserAgent = "CDiezMusic/3.0";

    private static readonly HashSet<string> AllowedRequestHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "User-Agent", "Accept", "Authorization", "X-Yandex-Music-Client",
    };

    private readonly ServerFeatureAccess _features;

    public PrivacyHandler(HttpMessageHandler innerHandler, AuditLog? auditLog = null, ServerFeatureAccess? features = null) : base(innerHandler)
    {
        Audit = auditLog ?? new AuditLog();
        _features = features ?? new ServerFeatureAccess();
    }

    public AuditLog Audit { get; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var current = request;
        string? previousAuthorizationHost = null;
        string? previousAuthorization = null;

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            var uri = current.RequestUri ?? throw new EndpointBlockedException("", "/", "missing-uri", current.Method.Method);
            var method = current.Method.Method;
            var host = uri.IdnHost.ToLowerInvariant();
            var pathOnly = SafePath(uri);
            var auditPath = EndpointPolicy.AuditPath(host, pathOnly);
            var decision = EndpointPolicy.EvaluateUrl(method, uri, _features);
            var started = DateTimeOffset.Now;
            var sw = Stopwatch.StartNew();

            if (!decision.Allowed)
            {
                sw.Stop();
                Audit.Add(new AuditEntry
                {
                    Timestamp = started,
                    Method = method,
                    Host = host,
                    Path = auditPath,
                    Status = null,
                    DurationMs = (long)sw.Elapsed.TotalMilliseconds,
                    Allowed = false,
                    Reason = decision.Reason,
                });
                throw new EndpointBlockedException(host, auditPath, decision.Reason ?? "blocked", method);
            }

            // Header minimization: only UA / Accept / (API-only) Authorization survive.
            SanitizeHeaders(current, host, pathOnly, _features);

            // Do not carry an Authorization header across a host change, or onto media/stream requests.
            if (current.Headers.Authorization != null && previousAuthorization != null)
            {
                if (!string.Equals(previousAuthorizationHost, host, StringComparison.OrdinalIgnoreCase) ||
                    EndpointPolicy.IsMediaPath(host, pathOnly))
                {
                    current.Headers.Authorization = null;
                }
            }

            HttpResponseMessage response;
            try
            {
                response = await base.SendAsync(current, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                sw.Stop();
                Audit.Add(Entry(started, method, host, auditPath, null, sw, true, cancellationToken.IsCancellationRequested ? "cancelled" : "timeout"));
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                sw.Stop();
                Audit.Add(Entry(started, method, host, auditPath, null, sw, true, "network-error"));
                throw;
            }

            sw.Stop();
            var status = (int)response.StatusCode;
            Audit.Add(Entry(started, method, host, auditPath, status, sw, true, null));

            // Redirects are followed manually so that every hop is allowlist-checked and audited.
            if (IsRedirect(status) && response.Headers.Location != null && hop < MaxRedirects &&
                current.Method == HttpMethod.Get)
            {
                Uri next;
                try { next = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(uri, response.Headers.Location); }
                catch (UriFormatException) { return response; }

                var nextMethod = HttpMethod.Get;
                var nextRequest = new HttpRequestMessage(nextMethod, next);
                foreach (var h in current.Headers)
                {
                    if (h.Key.Equals("Accept", StringComparison.OrdinalIgnoreCase) ||
                        h.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase) ||
                        h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                    {
                        nextRequest.Headers.TryAddWithoutValidation(h.Key, h.Value);
                    }
                }
                if (nextRequest.Headers.UserAgent.Count == 0) nextRequest.Headers.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
                if (current.Headers.Authorization != null)
                {
                    previousAuthorizationHost = host;
                    previousAuthorization = "set";
                }
                response.Dispose();
                current = nextRequest;
                continue;
            }

            return response;
        }

        // Unreachable: the loop returns or throws on the last iteration.
        throw new YandexMusicException("Too many redirects (fail-closed).");
    }

    private static AuditEntry Entry(DateTimeOffset started, string method, string host, string path, int? status, Stopwatch sw, bool allowed, string? reason) => new()
    {
        Timestamp = started,
        Method = method,
        Host = host,
        Path = path,
        Status = status,
        DurationMs = (long)sw.Elapsed.TotalMilliseconds,
        Allowed = allowed,
        Reason = reason,
    };

    private static bool IsRedirect(int status) => status is 301 or 302 or 303 or 307 or 308;

    private static string SafePath(Uri uri)
    {
        try { return uri.AbsolutePath; } catch { return "/"; }
    }

    /// <summary>Remove cookies, referrers, tracking headers and any unexpected request header.</summary>
    internal static void SanitizeHeaders(HttpRequestMessage request, string host, string path, ServerFeatureAccess? features = null)
    {
        // Authorization is only legal on ordinary Music API calls, never on media/stream/OAuth/image hosts.
        var authorizationAllowed = host == EndpointPolicy.ApiHost && !EndpointPolicy.IsMediaPath(host, path);
        if (!authorizationAllowed) request.Headers.Authorization = null;

        // The fixed client-version header is only legal on API calls while at least one
        // optional feature is enabled; strict mode always strips it.
        var clientHeaderAllowed = host == EndpointPolicy.ApiHost && features?.AnyEnabled == true;

        var toRemove = new List<string>();
        foreach (var h in request.Headers)
        {
            if (!AllowedRequestHeaders.Contains(h.Key)) { toRemove.Add(h.Key); continue; }
            if (h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) && !authorizationAllowed) toRemove.Add(h.Key);
            if (h.Key.Equals("X-Yandex-Music-Client", StringComparison.OrdinalIgnoreCase) && !clientHeaderAllowed) toRemove.Add(h.Key);
        }
        foreach (var name in toRemove) request.Headers.Remove(name);

        if (request.Headers.UserAgent.Count == 0)
            request.Headers.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
        if (request.Headers.Accept.Count == 0)
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
    }
}
