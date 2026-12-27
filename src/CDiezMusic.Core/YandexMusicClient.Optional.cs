using System.Globalization;
using System.Text.Json;

namespace CDiezMusic.Core;

/// <summary>
/// Optional server features unlocked only by explicit opt-in settings:
///  - server library / playlist sync (likes + own playlists),
///  - personalized recommendations (similar tracks),
///  - listening activity reports (/play-audio).
///
/// The privacy handler enforces <see cref="ServerFeatureAccess"/> on every request; these
/// methods are only called by the app while the matching switch is enabled.
/// </summary>
public sealed partial class YandexMusicClient
{
    /// <summary>
    /// Client identifier recommended by the public API reference for write endpoints. It is a
    /// fixed version string (not a device or user identifier) and is only attached to the
    /// opt-in server-sync and listening-activity requests.
    /// </summary>
    public const string OptionalClientHeader = "YandexMusicAndroid/24023621";

    // ------------------------------------------------------------------
    // Auth-only POST helper: mutations must never be retried anonymously.
    // ------------------------------------------------------------------

    private async Task<string> SendApiMutationAsync(HttpMethod method, string relativeUrl, Func<HttpContent?> contentFactory, CancellationToken ct)
    {
        var url = ApiBase + relativeUrl;
        var token = _token;
        if (string.IsNullOrWhiteSpace(token))
            throw new YandexAuthException("Sign in to use optional server features.", "unauthorized", statusCode: 401);

        var (status, body) = await SendCoreAsync(method, url, contentFactory, token, "application/json", ApiTimeout, ct,
            ensureSuccess: false, clientVersionHeader: OptionalClientHeader).ConfigureAwait(false);
        if (status == 401)
        {
            InvalidateTokenIfMatches(token);
            throw new YandexAuthException("Your Yandex session expired. Sign in again to use optional server features.", "unauthorized", statusCode: 401);
        }
        if (status < 200 || status >= 300) throw BuildApiException(method.Method, url, status, body);
        return body;
    }

    // ------------------------------------------------------------------
    // Server library: likes (tracks / albums / artists / playlists) + own playlists
    // ------------------------------------------------------------------

    /// <summary>GET /users/{uid}/likes/albums (refs) followed by a read-only POST /albums batch.</summary>
    public async Task<List<Album>> GetLikedAlbumsAsync(string uid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        var path = $"/users/{Esc(uid)}/likes/albums";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        var el = GetResultElement(body, path);
        var full = new List<Album>();
        var ids = new List<string>();
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (item.TryGetProperty("album", out var nested) && nested.ValueKind == JsonValueKind.Object)
                {
                    var album = nested.Deserialize<Album>(YandexJson.Options);
                    if (album is not null && !string.IsNullOrWhiteSpace(album.Id)) full.Add(album);
                    continue;
                }
                if (item.TryGetProperty("title", out _) || item.TryGetProperty("volumes", out _) || item.TryGetProperty("coverUri", out _))
                {
                    var album = item.Deserialize<Album>(YandexJson.Options);
                    if (album is not null && !string.IsNullOrWhiteSpace(album.Id)) { full.Add(album); continue; }
                }
                var id = ReadId(item);
                if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
            }
        }
        if (ids.Count > 0)
        {
            var pairs = ids.Distinct(StringComparer.Ordinal).Select(id => new KeyValuePair<string, string>("album-ids", id)).ToList();
            var batchBody = await SendApiAsync(HttpMethod.Post, "/albums", () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
            full.AddRange(ReadList<Album>(batchBody, "/albums"));
        }
        return full;
    }

    /// <summary>GET /users/{uid}/likes/artists (full Artist objects; batch fallback if refs are returned).</summary>
    public async Task<List<Artist>> GetLikedArtistsAsync(string uid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        var path = $"/users/{Esc(uid)}/likes/artists";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        var el = GetResultElement(body, path);
        var full = new List<Artist>();
        var ids = new List<string>();
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (item.TryGetProperty("artist", out var nested) && nested.ValueKind == JsonValueKind.Object)
                {
                    var artist = nested.Deserialize<Artist>(YandexJson.Options);
                    if (artist is not null && !string.IsNullOrWhiteSpace(artist.Id)) full.Add(artist);
                    continue;
                }
                if (item.TryGetProperty("name", out _))
                {
                    var artist = item.Deserialize<Artist>(YandexJson.Options);
                    if (artist is not null && !string.IsNullOrWhiteSpace(artist.Id)) { full.Add(artist); continue; }
                }
                var id = ReadId(item);
                if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
            }
        }
        if (ids.Count > 0)
        {
            var pairs = ids.Distinct(StringComparer.Ordinal).Select(id => new KeyValuePair<string, string>("artist-ids", id)).ToList();
            var batchBody = await SendApiAsync(HttpMethod.Post, "/artists", () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
            full.AddRange(ReadList<Artist>(batchBody, "/artists"));
        }
        return full;
    }

    /// <summary>GET /users/{uid}/likes/playlists (each entry is {playlist,timestamp}); refs fallback uses GET /playlists.</summary>
    public async Task<List<Playlist>> GetLikedPlaylistsAsync(string uid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        var path = $"/users/{Esc(uid)}/likes/playlists";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        var el = GetResultElement(body, path);
        var full = new List<Playlist>();
        var keys = new List<string>();
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (item.TryGetProperty("playlist", out var nested) && nested.ValueKind == JsonValueKind.Object)
                {
                    var playlist = nested.Deserialize<Playlist>(YandexJson.Options);
                    if (playlist is not null) full.Add(playlist);
                    continue;
                }
                if (item.TryGetProperty("title", out _) || item.TryGetProperty("playlistUuid", out _) || item.TryGetProperty("kind", out _))
                {
                    var playlist = item.Deserialize<Playlist>(YandexJson.Options);
                    if (playlist is not null) { full.Add(playlist); continue; }
                }
                var id = ReadId(item);
                if (!string.IsNullOrWhiteSpace(id)) keys.Add(id);
            }
        }
        if (keys.Count > 0)
        {
            var ids = string.Join(",", keys.Distinct(StringComparer.Ordinal));
            var batchBody = await SendApiAsync(HttpMethod.Get, "/playlists?playlistIds=" + Uri.EscapeDataString(ids), null, ct).ConfigureAwait(false);
            full.AddRange(ReadList<Playlist>(batchBody, "/playlists"));
        }
        return full;
    }

    /// <summary>
    /// GET /users/{uid}/playlists/list — the user's own playlists. This endpoint is heavy and
    /// unpaged, so it is only called while opt-in server sync is enabled.
    /// </summary>
    public async Task<List<Playlist>> GetOwnPlaylistsAsync(string uid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        var path = $"/users/{Esc(uid)}/playlists/list";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        return ReadList<Playlist>(body, path);
    }

    /// <summary>Fetch the complete server library snapshot (opt-in server sync only).</summary>
    public async Task<ServerLibrarySnapshot> GetServerLibraryAsync(string uid, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        var tracksTask = GetLikedTracksAsync(uid, ct);
        var albumsTask = GetLikedAlbumsAsync(uid, ct);
        var artistsTask = GetLikedArtistsAsync(uid, ct);
        var playlistsTask = GetLikedPlaylistsAsync(uid, ct);
        var ownedTask = GetOwnPlaylistsAsync(uid, ct);
        await Task.WhenAll(tracksTask, albumsTask, artistsTask, playlistsTask, ownedTask).ConfigureAwait(false);
        return new ServerLibrarySnapshot
        {
            LikedTracks = tracksTask.Result,
            LikedAlbums = albumsTask.Result,
            LikedArtists = artistsTask.Result,
            SavedPlaylists = playlistsTask.Result,
            OwnedPlaylists = ownedTask.Result,
        };
    }

    /// <summary>
    /// Add/remove likes. <paramref name="objectType"/> is track|album|artist|playlist.
    /// Endpoint: POST /users/{uid}/likes/{type}s/{add-multiple|remove} with repeated {type}-ids.
    /// </summary>
    public async Task SetLikedAsync(string uid, string objectType, IEnumerable<string> ids, bool liked, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        objectType = (objectType ?? "").Trim().ToLowerInvariant();
        if (objectType is not ("track" or "album" or "artist" or "playlist"))
            throw new ArgumentException("objectType must be track, album, artist or playlist.", nameof(objectType));
        var list = (ids ?? Array.Empty<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (list.Count == 0) return;

        var plural = objectType + "s";
        var action = liked ? "add-multiple" : "remove";
        var path = $"/users/{Esc(uid)}/likes/{plural}/{action}";
        var formKey = objectType + "-ids";
        var pairs = list.Select(id => new KeyValuePair<string, string>(formKey, id)).ToList();
        await SendApiMutationAsync(HttpMethod.Post, path, () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Track likes use the reference's composite "trackId:albumId" form. If no album id is
    /// supplied the raw track id is sent.
    /// </summary>
    public Task SetTrackLikedAsync(string uid, string trackId, bool liked, string? albumId = null, CancellationToken ct = default)
    {
        var value = string.IsNullOrWhiteSpace(albumId) ? trackId : trackId.Trim() + ":" + albumId.Trim();
        return SetLikedAsync(uid, "track", new[] { value }, liked, ct);
    }

    public Task SetAlbumLikedAsync(string uid, string albumId, bool liked, CancellationToken ct = default) =>
        SetLikedAsync(uid, "album", new[] { albumId }, liked, ct);

    public Task SetArtistLikedAsync(string uid, string artistId, bool liked, CancellationToken ct = default) =>
        SetLikedAsync(uid, "artist", new[] { artistId }, liked, ct);

    /// <summary>Playlist likes use the composite id "ownerUid:kind" (for example "12345:3").</summary>
    public Task SetPlaylistLikedAsync(string uid, string playlistLikeId, bool liked, CancellationToken ct = default) =>
        SetLikedAsync(uid, "playlist", new[] { playlistLikeId }, liked, ct);

    // ------------------------------------------------------------------
    // Own-playlist editing (only when the server-sync opt-in is enabled).
    // Shapes follow the public reference client:
    //   POST /users/{uid}/playlists/create               form: title, visibility
    //   POST /users/{uid}/playlists/{kind}/name          form: value
    //   POST /users/{uid}/playlists/{kind}/delete        (no form)
    //   POST /users/{uid}/playlists/{kind}/change        form: kind, revision, diff (JSON)
    // diff: [{"op":"insert","at":N,"tracks":[{"id":"…","albumId":"…"}]}]
    //       [{"op":"delete","from":N,"to":N}]
    // ------------------------------------------------------------------

    /// <summary>Create a private (default) or public playlist in the signed-in account.</summary>
    public async Task<Playlist> CreatePlaylistAsync(string uid, string title, string visibility = "private", CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        title = (title ?? "").Trim();
        if (title.Length == 0) throw new ArgumentException("Playlist title is required.", nameof(title));
        if (title.Length > 100) title = title[..100];
        visibility = string.Equals(visibility, "public", StringComparison.OrdinalIgnoreCase) ? "public" : "private";
        var path = $"/users/{Esc(uid)}/playlists/create";
        var pairs = new[]
        {
            new KeyValuePair<string, string>("title", title),
            new KeyValuePair<string, string>("visibility", visibility),
        };
        var body = await SendApiMutationAsync(HttpMethod.Post, path, () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
        return DeserializeResult<Playlist>(body, path);
    }

    /// <summary>Rename an own playlist. <paramref name="title"/> is sent as the reference's <c>value</c> field.</summary>
    public async Task RenamePlaylistAsync(string uid, string kind, string title, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Playlist kind is required.", nameof(kind));
        title = (title ?? "").Trim();
        if (title.Length == 0) throw new ArgumentException("Playlist title is required.", nameof(title));
        if (title.Length > 100) title = title[..100];
        var path = $"/users/{Esc(uid)}/playlists/{Esc(kind)}/name";
        var pairs = new[] { new KeyValuePair<string, string>("value", title) };
        await SendApiMutationAsync(HttpMethod.Post, path, () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
    }

    /// <summary>Delete an own playlist.</summary>
    public async Task DeletePlaylistAsync(string uid, string kind, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Playlist kind is required.", nameof(kind));
        var path = $"/users/{Esc(uid)}/playlists/{Esc(kind)}/delete";
        await SendApiMutationAsync(HttpMethod.Post, path, () => null, ct).ConfigureAwait(false);
    }

    private async Task ChangePlaylistAsync(string uid, string kind, long revision, string diff, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("User uid is required.", nameof(uid));
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Playlist kind is required.", nameof(kind));
        if (revision < 0) throw new ArgumentOutOfRangeException(nameof(revision));
        var path = $"/users/{Esc(uid)}/playlists/{Esc(kind)}/change";
        var pairs = new[]
        {
            new KeyValuePair<string, string>("kind", kind),
            new KeyValuePair<string, string>("revision", revision.ToString(CultureInfo.InvariantCulture)),
            new KeyValuePair<string, string>("diff", diff),
        };
        await SendApiMutationAsync(HttpMethod.Post, path, () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
    }

    /// <summary>Append one track at the end of an own playlist (revision-sensitive change diff).</summary>
    public Task InsertPlaylistTrackAsync(string uid, string kind, string trackId, string albumId, int at, long revision, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(trackId)) throw new ArgumentException("Track id is required.", nameof(trackId));
        if (string.IsNullOrWhiteSpace(albumId)) throw new ArgumentException("Album id is required.", nameof(albumId));
        if (at < 0) throw new ArgumentOutOfRangeException(nameof(at));
        var diff = JsonSerializer.Serialize(new[]
        {
            new { op = "insert", at, tracks = new[] { new { id = trackId, albumId } } },
        });
        return ChangePlaylistAsync(uid, kind, revision, diff, ct);
    }

    /// <summary>Remove the inclusive index range [from, to] from an own playlist.</summary>
    public Task DeletePlaylistTrackAsync(string uid, string kind, int from, int to, long revision, CancellationToken ct = default)
    {
        if (from < 0 || to < from) throw new ArgumentOutOfRangeException(nameof(from));
        var diff = JsonSerializer.Serialize(new[] { new { op = "delete", from, to } });
        return ChangePlaylistAsync(uid, kind, revision, diff, ct);
    }

    // ------------------------------------------------------------------
    // Personalized recommendations: similar tracks
    // ------------------------------------------------------------------

    /// <summary>GET /tracks/{id}/similar → {track, similarTracks}. Unlocked by the recommendations opt-in.</summary>
    public async Task<List<Track>> GetSimilarTracksAsync(string trackId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(trackId)) throw new ArgumentException("Track id is required.", nameof(trackId));
        var path = $"/tracks/{Esc(trackId)}/similar";
        var body = await SendApiAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false);
        var el = GetResultElement(body, path);
        if (el.ValueKind == JsonValueKind.Array)
            return el.Deserialize<List<Track>>(YandexJson.Options) ?? new List<Track>();
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in new[] { "similarTracks", "similar-tracks", "tracks" })
            {
                if (el.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array)
                    return arr.Deserialize<List<Track>>(YandexJson.Options) ?? new List<Track>();
            }
        }
        return new List<Track>();
    }

    // ------------------------------------------------------------------
    // Listening activity (opt-in): one compact /play-audio report per finished/skipped track
    // ------------------------------------------------------------------

    /// <summary>
    /// Send one minimal playback report. Returns false without any network I/O unless the
    /// listening-activity switch is enabled and the required fields are present.
    /// </summary>
    public async Task<bool> ReportPlaybackAsync(PlaybackReport report, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (!Features.ListeningActivity) return false;
        if (string.IsNullOrWhiteSpace(report.TrackId) || string.IsNullOrWhiteSpace(report.AlbumId) ||
            string.IsNullOrWhiteSpace(report.Uid) || string.IsNullOrWhiteSpace(_token)) return false;

        var timestamp = report.Timestamp.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var pairs = new List<KeyValuePair<string, string>>
        {
            new("track-id", report.TrackId),
            new("from-cache", report.FromCache ? "true" : "false"),
            new("from", report.From),
            new("play-id", report.PlayId),
            new("uid", report.Uid),
            new("timestamp", timestamp),
            new("track-length-seconds", report.TrackLengthSeconds.ToString(CultureInfo.InvariantCulture)),
            new("total-played-seconds", report.TotalPlayedSeconds.ToString("0.###", CultureInfo.InvariantCulture)),
            new("end-position-seconds", report.EndPositionSeconds.ToString("0.###", CultureInfo.InvariantCulture)),
            new("album-id", report.AlbumId),
            new("client-now", timestamp),
        };
        if (!string.IsNullOrWhiteSpace(report.PlaylistId)) pairs.Add(new("playlist-id", report.PlaylistId!));
        await SendApiMutationAsync(HttpMethod.Post, "/play-audio", () => new FormUrlEncodedContent(pairs), ct).ConfigureAwait(false);
        return true;
    }

    // ------------------------------------------------------------------
    // Parsing helpers (tolerant to list / {result:[…]} / {items:[…]} shapes)
    // ------------------------------------------------------------------

    private static string? ReadId(JsonElement item)
    {
        foreach (var key in new[] { "id", "trackId", "albumId", "artistId", "uuid", "playlistUuid" })
        {
            if (!item.TryGetProperty(key, out var v)) continue;
            var id = v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null;
            if (!string.IsNullOrWhiteSpace(id)) return id;
        }
        return null;
    }

    private static List<T> ReadList<T>(string body, string path)
    {
        var el = GetResultElement(body, path);
        if (el.ValueKind == JsonValueKind.Array)
            return el.Deserialize<List<T>>(YandexJson.Options) ?? new List<T>();
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in new[] { "items", "playlists", "albums", "artists", "tracks" })
            {
                if (el.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array)
                    return arr.Deserialize<List<T>>(YandexJson.Options) ?? new List<T>();
            }
        }
        return new List<T>();
    }
}
