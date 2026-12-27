using System.Text.RegularExpressions;

namespace CDiezMusic.Core;

/// <summary>Result of an endpoint allowlist evaluation (fixed policy strings only, never request data).</summary>
public sealed class PolicyDecision
{
    public bool Allowed { get; init; }
    public string? Reason { get; init; }

    public static PolicyDecision Allow() => new() { Allowed = true };
    public static PolicyDecision Deny(string reason) => new() { Allowed = false, Reason = reason };
}

/// <summary>
/// Hard-coded allowlist for every HTTP request the client is allowed to make. Default-deny.
/// Host, scheme, port, method and path are all checked; query strings are never part of the
/// decision and are never written to the audit log.
///
/// Allowed hosts:
///  - api.music.yandex.net (GET allowlisted read paths; POST /tracks batch-read; GET /get-mp3/* signed media)
///  - oauth.yandex.ru (POST /device/code and POST /token only)
///  - avatars.yandex.net, avatars.mds.yandex.net (GET images only)
///  - *.strm.yandex.net / strm.yandex.net (GET signed media only)
///
/// Optional features (all OFF by default; see <see cref="ServerFeatureAccess"/>) add ONLY:
///  - Recommendations: GET /tracks/{id}/similar
///  - ServerSync: GET /users/{uid}/playlists/list; POST /albums, /artists (batch read);
///    POST /users/{uid}/likes/{tracks,albums,artists,playlists}/{add-multiple,remove}
///  - ListeningActivity: POST /play-audio
///
/// Explicitly denied in every mode: /account/app-metrica-events, /plays, /after-track,
/// /ads/*, /search/feedback, /rotor/**/feedback, /streams/progress/*, /music-history*,
/// /account/experiments*, /queues/*, etc.
/// </summary>
public static class EndpointPolicy
{
    public const string ApiHost = "api.music.yandex.net";
    public const string OAuthHost = "oauth.yandex.ru";
    public const string ImageHost = "avatars.yandex.net";
    public const string ImageHostAlt = "avatars.mds.yandex.net";
    public const string StreamHostSuffix = ".strm.yandex.net";
    public const string StreamHost = "strm.yandex.net";

    private static readonly string[] ImageHosts = { ImageHost, ImageHostAlt };

    private static readonly Regex IdPattern = new(@"^[A-Za-z0-9._\-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Exact, read-only GET paths on api.music.yandex.net.
    private static readonly Regex[] ApiGetPatterns =
    {
        new(@"^/account/status$", RegexOptions.Compiled),
        new(@"^/feed$", RegexOptions.Compiled),
        new(@"^/landing3/chart(?:/[A-Za-z0-9_\-]+)?$", RegexOptions.Compiled),
        new(@"^/chart/albums$", RegexOptions.Compiled),
        new(@"^/genres$", RegexOptions.Compiled),
        new(@"^/search$", RegexOptions.Compiled),
        new(@"^/search/suggest$", RegexOptions.Compiled),
        new(@"^/tracks$", RegexOptions.Compiled),                       // GET batch: /tracks?track-ids=a,b
        new(@"^/tracks/[^/]+$", RegexOptions.Compiled),                 // GET /tracks/{id}
        new(@"^/tracks/[^/]+/download-info$", RegexOptions.Compiled),
        new(@"^/albums/[^/]+/with-tracks$", RegexOptions.Compiled),
        new(@"^/artists/[^/]+/brief-info$", RegexOptions.Compiled),
        new(@"^/artists/[^/]+/tracks$", RegexOptions.Compiled),
        new(@"^/playlist/[^/]+$", RegexOptions.Compiled),               // public playlist by uuid
        new(@"^/users/[^/]+/playlists/(?!list$)[^/]+$", RegexOptions.Compiled), // public/own playlist by uid:kind
        new(@"^/users/[^/]+/likes/(?:tracks|albums|artists|playlists)$", RegexOptions.Compiled),
        new(@"^/non-music/catalogue$", RegexOptions.Compiled),
        new(@"^/rotor/stations/dashboard$", RegexOptions.Compiled),
        new(@"^/get-mp3/.+$", RegexOptions.Compiled),                   // signed download-info XML + derived media URL
    };

    // Unlocked only by the explicit opt-in switches, never by the base privacy mode.
    private static readonly Regex[] RecommendationGetPatterns =
    {
        new(@"^/tracks/[^/]+/similar$", RegexOptions.Compiled),
    };

    private static readonly Regex[] ServerSyncGetPatterns =
    {
        new(@"^/users/[^/]+/playlists/list$", RegexOptions.Compiled),
        new(@"^/playlists$", RegexOptions.Compiled),                    // batch: playlistIds=uid:kind
    };

    private static readonly Regex[] ServerSyncPostPatterns =
    {
        new(@"^/albums$", RegexOptions.Compiled),                       // read-only batch: album-ids
        new(@"^/artists$", RegexOptions.Compiled),                      // read-only batch: artist-ids
        new(@"^/users/[^/]+/likes/(?:tracks|albums|artists|playlists)/(?:add-multiple|remove)$", RegexOptions.Compiled),
        new(@"^/users/[^/]+/playlists/create$", RegexOptions.Compiled),  // own playlist create
        new(@"^/users/[^/]+/playlists/[^/]+/(?:name|visibility|delete|change)$", RegexOptions.Compiled), // own playlist edit
    };

    private static readonly Regex[] ListeningActivityPostPatterns =
    {
        new(@"^/play-audio$", RegexOptions.Compiled),
    };

    // OAuth device flow: only these two POSTs.
    private static readonly HashSet<string> OAuthPostPaths = new(StringComparer.Ordinal) { "/device/code", "/token" };

    /// <summary>True when the URL is a signed media URL (its path must be redacted from audits).</summary>
    public static bool IsMediaPath(string host, string path) =>
        (string.Equals(host, ApiHost, StringComparison.OrdinalIgnoreCase) && path.StartsWith("/get-mp3/", StringComparison.Ordinal)) ||
        IsStreamHost(host);

    public static bool IsStreamHost(string host)
    {
        host = (host ?? "").Trim().ToLowerInvariant().TrimEnd('.');
        return host == StreamHost || host.EndsWith(StreamHostSuffix, StringComparison.Ordinal);
    }

    public static bool IsImageHost(string host) => ImageHosts.Contains((host ?? "").Trim().ToLowerInvariant());
    public static bool IsApiHost(string host) => string.Equals(host, ApiHost, StringComparison.OrdinalIgnoreCase);
    public static bool IsOAuthHost(string host) => string.Equals(host, OAuthHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>Host allowlist check independent of path/method.</summary>
    public static bool IsHostAllowed(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        host = host.Trim().ToLowerInvariant().TrimEnd('.');
        return host == ApiHost || host == OAuthHost || host == ImageHost || host == ImageHostAlt || IsStreamHost(host);
    }

    /// <summary>Evaluate an absolute URI (https only, no userinfo).</summary>
    public static PolicyDecision EvaluateUrl(string method, Uri uri, ServerFeatureAccess? features = null)
    {
        if (!uri.IsAbsoluteUri) return PolicyDecision.Deny("not-absolute");
        if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return PolicyDecision.Deny("scheme-not-https");
        if (!string.IsNullOrEmpty(uri.UserInfo)) return PolicyDecision.Deny("userinfo-not-allowed");
        if (uri.Port != 443) return PolicyDecision.Deny("port-not-allowed");
        return Evaluate(method, uri.IdnHost, uri.AbsolutePath, features);
    }

    public static PolicyDecision EvaluateUrl(HttpMethod method, Uri uri, ServerFeatureAccess? features = null) =>
        EvaluateUrl(method.Method, uri, features);

    /// <summary>Core decision for method + host + absolute path (no query).</summary>
    public static PolicyDecision Evaluate(string method, string host, string path, ServerFeatureAccess? features = null)
    {
        host = (host ?? "").Trim().ToLowerInvariant().TrimEnd('.');
        method = (method ?? "").Trim().ToUpperInvariant();
        path = path ?? "";

        if (!IsHostAllowed(host)) return PolicyDecision.Deny("host-not-allowed");
        if (string.IsNullOrEmpty(path) || path[0] != '/') return PolicyDecision.Deny("path-invalid");
        if (path.Length > 2048) return PolicyDecision.Deny("path-too-long");
        // Path smuggling / traversal attempts are always denied, before decoding.
        if (path.Contains("..", StringComparison.Ordinal) ||
            path.Contains('\\') ||
            path.Contains("//", StringComparison.Ordinal) ||
            path.Contains("%2e", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("%2f", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("%5c", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("%00", StringComparison.Ordinal))
        {
            return PolicyDecision.Deny("path-traversal");
        }
        if (path.Length > 1 && path.EndsWith("/", StringComparison.Ordinal)) path = path.TrimEnd('/');

        if (host == ApiHost)
        {
            if (method == "GET")
            {
                foreach (var rx in ApiGetPatterns)
                    if (rx.IsMatch(path)) return PolicyDecision.Allow();
                if (features?.Recommendations == true)
                    foreach (var rx in RecommendationGetPatterns)
                        if (rx.IsMatch(path)) return PolicyDecision.Allow();
                if (features?.ServerSync == true)
                    foreach (var rx in ServerSyncGetPatterns)
                        if (rx.IsMatch(path)) return PolicyDecision.Allow();
                if (MatchesAny(RecommendationGetPatterns, path)) return PolicyDecision.Deny("opt-in-recommendations-disabled");
                if (MatchesAny(ServerSyncGetPatterns, path)) return PolicyDecision.Deny("opt-in-server-sync-disabled");
                return PolicyDecision.Deny("path-not-allowlisted");
            }
            if (method == "POST")
            {
                if (path == "/tracks") return PolicyDecision.Allow(); // read-only batch fetch (form)
                if (features?.ServerSync == true && MatchesAny(ServerSyncPostPatterns, path)) return PolicyDecision.Allow();
                if (features?.ListeningActivity == true && MatchesAny(ListeningActivityPostPatterns, path)) return PolicyDecision.Allow();
                if (MatchesAny(ServerSyncPostPatterns, path)) return PolicyDecision.Deny("opt-in-server-sync-disabled");
                if (MatchesAny(ListeningActivityPostPatterns, path)) return PolicyDecision.Deny("opt-in-listening-activity-disabled");
                return PolicyDecision.Deny("method-not-allowlisted");
            }
            return PolicyDecision.Deny("method-not-allowlisted");
        }

        if (host == OAuthHost)
        {
            if (method == "POST" && OAuthPostPaths.Contains(path)) return PolicyDecision.Allow();
            return PolicyDecision.Deny("oauth-endpoint-not-allowlisted");
        }

        if (host == ImageHost || host == ImageHostAlt)
        {
            if (method == "GET") return PolicyDecision.Allow();
            return PolicyDecision.Deny("image-method-not-allowlisted");
        }

        if (IsStreamHost(host))
        {
            if (method == "GET") return PolicyDecision.Allow();
            return PolicyDecision.Deny("stream-method-not-allowlisted");
        }

        return PolicyDecision.Deny("host-not-allowed");
    }

    private static bool MatchesAny(Regex[] patterns, string path)
    {
        foreach (var rx in patterns)
            if (rx.IsMatch(path)) return true;
        return false;
    }

    /// <summary>
    /// Audit-safe view of a path: no query, no fragment; signed media paths are replaced
    /// with a fixed redaction marker so the audit log never contains a signed URL token.
    /// </summary>
    public static string AuditPath(string host, string path)
    {
        host = (host ?? "").Trim().ToLowerInvariant();
        path = string.IsNullOrEmpty(path) ? "/" : path;
        if (IsMediaPath(host, path))
        {
            if (host == ApiHost) return path.StartsWith("/get-mp3/", StringComparison.Ordinal) ? "/get-mp3/[redacted]" : "/[redacted]";
            return "/[redacted]";
        }
        return path.Length > 512 ? path[..512] : path;
    }

    /// <summary>Human-readable description of the allowlist (for a privacy/settings screen).</summary>
    public static IReadOnlyList<string> DescribeAllowlist() => new[]
    {
        "GET  api.music.yandex.net /account/status",
        "GET  api.music.yandex.net /feed",
        "GET  api.music.yandex.net /landing3/chart[/region]",
        "GET  api.music.yandex.net /chart/albums",
        "GET  api.music.yandex.net /genres",
        "GET  api.music.yandex.net /search, /search/suggest",
        "GET  api.music.yandex.net /tracks, /tracks/{id}, /tracks/{id}/download-info",
        "POST api.music.yandex.net /tracks (read-only batch fetch, form body)",
        "GET  api.music.yandex.net /albums/{id}/with-tracks",
        "GET  api.music.yandex.net /artists/{id}/brief-info, /artists/{id}/tracks",
        "GET  api.music.yandex.net /playlist/{uuid}, /users/{uid}/playlists/{kind}",
        "GET  api.music.yandex.net /users/{uid}/likes/{tracks,albums,artists,playlists}",
        "GET  api.music.yandex.net /non-music/catalogue",
        "GET  api.music.yandex.net /rotor/stations/dashboard",
        "GET  api.music.yandex.net /get-mp3/* (signed media/info, redacted from audit)",
        "POST oauth.yandex.ru /device/code, /token",
        "GET  avatars.yandex.net, avatars.mds.yandex.net (images)",
        "GET  *.strm.yandex.net (signed media, redacted from audit)",
        "Everything else is blocked before any network I/O.",
    };

    /// <summary>Additional endpoints unlocked by the opt-in switches (for the Privacy page).</summary>
    public static IReadOnlyList<string> DescribeOptionalAllowlist(ServerFeatureAccess? features)
    {
        var list = new List<string>();
        if (features?.ServerSync == true)
        {
            list.Add("GET  api.music.yandex.net /users/{uid}/playlists/list");
            list.Add("POST api.music.yandex.net /albums, /artists (read-only batch fetch)");
            list.Add("POST api.music.yandex.net /users/{uid}/likes/{tracks,albums,artists,playlists}/add-multiple");
            list.Add("POST api.music.yandex.net /users/{uid}/likes/{tracks,albums,artists,playlists}/remove");
            list.Add("POST api.music.yandex.net /users/{uid}/playlists/create, /{kind}/name, /delete, /change");
            list.Add("POST api.music.yandex.net /users/{uid}/playlists/{kind}/visibility");
        }
        if (features?.Recommendations == true)
            list.Add("GET  api.music.yandex.net /tracks/{id}/similar");
        if (features?.ListeningActivity == true)
            list.Add("POST api.music.yandex.net /play-audio (one report per finished/skipped track)");
        return list;
    }
}
