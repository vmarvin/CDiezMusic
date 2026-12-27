using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

/// <summary>Offline coverage for the explicit opt-in server sync, recommendations and listening activity.</summary>
internal static class OptionalFeatureTests
{
    private static readonly ServerFeatureAccess NoFeatures = new();
    private static readonly ServerFeatureAccess SyncOnly = new() { ServerSync = true };
    private static readonly ServerFeatureAccess RecOnly = new() { Recommendations = true };
    private static readonly ServerFeatureAccess ListenOnly = new() { ListeningActivity = true };
    private static readonly ServerFeatureAccess AllFeatures = new() { ServerSync = true, Recommendations = true, ListeningActivity = true };

    public static Task PolicyGating()
    {
        var api = EndpointPolicy.ApiHost;

        // The strict default is unchanged: every optional endpoint is blocked.
        T.Assert(!EndpointPolicy.Evaluate("GET", api, "/tracks/1/similar").Allowed, "similar denied by default");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/play-audio").Allowed, "play-audio denied by default");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/users/1/likes/tracks/add-multiple").Allowed, "like mutation denied by default");
        T.Assert(!EndpointPolicy.Evaluate("GET", api, "/users/1/playlists/list").Allowed, "own playlist list denied by default");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/albums").Allowed, "album batch denied by default");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/artists").Allowed, "artist batch denied by default");

        // Recommendations unlock only /tracks/{id}/similar.
        T.Assert(EndpointPolicy.Evaluate("GET", api, "/tracks/1/similar", RecOnly).Allowed, "similar allowed with recommendations");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/play-audio", RecOnly).Allowed, "play-audio still denied with recommendations only");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/users/1/likes/tracks/add-multiple", RecOnly).Allowed, "likes still denied with recommendations only");
        T.Assert(EndpointPolicy.EvaluateUrl("GET", new Uri("https://api.music.yandex.net/tracks/1/similar"), RecOnly).Allowed, "URL overload carries features");

        // Server sync unlocks the like mutations + read batches + own playlist list.
        foreach (var path in new[]
                 {
                     "/users/1/likes/tracks/add-multiple", "/users/1/likes/tracks/remove",
                     "/users/1/likes/albums/add-multiple", "/users/1/likes/artists/remove",
                     "/users/1/likes/playlists/add-multiple", "/users/1/likes/playlists/remove",
                     "/users/1/playlists/list", "/users/1/playlists/list/kinds",
                 })
        {
            var allowed = path.EndsWith("/kinds", StringComparison.Ordinal)
                ? EndpointPolicy.Evaluate("GET", api, "/users/1/playlists/list", SyncOnly).Allowed
                : EndpointPolicy.Evaluate(path.Contains("/likes/") ? "POST" : "GET", api, path, SyncOnly).Allowed;
            T.Assert(allowed, "server sync allows " + path);
        }
        T.Assert(EndpointPolicy.Evaluate("POST", api, "/albums", SyncOnly).Allowed, "album batch allowed with sync");
        T.Assert(EndpointPolicy.Evaluate("POST", api, "/artists", SyncOnly).Allowed, "artist batch allowed with sync");
        T.Assert(EndpointPolicy.Evaluate("GET", api, "/playlists", SyncOnly).Allowed, "playlist batch read allowed with sync");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/play-audio", SyncOnly).Allowed, "play-audio denied with sync only");
        T.Assert(!EndpointPolicy.Evaluate("GET", api, "/tracks/1/similar", SyncOnly).Allowed, "similar denied with sync only");
        // Own-playlist editing is unlocked by the same explicit server-sync opt-in.
        foreach (var path in new[]
                 {
                     "/users/1/playlists/create", "/users/1/playlists/12/name", "/users/1/playlists/12/visibility",
                     "/users/1/playlists/12/delete", "/users/1/playlists/12/change",
                 })
        {
            T.Assert(!EndpointPolicy.Evaluate("POST", api, path).Allowed, "playlist edit denied by default: " + path);
            T.Assert(EndpointPolicy.Evaluate("POST", api, path, SyncOnly).Allowed, "playlist edit allowed with sync: " + path);
        }
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/users/1/playlists/12/change", RecOnly).Allowed, "playlist edit still denied with recommendations only");
        T.Assert(!EndpointPolicy.Evaluate("DELETE", api, "/users/1/playlists/12", AllFeatures).Allowed, "undeclared DELETE playlist still denied");

        // Listening activity unlocks only /play-audio.
        T.Assert(EndpointPolicy.Evaluate("POST", api, "/play-audio", ListenOnly).Allowed, "play-audio allowed with listening opt-in");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/plays", ListenOnly).Allowed, "plays still denied");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/streams/progress/sync", ListenOnly).Allowed, "progress still denied");
        T.Assert(!EndpointPolicy.Evaluate("POST", api, "/music-history", ListenOnly).Allowed, "history still denied");
        T.Assert(EndpointPolicy.Evaluate("POST", api, "/play-audio", AllFeatures).Allowed, "all features allow play-audio");

        // Even with every opt-in enabled, the original telemetry/ads/rotor-feedback set stays blocked.
        foreach (var (method, path) in new[]
                 {
                     ("POST", "/account/app-metrica-events"), ("POST", "/account/mark-received-app-metrica-events"),
                     ("POST", "/plays"), ("POST", "/after-track"), ("POST", "/ads/save-ads"),
                     ("POST", "/search/feedback"), ("POST", "/search/suggestions/q2v/feedback"),
                     ("POST", "/rotor/station/genre:pop/feedback"), ("POST", "/rotor/session/abc/feedback"),
                     ("POST", "/streams/progress/sync"), ("GET", "/music-history"), ("POST", "/music-history"),
                     ("GET", "/account/experiments"), ("POST", "/queues"), ("GET", "/queues"),
                     ("POST", "/users/1/playlists/12/cover"), ("DELETE", "/users/1/playlists/12"),
                     ("GET", "/landing3"), ("GET", "/tracks/1/lyrics"), ("GET", "/library/all-ids"),
                 })
        {
            T.Assert(!EndpointPolicy.Evaluate(method, api, path, AllFeatures).Allowed, "still denied in opt-in mode: " + method + " " + path);
        }
        return Task.CompletedTask;
    }

    public static async Task SettingsDefaults()
    {
        var s = new AppSettings();
        T.Assert(!s.ServerSyncEnabled && !s.RecommendationsEnabled && !s.ListeningActivityEnabled && !s.ServerSyncInitialized, "all opt-in switches default to off");
        T.Assert(!new ServerFeatureAccess().AnyEnabled, "default feature access is empty");
        T.Assert(!ServerFeatureAccess.FromSettings(s, signedIn: true).AnyEnabled, "no permission without a switch");
        s.ServerSyncEnabled = true;
        s.RecommendationsEnabled = true;
        s.ListeningActivityEnabled = true;
        s.ServerSyncInitialized = true;
        s.Normalize();
        T.Assert(s.ServerSyncEnabled && s.RecommendationsEnabled && s.ListeningActivityEnabled && s.ServerSyncInitialized, "valid opt-ins survive normalization");
        var access = ServerFeatureAccess.FromSettings(s, signedIn: true);
        T.Assert(access.ServerSync && access.Recommendations && access.ListeningActivity, "signed-in access mirrors settings");
        T.Assert(!ServerFeatureAccess.FromSettings(s, signedIn: false).AnyEnabled, "no optional permission without a session");

        s.RecommendationsEnabled = false;
        s.Normalize();
        T.Assert(!s.ListeningActivityEnabled, "listening activity depends on recommendations");
        s.RecommendationsEnabled = true;
        s.ListeningActivityEnabled = true;
        s.ServerSyncEnabled = false;
        s.Normalize();
        T.Assert(!s.ServerSyncInitialized, "initial-merge marker is cleared when sync is off");
        T.Assert(s.ListeningActivityEnabled, "listening remains valid when only sync is off");

        var path = Path.Combine(T.Tmp("opt-settings"), "settings.json");
        var store = new SettingsStore(path);
        store.Current = s;
        store.Save();
        var loaded = new SettingsStore(path).Load();
        T.Assert(loaded.RecommendationsEnabled && loaded.ListeningActivityEnabled && !loaded.ServerSyncEnabled, "opt-in switches roundtrip through settings.json");
        await Task.CompletedTask;
    }

    public static async Task ServerSyncAndPlaylists()
    {
        const string track10 = "{\"id\":\"10\",\"title\":\"Server Track Ten\",\"durationMs\":180000,\"artists\":[{\"id\":\"30\",\"name\":\"Server Artist\"}],\"albums\":[{\"id\":\"20\",\"title\":\"Server Album\"}]}";
        const string album20 = "{\"id\":\"20\",\"title\":\"Server Album\",\"artists\":[{\"id\":\"30\",\"name\":\"Server Artist\"}]}";
        const string artist30 = "{\"id\":\"30\",\"name\":\"Server Artist\"}";
        const string playlistSrv = "{\"playlistUuid\":\"srv-uuid-1\",\"uid\":\"555\",\"kind\":\"777\",\"title\":\"Server Saved Playlist\",\"owner\":{\"uid\":\"555\",\"name\":\"Owner\"},\"trackCount\":5}";
        const string playlistOwn = "{\"playlistUuid\":\"own-uuid-1\",\"uid\":\"555\",\"kind\":\"888\",\"title\":\"My Own Playlist\",\"owner\":{\"uid\":\"555\",\"name\":\"Owner\"},\"trackCount\":12}";

        var handler = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            var method = req.Method.Method;
            if (method == "GET" && path == "/users/555/likes/tracks")
                return FakeResponses.Json("{\"result\":{\"library\":{\"uid\":555,\"revision\":42,\"tracks\":[{\"id\":\"10\",\"albumId\":\"20\",\"timestamp\":\"2026-01-01T00:00:00+00:00\"}]}}}");
            if (method == "POST" && path == "/tracks")
                return FakeResponses.Json("{\"result\":[" + track10 + "]}");
            if (method == "GET" && path == "/users/555/likes/albums")
                return FakeResponses.Json("{\"result\":[{\"id\":\"20\",\"timestamp\":\"2026-01-01T00:00:00+00:00\"}]}");
            if (method == "POST" && path == "/albums")
                return FakeResponses.Json("{\"result\":[" + album20 + "]}");
            if (method == "GET" && path == "/users/555/likes/artists")
                return FakeResponses.Json("{\"result\":[" + artist30 + "]}");
            if (method == "GET" && path == "/users/555/likes/playlists")
                return FakeResponses.Json("{\"result\":[{\"playlist\":" + playlistSrv + ",\"timestamp\":\"2026-01-01T00:00:00+00:00\"}]}");
            if (method == "GET" && path == "/users/555/playlists/list")
                return FakeResponses.Json("[" + playlistOwn + "]");
            if (method == "POST" && path.Contains("/likes/", StringComparison.Ordinal))
                return FakeResponses.Json("{\"result\":{\"revision\":43}}");
            return FakeResponses.Status(404, "{\"error\":\"unexpected " + method + " " + path + "\"}");
        });
        var audit = new AuditLog();
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit, new ServerFeatureAccess { ServerSync = true });
        client.Token = "sync-token";

        var dir = T.Tmp("sync-library");
        var libraryPath = Path.Combine(dir, "library.json");
        var localPath = Path.Combine(dir, "local.wav");
        var library = new LocalLibrary(libraryPath);
        library.AddLikedTrack(new Track { Id = "999", Title = "Local Track", Albums = { new Album { Id = "888" } }, Artists = { new Artist { Id = "30", Name = "Server Artist" } } });
        library.AddAlbum(new Album { Id = "777", Title = "Local Album" });
        library.AddArtist(new Artist { Id = "666", Name = "Local Artist" });
        library.AddPlaylist(new Playlist { PlaylistUuid = "local-uuid", Uid = "555", Kind = "999", Title = "Local Saved Playlist", Owner = new Owner { Uid = "555" } });
        library.AddLocalAudioFile(localPath, "Local file");
        T.Equal(1, library.LocalAudioFileCount, "local audio registered before sync");

        var service = new ServerSyncService(client);
        var summary = await service.SyncAsync("555", library, pushLocalFirst: true);
        T.Equal(1, summary.PushedTracks, "initial merge pushed local track");
        T.Equal(1, summary.PushedAlbums, "initial merge pushed local album");
        T.Equal(1, summary.PushedArtists, "initial merge pushed local artist");
        T.Equal(1, summary.PushedPlaylists, "initial merge pushed local saved playlist");
        T.Equal(1, summary.LikedTracks, "server liked tracks count");
        T.Equal(1, summary.LikedAlbums, "server liked albums count");
        T.Equal(1, summary.LikedArtists, "server liked artists count");
        T.Equal(1, summary.SavedPlaylists, "server saved playlists count");
        T.Equal(1, summary.OwnedPlaylists, "server own playlists count");

        var export = library.Export();
        T.Equal(1, export.LikedTracks.Count, "local likes replaced by server snapshot");
        T.Equal("10", export.LikedTracks[0].Id, "server track stored");
        T.Equal("Server Track Ten", export.LikedTracks[0].Title, "server track metadata stored");
        T.Equal(1, export.SavedAlbums.Count, "local albums replaced by server snapshot");
        T.Equal("20", export.SavedAlbums[0].Id, "server album stored");
        T.Equal(1, export.SavedArtists.Count, "local artists replaced by server snapshot");
        T.Equal("30", export.SavedArtists[0].Id, "server artist stored");
        T.Equal(1, export.SavedPlaylists.Count, "local saved playlists replaced");
        T.Equal("srv-uuid-1", export.SavedPlaylists[0].PlaylistUuid, "server saved playlist stored");
        T.Equal(1, export.OwnedPlaylists.Count, "own playlists stored separately");
        T.Equal("own-uuid-1", export.OwnedPlaylists[0].PlaylistUuid, "own playlist parsed from bare list");
        T.Equal(1, export.LocalAudioFiles.Count, "local audio files preserved by sync");

        var push = handler.Requests.Where(r => r.Method == "POST" && r.Url.Contains("/likes/", StringComparison.Ordinal) && r.Url.Contains("add-multiple", StringComparison.Ordinal)).ToList();
        T.Equal(4, push.Count, "one add-multiple per favorite type during initial merge");
        var pushBodies = push.Select(r => WebUtility.UrlDecode(r.Body ?? "")).ToList();
        T.Assert(pushBodies.Any(b => b.Contains("track-ids=999:888", StringComparison.Ordinal)), "track like uses composite trackId:albumId");
        T.Assert(pushBodies.Any(b => b.Contains("album-ids=777", StringComparison.Ordinal)), "album like pushed");
        T.Assert(pushBodies.Any(b => b.Contains("artist-ids=666", StringComparison.Ordinal)), "artist like pushed");
        T.Assert(pushBodies.Any(b => b.Contains("playlist-ids=555:999", StringComparison.Ordinal)), "saved playlist like uses ownerUid:kind");
        T.Assert(push.All(r => r.Authorization == "OAuth sync-token"), "mutations carry OAuth token");
        T.Assert(push.All(r => r.HeaderNames.Contains("X-Yandex-Music-Client")), "server-sync mutations carry fixed client-version header");
        T.Assert(push.All(r => !r.HeaderNames.Contains("X-Yandex-Music-Device")), "no device header on sync writes");
        T.Assert(handler.Requests.Any(r => r.Method == "GET" && r.Url.EndsWith("/users/555/playlists/list", StringComparison.Ordinal) && r.Authorization == "OAuth sync-token"), "own playlist list fetched with auth");
        T.Assert(handler.Requests.Any(r => r.Method == "POST" && r.Url.EndsWith("/albums", StringComparison.Ordinal)), "album refs resolved through batch");
        T.Assert(handler.Requests.Any(r => r.Method == "POST" && r.Url.EndsWith("/artists", StringComparison.Ordinal)) == false, "full artist likes need no extra batch");
        T.Assert(audit.Entries.All(e => e.Allowed && !e.Blocked), "all sync requests allowed by extended policy");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("sync-token", StringComparison.Ordinal)), "token never appears in audit");
        T.Assert(audit.Entries.All(e => e.Path != "/play-audio"), "server sync does not report playback");

        // Server-first toggles: the local library changes only after the server confirms.
        var toggleDir = T.Tmp("sync-toggle");
        var toggleLibrary = new LocalLibrary(Path.Combine(toggleDir, "library.json"));
        var toggleHandler = new FakeHandler(req =>
        {
            if (req.Method.Method == "POST" && req.RequestUri!.AbsolutePath.Contains("/likes/", StringComparison.Ordinal))
                return FakeResponses.Json("{\"result\":{\"revision\":100}}");
            return FakeResponses.Status(500, "{}");
        });
        using var toggleClient = new YandexMusicClient(toggleHandler, ProxyInfo.Direct(), new AuditLog(), new ServerFeatureAccess { ServerSync = true });
        toggleClient.Token = "toggle-token";
        var toggleService = new ServerSyncService(toggleClient);
        var newTrack = new Track { Id = "42", Title = "Toggle Track", Albums = { new Album { Id = "43" } } };
        var liked = await toggleService.ToggleTrackSavedAsync("555", toggleLibrary, newTrack);
        T.Assert(liked && toggleLibrary.IsTrackLiked("42"), "server success then local like");
        var addReq = toggleHandler.Requests.Last();
        T.Assert(addReq.Url.EndsWith("/users/555/likes/tracks/add-multiple", StringComparison.Ordinal), "toggle uses add-multiple");
        T.Assert(WebUtility.UrlDecode(addReq.Body ?? "").Contains("track-ids=42:43", StringComparison.Ordinal), "toggle sends composite track id");
        T.Assert(addReq.Authorization == "OAuth toggle-token" && addReq.HeaderNames.Contains("X-Yandex-Music-Client"), "toggle mutation headers");

        var removed = await toggleService.ToggleTrackSavedAsync("555", toggleLibrary, newTrack);
        T.Assert(!removed && !toggleLibrary.IsTrackLiked("42"), "server success then local unlike");
        T.Assert(toggleHandler.Requests.Last().Url.EndsWith("/users/555/likes/tracks/remove", StringComparison.Ordinal), "unlike uses remove");

        // Failure path: server 500 leaves local state untouched.
        var failing = new FakeHandler(_ => FakeResponses.Status(500, "{\"error\":\"boom\"}"));
        using var failClient = new YandexMusicClient(failing, ProxyInfo.Direct(), new AuditLog(), new ServerFeatureAccess { ServerSync = true });
        failClient.Token = "fail-token";
        var failLibrary = new LocalLibrary(Path.Combine(T.Tmp("sync-fail"), "library.json"));
        var ex = await T.ThrowsAsync<YandexApiException>(() => new ServerSyncService(failClient).ToggleTrackSavedAsync("555", failLibrary, newTrack), "server failure throws");
        T.Equal(500, ex.StatusCode, "server failure status preserved");
        T.Assert(!failLibrary.IsTrackLiked("42"), "local library unchanged after server failure");

        // Playlist like uses ownerUid:kind; own playlists are never written as likes by sync.
        var plLibrary = new LocalLibrary(Path.Combine(T.Tmp("sync-playlist"), "library.json"));
        var pl = new Playlist { PlaylistUuid = "u-1", Uid = "555", Kind = "13", Title = "Pl", Owner = new Owner { Uid = "555" } };
        var plLiked = await toggleService.TogglePlaylistSavedAsync("555", plLibrary, pl);
        T.Assert(plLiked && plLibrary.IsPlaylistSaved("u-1"), "playlist saved locally after server confirmation");
        T.Assert(WebUtility.UrlDecode(toggleHandler.Requests.Last().Body ?? "").Contains("playlist-ids=555:13", StringComparison.Ordinal), "playlist like id is ownerUid:kind");
        T.Equal("555:13", ServerSyncService.PlaylistLikeId(pl), "playlist like id helper");
    }

    /// <summary>
    /// Own-playlist editing (opt-in server sync): create/rename/delete, add/remove tracks with
    /// fresh revision + one 412 retry, server-first local updates, own-only guard. All requests
    /// go to an in-memory fake transport; no real account is touched.
    /// </summary>
    public static async Task ServerPlaylistEditing()
    {
        var dir = T.Tmp("sync-playlist-edit");
        var library = new LocalLibrary(Path.Combine(dir, "library.json"));
        var trackA = new Track { Id = "100", Title = "Track A", Albums = { new Album { Id = "1000", Title = "Album A" } } };
        var trackB = new Track { Id = "200", Title = "Track B", Albums = { new Album { Id = "2000", Title = "Album B" } } };
        var trackC = new Track { Id = "300", Title = "Track C", Albums = { new Album { Id = "3000", Title = "Album C" } } };
        var owned = new Playlist { PlaylistUuid = "u-12", Uid = "555", Kind = "12", Title = "My Mix", Revision = 5, Owner = new Owner { Uid = "555", Name = "Me" } };
        owned.TrackEntries.Add(new PlaylistTrackEntry { Id = "100", Track = trackA });
        owned.TrackEntries.Add(new PlaylistTrackEntry { Id = "200", Track = trackB });
        var saved = new Playlist { PlaylistUuid = "u-99", Uid = "999", Kind = "7", Title = "Someone Else", Owner = new Owner { Uid = "999", Name = "Other" } };
        library.ReplaceFavorites(new[] { trackA }, Array.Empty<Album>(), Array.Empty<Artist>(), new[] { saved }, new[] { owned });

        var tracks = new List<(string Id, string AlbumId)> { ("100", "1000"), ("200", "2000") };
        long revision = 5;
        var title = "My Mix";
        var failNextChange = false;
        var failRename = false;
        var changeCount = 0;
        var createCount = 0;
        var deleted = false;

        string PlaylistJson(string kind, string uuid, string playlistTitle, long rev)
        {
            var sb = new StringBuilder();
            sb.Append("{\"result\":{\"playlistUuid\":\"").Append(uuid).Append("\",\"uid\":\"555\",\"kind\":\"").Append(kind)
              .Append("\",\"title\":\"").Append(playlistTitle).Append("\",\"revision\":").Append(rev)
              .Append(",\"trackCount\":").Append(tracks.Count).Append(",\"visibility\":\"private\",\"owner\":{\"uid\":\"555\",\"name\":\"Me\"},\"tracks\":[");
            for (var i = 0; i < tracks.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":\"").Append(tracks[i].Id).Append("\",\"track\":{\"id\":\"").Append(tracks[i].Id)
                  .Append("\",\"title\":\"Track ").Append(tracks[i].Id).Append("\",\"albums\":[{\"id\":\"").Append(tracks[i].AlbumId)
                  .Append("\",\"title\":\"Album\"}]}}");
            }
            sb.Append("]}}");
            return sb.ToString();
        }

        static Dictionary<string, string> ParseForm(string? body)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in (body ?? "").Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                if (eq < 0) continue;
                result[Uri.UnescapeDataString(pair[..eq].Replace('+', ' '))] = Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            }
            return result;
        }

        var handler = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            var method = req.Method.Method;
            if (method == "GET" && path == "/users/555/playlists/12")
                return deleted ? FakeResponses.Status(404) : FakeResponses.Json(PlaylistJson("12", "u-12", title, revision));
            if (method == "POST" && path == "/users/555/playlists/create")
            {
                createCount++;
                var form = ParseForm(req.Content?.ReadAsStringAsync().GetAwaiter().GetResult());
                return FakeResponses.Json("{\"result\":{\"playlistUuid\":\"u-14\",\"uid\":\"555\",\"kind\":\"14\",\"title\":\"" +
                                          (form.GetValueOrDefault("title") ?? "") + "\",\"revision\":1,\"visibility\":\"" +
                                          (form.GetValueOrDefault("visibility") ?? "private") + "\",\"owner\":{\"uid\":\"555\",\"name\":\"Me\"},\"tracks\":[]}}");
            }
            if (method == "POST" && path == "/users/555/playlists/12/name")
            {
                if (failRename) return FakeResponses.Status(500, "{\"error\":\"rename rejected\"}");
                var form = ParseForm(req.Content?.ReadAsStringAsync().GetAwaiter().GetResult());
                title = form.GetValueOrDefault("value") ?? title;
                return FakeResponses.Json(PlaylistJson("12", "u-12", title, revision));
            }
            if (method == "POST" && path == "/users/555/playlists/12/delete")
            {
                deleted = true;
                return FakeResponses.Json("{\"result\":\"ok\"}");
            }
            if (method == "POST" && path == "/users/555/playlists/12/change")
            {
                changeCount++;
                if (failNextChange)
                {
                    failNextChange = false;
                    return FakeResponses.Status(412, "{\"error\":\"revision mismatch\"}");
                }
                var form = ParseForm(req.Content?.ReadAsStringAsync().GetAwaiter().GetResult());
                using var diff = JsonDocument.Parse(form["diff"]);
                foreach (var op in diff.RootElement.EnumerateArray())
                {
                    var kind = op.GetProperty("op").GetString();
                    if (kind == "insert")
                    {
                        var at = op.GetProperty("at").GetInt32();
                        foreach (var tr in op.GetProperty("tracks").EnumerateArray())
                        {
                            var id = tr.GetProperty("id").GetString() ?? "";
                            var albumId = tr.GetProperty("albumId").GetString() ?? "";
                            tracks.Insert(Math.Min(at, tracks.Count), (id, albumId));
                        }
                    }
                    else if (kind == "delete")
                    {
                        var from = op.GetProperty("from").GetInt32();
                        var to = op.GetProperty("to").GetInt32();
                        for (var i = Math.Min(to, tracks.Count - 1); i >= from; i--) tracks.RemoveAt(i);
                    }
                }
                revision++;
                return FakeResponses.Json(PlaylistJson("12", "u-12", title, revision));
            }
            return FakeResponses.Status(404, "{\"error\":\"unexpected \"}");
        });
        var audit = new AuditLog();
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit, new ServerFeatureAccess { ServerSync = true });
        client.Token = "edit-token";
        var service = new ServerSyncService(client);

        // Create: private by default, added to local own playlists.
        var created = await service.CreateOwnedPlaylistAsync("555", library, "Road Trip", "private");
        T.Equal("14", created.Kind, "create returns server kind");
        T.Equal("Road Trip", created.Title, "create returns server title");
        T.Equal(2, library.OwnedPlaylists.Count, "created playlist added locally");
        T.Assert(library.OwnedPlaylists.Any(p => p.Kind == "14" && p.Title == "Road Trip"), "new own playlist stored");
        T.Equal(1, createCount, "create request sent once");
        var createReq = handler.Requests.Last();
        T.Assert(createReq.Url.EndsWith("/users/555/playlists/create", StringComparison.Ordinal), "create endpoint used");
        T.Assert((createReq.Body ?? "").Contains("title=Road+Trip", StringComparison.Ordinal) && (createReq.Body ?? "").Contains("visibility=private", StringComparison.Ordinal), "create form fields");
        T.Assert(createReq.Authorization == "OAuth edit-token" && createReq.HeaderNames.Contains("X-Yandex-Music-Client"), "create is authenticated and carries fixed client header");
        T.Assert(!createReq.HeaderNames.Contains("X-Yandex-Music-Device"), "create has no device header");

        // Rename: server first, then local title.
        var pl12 = library.OwnedPlaylists.First(p => p.Kind == "12");
        var renamed = await service.RenameOwnedPlaylistAsync("555", library, pl12, "Renamed Mix");
        T.Assert(renamed, "rename returns true");
        T.Equal("Renamed Mix", library.OwnedPlaylists.First(p => p.Kind == "12").Title, "local title updated after rename");
        var renameReq = handler.Requests.Last();
        T.Assert(renameReq.Url.EndsWith("/users/555/playlists/12/name", StringComparison.Ordinal), "rename endpoint used");
        T.Assert((renameReq.Body ?? "").Contains("value=Renamed+Mix", StringComparison.Ordinal), "rename sends value field");
        T.Assert(audit.Entries.All(e => e.Allowed && !e.Blocked), "playlist edits allowed by opt-in policy");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("edit-token", StringComparison.Ordinal)), "token never appears in audit");

        // Add: fresh revision 5, insert at the end, local detail refreshed.
        var added = await service.AddTrackToOwnedPlaylistAsync("555", library, pl12, trackC);
        T.Assert(added, "track added");
        T.Equal(3, tracks.Count, "server tracks after add");
        T.Equal("300", tracks[2].Id, "new track appended on server");
        var afterAdd = library.OwnedPlaylists.First(p => p.Kind == "12");
        T.Equal(3, afterAdd.Tracks.Count, "local detail refreshed after add");
        T.Equal("300", afterAdd.Tracks[2].Id, "local track appended");
        var changeReq = handler.Requests.Last(r => r.Url.EndsWith("/users/555/playlists/12/change", StringComparison.Ordinal));
        T.Assert((changeReq.Body ?? "").Contains("kind=12", StringComparison.Ordinal) && (changeReq.Body ?? "").Contains("revision=5", StringComparison.Ordinal), "change sends kind and fresh revision");
        T.Assert((changeReq.Body ?? "").Contains("insert", StringComparison.Ordinal) && (changeReq.Body ?? "").Contains("albumId", StringComparison.Ordinal) && (changeReq.Body ?? "").Contains("300", StringComparison.Ordinal), "insert diff has id and albumId");
        T.Assert(changeReq.Authorization == "OAuth edit-token" && changeReq.HeaderNames.Contains("X-Yandex-Music-Client"), "change mutation headers");

        // Duplicate add: no change request, returns false.
        var changesBefore = changeCount;
        var duplicate = await service.AddTrackToOwnedPlaylistAsync("555", library, pl12, trackC);
        T.Assert(!duplicate, "duplicate add returns false");
        T.Equal(changesBefore, changeCount, "duplicate add sends no change");
        T.Equal(3, library.OwnedPlaylists.First(p => p.Kind == "12").Tracks.Count, "duplicate leaves local tracks");

        // Remove track 100: fresh revision 6, delete range [0,0].
        var removed = await service.RemoveTrackFromOwnedPlaylistAsync("555", library, pl12, trackA);
        T.Assert(removed, "track removed");
        T.Equal(2, tracks.Count, "server tracks after remove");
        T.Equal("200", tracks[0].Id, "first track removed on server");
        T.Equal(2, library.OwnedPlaylists.First(p => p.Kind == "12").Tracks.Count, "local detail refreshed after remove");
        T.Assert((handler.Requests.Last(r => r.Url.EndsWith("/change", StringComparison.Ordinal)).Body ?? "").Contains("revision=6", StringComparison.Ordinal), "remove uses fresh revision");

        // Stale revision: first change returns 412, service re-reads and retries once.
        failNextChange = true;
        var changesBeforeRetry = changeCount;
        var retried = await service.RemoveTrackFromOwnedPlaylistAsync("555", library, pl12, trackB);
        T.Assert(retried, "remove succeeds after 412 retry");
        T.Equal(changesBeforeRetry + 2, changeCount, "412 triggers exactly one retry");
        T.Equal(1, tracks.Count, "server tracks after retry");
        T.Equal("300", tracks[0].Id, "remaining track is 300");
        T.Equal(1, library.OwnedPlaylists.First(p => p.Kind == "12").Tracks.Count, "local state matches retried remove");
        // Server-first failure on rename: local title unchanged, exception surfaced.
        failRename = true;
        var beforeFail = library.OwnedPlaylists.First(p => p.Kind == "12").Title;
        var ex = await T.ThrowsAsync<YandexApiException>(() => service.RenameOwnedPlaylistAsync("555", library, pl12, "Should Not Stick"), "rename failure throws");
        T.Equal(500, ex.StatusCode, "rename failure status preserved");
        T.Equal(beforeFail, library.OwnedPlaylists.First(p => p.Kind == "12").Title, "local title unchanged after server failure");
        failRename = false;

        // Own-only guard: a saved (not owned) playlist cannot be edited.
        var requestCountBeforeGuard = handler.Requests.Count;
        await T.ThrowsAsync<InvalidOperationException>(() => service.RenameOwnedPlaylistAsync("555", library, saved, "Nope"), "non-owned playlist cannot be renamed");
        T.Equal(requestCountBeforeGuard, handler.Requests.Count, "guard fails before any network call");
        await T.ThrowsAsync<InvalidOperationException>(() => service.AddTrackToOwnedPlaylistAsync("555", library, saved, trackA), "non-owned playlist cannot receive tracks");

        // Delete: server first, then local removal.
        var deletedOk = await service.DeleteOwnedPlaylistAsync("555", library, pl12);
        T.Assert(deletedOk, "delete succeeds");
        T.Assert(library.OwnedPlaylists.All(p => p.Kind != "12"), "deleted playlist removed locally");
        T.Equal(1, library.OwnedPlaylists.Count, "only the created playlist remains");
        T.Assert(handler.Requests.Any(r => r.Method == "POST" && r.Url.EndsWith("/users/555/playlists/12/delete", StringComparison.Ordinal)), "delete endpoint used");
    }

    public static async Task RecommendationsAndListening()
    {
        // Anonymous vs authenticated feed: recommendations off means no Authorization on /feed.
        var feedHandler = new FakeHandler(req => req.RequestUri!.AbsolutePath == "/feed"
            ? FakeResponses.Json("{\"result\":{}}")
            : FakeResponses.Status(404));
        using var anonClient = new YandexMusicClient(feedHandler, ProxyInfo.Direct(), new AuditLog());
        anonClient.Token = "feed-token";
        await anonClient.GetFeedAsync(useAuth: false);
        T.Assert(feedHandler.Requests.Last().Authorization == null, "non-personalized feed is sent anonymously even when signed in");
        await anonClient.GetFeedAsync(useAuth: true);
        T.Assert(feedHandler.Requests.Last().Authorization == "OAuth feed-token", "personalized feed carries token");

        var handler = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/tracks/123/similar")
                return FakeResponses.Json("{\"result\":{\"similarTracks\":[{\"id\":\"456\",\"title\":\"Similar Track\",\"artists\":[{\"id\":\"1\",\"name\":\"Artist\"}],\"albums\":[{\"id\":\"2\",\"title\":\"Album\"}]}]}}");
            if (req.Method.Method == "POST" && path == "/play-audio")
                return FakeResponses.Json("{\"result\":\"ok\"}");
            if (path == "/feed") return FakeResponses.Json("{\"result\":{}}");
            return FakeResponses.Status(404);
        });
        var audit = new AuditLog();
        var features = new ServerFeatureAccess { Recommendations = true, ListeningActivity = true };
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit, features);
        client.Token = "rec-token";

        var similar = await client.GetSimilarTracksAsync("123");
        T.Equal(1, similar.Count, "similar tracks parsed");
        T.Equal("456", similar[0].Id, "similar track id");
        T.Equal("Similar Track", similar[0].Title, "similar track title");
        var simReq = handler.Requests.Last();
        T.Assert(simReq.Url.EndsWith("/tracks/123/similar", StringComparison.Ordinal), "similar endpoint");
        T.Assert(simReq.Authorization == "OAuth rec-token", "similar request is authenticated");
        T.Assert(!simReq.HeaderNames.Contains("X-Yandex-Music-Device"), "no device header on similar request");

        var report = new PlaybackReport
        {
            TrackId = "123", AlbumId = "2", PlaylistId = "555:7", Uid = "555",
            TrackLengthSeconds = 180, TotalPlayedSeconds = 42.5, EndPositionSeconds = 42.5, FromCache = true,
        };
        var sent = await client.ReportPlaybackAsync(report);
        T.Assert(sent, "play-audio report sent when listening opt-in is on");
        var playReq = handler.Requests.Last();
        T.Equal("POST", playReq.Method, "play-audio method");
        T.Assert(playReq.Url.EndsWith("/play-audio", StringComparison.Ordinal), "play-audio path");
        var body = WebUtility.UrlDecode(playReq.Body ?? "");
        T.Assert(body.Contains("track-id=123", StringComparison.Ordinal), "report contains track id");
        T.Assert(body.Contains("album-id=2", StringComparison.Ordinal), "report contains album id");
        T.Assert(body.Contains("uid=555", StringComparison.Ordinal), "report contains uid");
        T.Assert(body.Contains("track-length-seconds=180", StringComparison.Ordinal), "report contains track length");
        T.Assert(body.Contains("total-played-seconds=42.5", StringComparison.Ordinal), "report contains played seconds");
        T.Assert(body.Contains("from-cache=true", StringComparison.Ordinal), "report marks cached playback");
        T.Assert(playReq.Authorization == "OAuth rec-token", "play-audio carries OAuth token");
        T.Assert(playReq.HeaderNames.Contains("X-Yandex-Music-Client"), "play-audio carries fixed client header");
        T.Assert(!playReq.HeaderNames.Contains("X-Yandex-Music-Device"), "play-audio carries no device header");
        T.Assert(audit.Entries.Any(e => e.Method == "POST" && e.Path == "/play-audio" && e.Allowed), "play-audio allowed in audit");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("rec-token", StringComparison.Ordinal)), "token never in audit");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("track-id", StringComparison.Ordinal)), "form body never in audit");

        // Without the listening switch ReportPlaybackAsync returns false without any HTTP request.
        var noListen = new FakeHandler(_ => FakeResponses.Json("{\"result\":\"ok\"}"));
        using var noListenClient = new YandexMusicClient(noListen, ProxyInfo.Direct(), new AuditLog(), new ServerFeatureAccess { Recommendations = true });
        noListenClient.Token = "tok";
        T.Assert(!await noListenClient.ReportPlaybackAsync(report), "no report when listening switch is off");
        T.Equal(0, noListen.Requests.Count, "no network I/O when listening switch is off");

        // Without recommendations, similar tracks are blocked before any socket.
        var strict = new FakeHandler(_ => FakeResponses.Json("{}"));
        using var strictClient = new YandexMusicClient(strict, ProxyInfo.Direct(), new AuditLog());
        strictClient.Token = "tok";
        var blocked = await T.ThrowsAsync<EndpointBlockedException>(() => strictClient.GetSimilarTracksAsync("123"), "similar blocked in strict mode");
        T.Equal("opt-in-recommendations-disabled", blocked.Reason, "block reason identifies opt-in");
        T.Equal(0, strict.Requests.Count, "blocked similar causes no network I/O");
        T.Assert(!await strictClient.ReportPlaybackAsync(report), "strict mode never reports playback");
        T.Equal(0, strict.Requests.Count, "no network I/O for blocked playback report");

        // Recommendations alone must not unlock playback reporting.
        var recOnly = new FakeHandler(_ => FakeResponses.Json("{}"));
        using var recClient = new YandexMusicClient(recOnly, ProxyInfo.Direct(), new AuditLog(), new ServerFeatureAccess { Recommendations = true });
        recClient.Token = "tok";
        T.Assert(!await recClient.ReportPlaybackAsync(report), "recommendations alone do not allow listening reports");
        T.Equal(0, recOnly.Requests.Count, "no report without listening opt-in");

        // Strict header sanitization: hand-built X-Yandex-Music-Client is stripped unless opted in.
        var headerRec = new FakeHandler(_ => FakeResponses.Json("{}"));
        using (var ph = new PrivacyHandler(headerRec, new AuditLog()))
        using (var invoker = new HttpMessageInvoker(ph))
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.music.yandex.net/account/status");
            req.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", "YandexMusicAndroid/24023621");
            using var resp = await invoker.SendAsync(req, CancellationToken.None);
        }
        T.Assert(!headerRec.Requests[0].HeaderNames.Contains("X-Yandex-Music-Client"), "client header stripped in strict mode even on API");
        var headerRec2 = new FakeHandler(_ => FakeResponses.Json("{}"));
        using (var ph2 = new PrivacyHandler(headerRec2, new AuditLog(), new ServerFeatureAccess { ServerSync = true }))
        using (var invoker2 = new HttpMessageInvoker(ph2))
        {
            using var req2 = new HttpRequestMessage(HttpMethod.Get, "https://api.music.yandex.net/account/status");
            req2.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", "YandexMusicAndroid/24023621");
            using var resp2 = await invoker2.SendAsync(req2, CancellationToken.None);
        }
        T.Assert(headerRec2.Requests[0].HeaderNames.Contains("X-Yandex-Music-Client"), "client header retained on API in opt-in mode");
    }
}
