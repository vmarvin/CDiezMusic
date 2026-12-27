using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CDiezMusic.Core;

/// <summary>Result of <see cref="YandexMusicClient.TestConnectionAsync"/> (never contains tokens).</summary>
public sealed class ConnectionTestResult
{
    public bool Success { get; init; }
    public int? StatusCode { get; init; }
    public string? Error { get; init; }
    public long DurationMs { get; init; }
    public string Proxy { get; init; } = "";
    public bool IsAuthenticated { get; init; }
    public string? Uid { get; init; }
    public override string ToString() => Success
        ? $"OK {StatusCode} in {DurationMs} ms ({Proxy})"
        : $"FAILED in {DurationMs} ms ({Proxy}): {Error}";
}

/// <summary>
/// Privacy-minimized Yandex Music client. All HTTP goes through <see cref="PrivacyHandler"/>
/// (allowlist + audit), all proxy routing is explicit and fail-closed. No telemetry,
/// playback reporting, ads, experiments, cookies or tracking headers are ever sent.
/// </summary>
public sealed partial class YandexMusicClient : IDisposable
{
    public const string UserAgent = "CDiezMusic/3.0";
    public const string ApiBase = "https://api.music.yandex.net";
    public const string OAuthBase = "https://oauth.yandex.ru";

    internal static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(25);

    private readonly HttpClient _http;
    private volatile string? _token;
    private int _disposed;

    /// <summary>Resolved proxy configuration (never contains credentials).</summary>
    public ProxyInfo Proxy { get; }

    /// <summary>Privacy audit log; bind the privacy screen to <see cref="AuditLog.Entries"/> / <see cref="AuditLog.EntryAdded"/>.</summary>
    public AuditLog Audit { get; }

    /// <summary>
    /// Effective opt-in feature permissions. The same instance is read by the privacy handler,
    /// so changing these flags immediately changes the endpoint allowlist; all default to off.
    /// </summary>
    public ServerFeatureAccess Features { get; }

    /// <summary>In-memory OAuth access token. Never logged; the UI may persist it via <see cref="TokenStore"/>.</summary>
    public string? Token
    {
        get => _token;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (string.Equals(_token, v, StringComparison.Ordinal)) return;
            _token = v;
            try { TokenChanged?.Invoke(v); } catch { /* listeners must not break auth state */ }
        }
    }

    /// <summary>Raised when <see cref="Token"/> changes (new token or null). The argument is the new token value — do not log it.</summary>
    public event Action<string?>? TokenChanged;

    /// <summary>Raised only when a token-bearing request returned 401 and the token was cleared.</summary>
    public event EventHandler? TokenInvalidated;

    /// <summary>
    /// Default constructor: resolves <see cref="ProxyMode.System"/> when <paramref name="proxy"/> is null.
    /// Throws <see cref="ProxyConfigurationException"/> when the system proxy is enabled but
    /// unusable (PAC-only, empty, invalid) — it never falls back to a direct connection.
    /// </summary>
    public YandexMusicClient(ProxyInfo? proxy = null, AuditLog? auditLog = null, ServerFeatureAccess? features = null)
    {
        Proxy = proxy ?? ProxyResolver.Resolve(ProxyMode.System);
        Audit = auditLog ?? new AuditLog();
        Features = features ?? new ServerFeatureAccess();
        var transport = ProxyResolver.CreateSocketsHandler(Proxy);
        _http = CreateHttp(transport, Audit, Features);
    }

    /// <summary>
    /// Test/DI constructor: wraps a caller-supplied inner handler in <see cref="PrivacyHandler"/>.
    /// The handler is still subject to the full allowlist, header minimization and audit.
    /// </summary>
    public YandexMusicClient(HttpMessageHandler innerHandler, ProxyInfo? proxy = null, AuditLog? auditLog = null, ServerFeatureAccess? features = null)
    {
        ArgumentNullException.ThrowIfNull(innerHandler);
        if (proxy is { IsFailClosed: true })
            throw new ProxyConfigurationException(proxy.FailureReason ?? "Proxy configuration is unusable (fail-closed).");
        Proxy = proxy ?? ProxyInfo.Direct();
        Audit = auditLog ?? new AuditLog();
        Features = features ?? new ServerFeatureAccess();
        _http = CreateHttp(innerHandler, Audit, Features);
    }

    private static HttpClient CreateHttp(HttpMessageHandler transport, AuditLog audit, ServerFeatureAccess features)
    {
        var privacy = new PrivacyHandler(transport, audit, features);
        return new HttpClient(privacy, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) _http.Dispose();
    }

    // =====================================================================
    // Transport helpers
    // =====================================================================

    internal async Task<(int Status, string Body)> SendCoreAsync(
        HttpMethod method, string url, Func<HttpContent?>? contentFactory, string? bearerToken,
        string accept, TimeSpan? timeout, CancellationToken ct, bool ensureSuccess, string? clientVersionHeader = null)
    {
        if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(YandexMusicClient));

        using var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        request.Headers.TryAddWithoutValidation("Accept", accept);
        if (!string.IsNullOrEmpty(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("OAuth", bearerToken);
        if (!string.IsNullOrEmpty(clientVersionHeader))
            request.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", clientVersionHeader);
        if (contentFactory != null) request.Content = contentFactory();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? ApiTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new YandexMusicException($"Request timed out after {(timeout ?? ApiTimeout).TotalSeconds:0}s: {method.Method} {SafeUrlPath(url)}");
        }
        catch (HttpRequestException ex)
        {
            throw new YandexMusicException($"Network error calling {method.Method} {SafeUrlPath(url)}: {ex.Message}", ex);
        }

        using (response)
        {
            string body;
            try
            {
                body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new YandexMusicException($"Request timed out reading response: {method.Method} {SafeUrlPath(url)}");
            }
            catch (HttpRequestException ex)
            {
                throw new YandexMusicException($"Network error reading response: {method.Method} {SafeUrlPath(url)}: {ex.Message}", ex);
            }

            var status = (int)response.StatusCode;
            if (ensureSuccess && (status < 200 || status >= 300)) throw BuildApiException(method.Method, url, status, body);
            return (status, body);
        }
    }

    /// <summary>
    /// Music API call through the privacy handler. Attaches the in-memory token when present;
    /// on a token-bearing 401 the token is cleared and the call is retried once anonymously
    /// (never in a loop). Non-success responses become <see cref="YandexApiException"/>.
    /// </summary>
    private async Task<string> SendApiAsync(HttpMethod method, string relativeUrl, Func<HttpContent?>? contentFactory, CancellationToken ct, bool useAuth = true)
    {
        var url = ApiBase + relativeUrl;
        var token = useAuth ? _token : null;
        var (status, body) = await SendCoreAsync(method, url, contentFactory, token, "application/json", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);

        if (status == 401 && token != null)
        {
            InvalidateTokenIfMatches(token);
            (status, body) = await SendCoreAsync(method, url, contentFactory, null, "application/json", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);
        }

        if (status < 200 || status >= 300) throw BuildApiException(method.Method, url, status, body);
        return body;
    }

    private void InvalidateTokenIfMatches(string used)
    {
        if (!string.Equals(_token, used, StringComparison.Ordinal)) return;
        _token = null;
        try { TokenChanged?.Invoke(null); } catch { /* ignore */ }
        try { TokenInvalidated?.Invoke(this, EventArgs.Empty); } catch { /* ignore */ }
    }

    private static string Esc(string value) => Uri.EscapeDataString(value.Trim());

    private static string SafeUrlPath(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return EndpointPolicy.AuditPath(uri.IdnHost.ToLowerInvariant(), uri.AbsolutePath);
        var q = url.IndexOf('?');
        return q >= 0 ? url[..q] : url;
    }

    private static (string? Name, string? Message) ReadErrorFields(JsonElement root)
    {
        string? name = null, message = null;
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("error", out var err) && err.ValueKind != JsonValueKind.Null)
            {
                if (err.ValueKind == JsonValueKind.Object)
                {
                    name = ScalarText(err, "name") ?? ScalarText(err, "error");
                    message = ScalarText(err, "message") ?? ScalarText(err, "error_description");
                }
                else if (err.ValueKind == JsonValueKind.String)
                {
                    name = err.GetString();
                    message = ScalarText(root, "error_description");
                }
            }
            if (name == null && root.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Object)
            {
                var n = ScalarText(res, "name");
                if (!string.IsNullOrEmpty(n)) { name = n; message = ScalarText(res, "message"); }
            }
            if (name == null) name = ScalarText(root, "error");
            if (message == null) message = ScalarText(root, "error_description") ?? ScalarText(root, "message");
        }
        if (message != null && message.Length > 300) message = message[..300];
        return (name, message);
    }

    private static string? ScalarText(JsonElement obj, string property)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(property, out var el)) return null;
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Number => el.GetRawText(),
            _ => null,
        };
    }

    private static YandexApiException BuildApiException(string method, string url, int status, string body)
    {
        var path = SafeUrlPath(url);
        string? name = null, message = null;
        using (var doc = YandexJson.TryParse(body))
        {
            if (doc != null) (name, message) = ReadErrorFields(doc.RootElement);
        }
        var text = $"Yandex Music API error {status}";
        if (!string.IsNullOrEmpty(name)) text += $" [{name}]";
        if (!string.IsNullOrEmpty(message)) text += $": {message}";
        text += $" ({method} {path})";
        return new YandexApiException(text, status, name, method, path);
    }

    /// <summary>Return the <c>result</c> member when present, otherwise the bare root; detect JSON errors.</summary>
    private static JsonElement GetResultElement(string body, string pathForError)
    {
        using var doc = YandexJson.TryParse(body);
        if (doc == null)
            throw new YandexApiException($"Malformed JSON response ({pathForError}).", 200, method: "GET", path: pathForError);
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object)
        {
            var hasResult = root.TryGetProperty("result", out var result);
            if (!hasResult && root.TryGetProperty("error", out var err) && err.ValueKind != JsonValueKind.Null)
            {
                var (name, msg) = ReadErrorFields(root);
                throw new YandexApiException($"Yandex Music API error [{name ?? "error"}]: {msg} ({pathForError})", 200, name, "GET", pathForError);
            }
            if (hasResult) return result.Clone();
        }
        return root.Clone();
    }

    private static T DeserializeResult<T>(string body, string pathForError)
    {
        var element = GetResultElement(body, pathForError);
        try
        {
            return element.Deserialize<T>(YandexJson.Options)
                   ?? throw new YandexApiException($"Empty response ({pathForError}).", 200, method: "GET", path: pathForError);
        }
        catch (JsonException ex)
        {
            throw new YandexApiException($"Unexpected response shape ({pathForError}): {ex.Message}", 200, method: "GET", path: pathForError, inner: ex);
        }
    }

    private static async Task<(T? Value, string? Error)> TryCallAsync<T>(Func<Task<T>> call, string label) where T : class
    {
        try
        {
            return (await call().ConfigureAwait(false), null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (null, label + ": " + ex.Message);
        }
    }

    // =====================================================================
    // Account
    // =====================================================================

    /// <summary>GET /account/status using the in-memory token (if any) with anonymous fallback on 401.</summary>
    public async Task<AccountStatus> GetAccountStatusAsync(CancellationToken ct = default)
    {
        var body = await SendApiAsync(HttpMethod.Get, "/account/status", null, ct).ConfigureAwait(false);
        return DeserializeResult<AccountStatus>(body, "/account/status");
    }

    /// <summary>
    /// Validate an OAuth token via GET /account/status without mutating or persisting it.
    /// Throws <see cref="YandexAuthException"/> on 401 or when no uid is returned.
    /// </summary>
    public async Task<AccountStatus> ValidateTokenAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new YandexAuthException("No token supplied.", "invalid_request");
        var (status, body) = await SendCoreAsync(HttpMethod.Get, ApiBase + "/account/status", null, token.Trim(), "application/json", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);
        if (status == 401) throw new YandexAuthException("The access token was rejected by /account/status.", "unauthorized", statusCode: 401);
        if (status < 200 || status >= 300) throw BuildApiException("GET", ApiBase + "/account/status", status, body);
        var account = DeserializeResult<AccountStatus>(body, "/account/status");
        if (!account.IsAuthenticated) throw new YandexAuthException("The token did not yield an authenticated account.", "not-authenticated");
        return account;
    }

    // =====================================================================
    // Home: feed + chart + chart albums
    // =====================================================================

    public Task<FeedResult> GetFeedAsync(CancellationToken ct = default) => GetFeedAsync(useAuth: true, ct);

    /// <summary>
    /// GET /feed. With <paramref name="useAuth"/> false the request is sent without an
    /// Authorization header, so the server returns the shared (non-personalized) feed.
    /// </summary>
    public async Task<FeedResult> GetFeedAsync(bool useAuth, CancellationToken ct = default)
    {
        var body = await SendApiAsync(HttpMethod.Get, "/feed", null, ct, useAuth).ConfigureAwait(false);
        return DeserializeResult<FeedResult>(body, "/feed");
    }

    public async Task<Chart> GetChartAsync(string? region = null, CancellationToken ct = default)
    {
        var path = string.IsNullOrWhiteSpace(region) ? "/landing3/chart" : "/landing3/chart/" + Esc(region);
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        return DeserializeResult<Chart>(body, path);
    }

    public async Task<ChartAlbums> GetChartAlbumsAsync(CancellationToken ct = default)
    {
        var body = await SendApiAsync(HttpMethod.Get, "/chart/albums", null, ct).ConfigureAwait(false);
        return DeserializeResult<ChartAlbums>(body, "/chart/albums");
    }

    /// <summary>
    /// Load Home from feed + chart + chart albums in parallel. Partial failures are tolerated
    /// and recorded in <see cref="HomeData.Warnings"/>; if all three fail a
    /// <see cref="YandexMusicException"/> is thrown.
    /// </summary>
    public Task<HomeData> GetHomeAsync(CancellationToken ct = default) => GetHomeAsync(personalized: true, ct);

    /// <summary>
    /// Load Home. When <paramref name="personalized"/> is false the feed request is made
    /// anonymously, so a signed-in user still gets the shared discovery feed until they
    /// explicitly opt in to personalized recommendations.
    /// </summary>
    public async Task<HomeData> GetHomeAsync(bool personalized, CancellationToken ct = default)
    {
        var feedTask = TryCallAsync(() => GetFeedAsync(personalized, ct), "feed");
        var chartTask = TryCallAsync(() => GetChartAsync(null, ct), "chart");
        var albumsTask = TryCallAsync(() => GetChartAlbumsAsync(ct), "chart-albums");
        await Task.WhenAll(feedTask, chartTask, albumsTask).ConfigureAwait(false);

        var feed = feedTask.Result.Value;
        var chart = chartTask.Result.Value;
        var albums = albumsTask.Result.Value;
        var warnings = new List<string>();
        if (feedTask.Result.Error != null) warnings.Add(feedTask.Result.Error);
        if (chartTask.Result.Error != null) warnings.Add(chartTask.Result.Error);
        if (albumsTask.Result.Error != null) warnings.Add(albumsTask.Result.Error);

        if (feed == null && chart == null && albums == null)
            throw new YandexMusicException("Home could not be loaded from any source. " + string.Join(" | ", warnings));

        return HomeData.Create(feed, chart, albums, warnings);
    }

    /// <summary>Home, or bundled offline demo data when every network source fails. Demo results carry a "offline-demo" warning.</summary>
    public async Task<HomeData> GetHomeOrDemoAsync(CancellationToken ct = default)
    {
        try
        {
            return await GetHomeAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var demo = DemoData.Home;
            return new HomeData
            {
                Feed = demo.Feed,
                Chart = demo.Chart,
                ChartAlbums = demo.ChartAlbums,
                Shelves = demo.Shelves,
                Warnings = new List<string>(demo.Warnings) { "offline-demo: " + ex.Message },
            };
        }
    }

    // =====================================================================
    // Search
    // =====================================================================

    /// <summary>GET /search. <paramref name="type"/> is all|track|album|artist|playlist|podcast|user; page is 0-based.</summary>
    public async Task<SearchResult> SearchAsync(string query, string type = "all", int page = 0, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) throw new ArgumentException("Search query must not be empty.", nameof(query));
        if (string.IsNullOrWhiteSpace(type)) type = "all";
        if (page < 0) page = 0;
        var path = $"/search?text={Uri.EscapeDataString(query)}&type={Uri.EscapeDataString(type.Trim())}&page={page}";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        return DeserializeResult<SearchResult>(body, "/search");
    }

    // =====================================================================
    // Albums / artists / playlists / podcasts
    // =====================================================================

    public async Task<AlbumDetail> GetAlbumAsync(string id, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Album id is required.", nameof(id));
        var path = $"/albums/{Esc(id)}/with-tracks";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        return DeserializeResult<AlbumDetail>(body, path);
    }

    public async Task<ArtistTracksPage> GetArtistTracksAsync(string id, int page = 0, int pageSize = 50, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Artist id is required.", nameof(id));
        if (page < 0) page = 0;
        pageSize = Math.Clamp(pageSize, 1, 100);
        var path = $"/artists/{Esc(id)}/tracks?page={page}&page-size={pageSize}";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        return DeserializeResult<ArtistTracksPage>(body, "/artists/{id}/tracks");
    }

    /// <summary>
    /// Artist page: brief-info plus a best-effort first page of /artists/{id}/tracks
    /// (exposed as <see cref="ArtistDetail.Tracks"/>/<see cref="ArtistDetail.TracksPager"/>).
    /// </summary>
    public async Task<ArtistDetail> GetArtistAsync(string id, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Artist id is required.", nameof(id));
        var path = $"/artists/{Esc(id)}/brief-info";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        var detail = DeserializeResult<ArtistDetail>(body, path);
        detail.Artist ??= new Artist();

        var (tracksPage, error) = await TryCallAsync(() => GetArtistTracksAsync(id, 0, 50, ct), "artist-tracks").ConfigureAwait(false);
        if (tracksPage != null)
        {
            detail.Tracks = tracksPage.Tracks ?? new List<Track>();
            detail.TracksPager = tracksPage.Pager;
        }
        else
        {
            detail.TracksUnavailable = true;
        }
        return detail;
    }

    /// <summary>
    /// Public playlist by uuid or "uid:kind" when called with one argument; or use
    /// <see cref="GetUserPlaylistAsync"/> / pass <paramref name="kind"/> explicitly.
    /// </summary>
    public Task<PlaylistDetail> GetPlaylistAsync(string id, string? kind = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Playlist id is required.", nameof(id));
        if (!string.IsNullOrWhiteSpace(kind)) return GetUserPlaylistAsync(id, kind!, ct);
        var colon = id.IndexOf(':');
        if (colon > 0 && colon < id.Length - 1)
            return GetUserPlaylistAsync(id[..colon], id[(colon + 1)..], ct);
        return GetPlaylistByPathAsync("/playlist/" + Esc(id), ct);
    }

    public Task<PlaylistDetail> GetUserPlaylistAsync(string uid, string kind, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("Owner uid is required.", nameof(uid));
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Playlist kind is required.", nameof(kind));
        return GetPlaylistByPathAsync($"/users/{Esc(uid)}/playlists/{Esc(kind)}", ct);
    }

    private async Task<PlaylistDetail> GetPlaylistByPathAsync(string path, CancellationToken ct)
    {
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        return DeserializeResult<PlaylistDetail>(body, path);
    }

    public async Task<PodcastsData> GetPodcastsAsync(CancellationToken ct = default)
    {
        var body = await SendApiAsync(HttpMethod.Get, "/non-music/catalogue", null, ct).ConfigureAwait(false);
        return DeserializeResult<PodcastsData>(body, "/non-music/catalogue");
    }

    // =====================================================================
    // Tracks (batch read; likes resolution)
    // =====================================================================

    /// <summary>
    /// Batch-fetch full tracks. Uses the read-only POST /tracks form endpoint
    /// (repeated track-ids, with-positions=true); the body is never audited/logged.
    /// </summary>
    public async Task<List<Track>> GetTracksAsync(IEnumerable<string> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var list = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (list.Count == 0) return new List<Track>();

        var body = await SendApiAsync(HttpMethod.Post, "/tracks", () =>
        {
            var pairs = new List<KeyValuePair<string, string>>(list.Count + 1);
            foreach (var id in list) pairs.Add(new("track-ids", id));
            pairs.Add(new("with-positions", "true"));
            return new FormUrlEncodedContent(pairs);
        }, ct).ConfigureAwait(false);

        var el = GetResultElement(body, "/tracks");
        try
        {
            if (el.ValueKind == JsonValueKind.Array)
                return el.Deserialize<List<Track>>(YandexJson.Options) ?? new List<Track>();
            if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("tracks", out var tracks) && tracks.ValueKind == JsonValueKind.Array)
                return tracks.Deserialize<List<Track>>(YandexJson.Options) ?? new List<Track>();
            return new List<Track>();
        }
        catch (JsonException ex)
        {
            throw new YandexApiException("Unexpected /tracks response shape.", 200, method: "POST", path: "/tracks", inner: ex);
        }
    }

    /// <summary>
    /// Resolve a user's liked tracks: GET /users/{uid}/likes/tracks (refs) then batch POST /tracks.
    /// Works for public uids anonymously and for the signed-in uid with a token.
    /// </summary>
    public async Task<List<Track>> GetLikedTracksAsync(string uid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        var path = $"/users/{Esc(uid)}/likes/tracks";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        var el = GetResultElement(body, path);
        var ids = new List<string>();
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("library", out var library) && library.ValueKind == JsonValueKind.Object &&
            library.TryGetProperty("tracks", out var tracks) && tracks.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in tracks.EnumerateArray())
            {
                if (t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("id", out var idEl)) continue;
                var id = idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : idEl.GetRawText();
                if (!string.IsNullOrWhiteSpace(id)) ids.Add(id!);
            }
        }
        return ids.Count == 0 ? new List<Track>() : await GetTracksAsync(ids, ct).ConfigureAwait(false);
    }

    // =====================================================================
    // Connection test
    // =====================================================================

    /// <summary>
    /// Probe GET /account/status through the configured proxy/privacy handler. Never throws
    /// for network errors; inspect <see cref="ConnectionTestResult.Success"/>.
    /// </summary>
    public async Task<ConnectionTestResult> TestConnectionAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var status = await GetAccountStatusAsync(ct).ConfigureAwait(false);
            sw.Stop();
            return new ConnectionTestResult
            {
                Success = true,
                StatusCode = 200,
                DurationMs = sw.ElapsedMilliseconds,
                Proxy = Proxy.Description,
                IsAuthenticated = status.IsAuthenticated,
                Uid = status.Uid,
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ConnectionTestResult
            {
                Success = false,
                StatusCode = (ex as YandexMusicException)?.StatusCode,
                Error = ex.Message,
                DurationMs = sw.ElapsedMilliseconds,
                Proxy = Proxy.Description,
            };
        }
    }
}
