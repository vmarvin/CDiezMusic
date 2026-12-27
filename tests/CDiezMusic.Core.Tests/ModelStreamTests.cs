using System.Text.Json;
using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

internal static class ModelStreamTests
{
    public static Task TolerantParsing()
    {
        var trackJson = """
        {"id":123,"realId":456,"title":[{"type":"text","text":"Hello "},{"type":"text","text":"World"}],
         "durationMs":"30000","artists":[{"id":7,"name":[{"type":"text","text":"Artist"}]}],
         "albums":[{"id":9,"title":{"text":"Album"},"coverUri":"avatars.yandex.net/get-music-content/1/a/%%"}],
         "coverUri":"avatars.yandex.net/get-music-content/1/t/%%"}
        """;
        var track = YandexJson.Deserialize<Track>(trackJson)!;
        T.Equal("123", track.Id, "numeric id normalized to string");
        T.Equal("456", track.RealId, "numeric realId normalized");
        T.Equal("Hello World", track.Title, "title array concatenated");
        T.Equal(30000L, track.DurationMs, "string number accepted");
        T.Equal("7", track.Artists[0].Id, "numeric nested artist id");
        T.Equal("Artist", track.Artists[0].Name, "nested object title parsed");
        T.Equal("https://avatars.yandex.net/get-music-content/1/t/400x400", track.CoverUrl, "cover URL (400)");
        T.Assert(track.CoverUrlFor(200)!.EndsWith("/200x200", StringComparison.Ordinal), "cover URL size parameter");
        T.Equal("Artist", track.ArtistsText, "artists text");

        var truncated = YandexJson.Deserialize<Track>("""{"id":"7"}""")!;
        T.Equal("7", truncated.Id, "string id");
        T.Equal("", truncated.Title, "missing title defaults to empty");
        T.Equal(0, truncated.Artists.Count, "missing artists -> empty");
        T.Equal(0, truncated.Albums.Count, "missing albums -> empty");
        T.Assert(truncated.CoverUrl == null, "missing cover -> null");
        T.Assert(truncated.IsPlayable, "missing availability treated as playable");
        T.Assert(truncated.DurationMs == null, "missing duration -> null");

        var objectTitle = YandexJson.Deserialize<Track>("""{"title":{"text":"Obj"},"id":"x"}""")!;
        T.Equal("Obj", objectTitle.Title, "object title text parsed");

        // URL helper fallbacks.
        T.Equal("https://avatars.mds.yandex.net/x/200x200", ImageUrl.Resolve(null, "avatars.mds.yandex.net/x/%%", 200), "ogImage fallback");
        T.Equal("https://avatars.yandex.net/a/200x200", ImageUrl.Resolve("https://avatars.yandex.net/a/%%", null, 200), "absolute template size replaced");
        T.Assert(ImageUrl.Resolve(null, null) == null, "no cover -> null");
        T.Assert(ImageUrl.Resolve("", "") == null, "blank cover -> null");

        var album = YandexJson.Deserialize<AlbumDetail>("""
        {"id":5,"title":[{"type":"text","text":"Al"}],"volumes":[[{"id":1,"title":"T1"}],[{"id":2,"title":"T2"}]],
         "cover":{"uri":"avatars.yandex.net/get-music-content/2/c/%%"}}
        """)!;
        T.Equal("5", album.Id, "album numeric id");
        T.Equal("Al", album.Title, "album array title");
        T.Equal(2, album.Tracks.Count, "volumes flattened");
        T.Equal("T2", album.Tracks[1].Title, "second volume track");
        T.Equal("https://avatars.yandex.net/get-music-content/2/c/400x400", album.CoverUrl, "album cover.uri fallback");

        var playlist = YandexJson.Deserialize<PlaylistDetail>("""
        {"uid":123,"kind":"45","title":"My list","tracks":[{"id":1,"track":{"id":"10","title":"Song"}},{"id":2,"track":null}],
         "cover":{"uri":"avatars.yandex.net/get-music-user-playlist/1/%%?version=2"}}
        """)!;
        T.Equal("123", playlist.Uid, "playlist uid numeric");
        T.Equal("45", playlist.Kind, "playlist kind");
        T.Equal("123:45", playlist.Key, "playlist key");
        T.Equal(1, playlist.Tracks.Count, "null track entry skipped");
        T.Equal("Song", playlist.Tracks[0].Title, "playlist full track exposed");
        T.Assert(playlist.CoverUrl!.EndsWith("/400x400?version=2", StringComparison.Ordinal), "playlist cover query preserved");
        T.Equal(2, playlist.TrackEntries.Count, "raw track entries kept (null-track entry filtered only in Tracks)");
        return Task.CompletedTask;
    }

    public static Task SampleFiles()
    {
        var root = T.FindRepoRoot() ?? throw new SkipException("reverse-engineering/api/samples not found");
        var dir = Path.Combine(root, "reverse-engineering", "api", "samples");
        string Read(string name) => File.ReadAllText(Path.Combine(dir, name));

        static JsonElement Unwrap(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("result", out var r) ? r.Clone() : root.Clone();
        }

        var album = Unwrap(Read("album_with_tracks_summary.json")).Deserialize<AlbumDetail>(YandexJson.Options)!;
        T.Assert(album.Id.Length > 0, "album id");
        T.Assert(album.Title.Length > 0, "album title");
        T.Assert(album.Volumes.Count >= 1, "album volumes present");
        T.Assert(album.Tracks.Count > 0, "album tracks flattened from volumes");
        T.Assert(album.Artists.Count > 0, "album artists present");
        T.Assert(album.CoverUrl != null, "album cover URL");

        var artist = Unwrap(Read("artist_brief_info_summary.json")).Deserialize<ArtistDetail>(YandexJson.Options)!;
        T.Assert(artist.Artist.Id.Length > 0, "artist id");
        T.Assert(artist.Artist.Name.Length > 0, "artist name");
        T.Assert(artist.PopularTracks.Count > 0, "artist popular tracks");
        T.Assert(artist.Albums.Count > 0, "artist albums");
        T.Assert(artist.SimilarArtists.Count > 0, "artist similar artists");
        T.Assert(artist.Artist.CoverUrl != null, "artist cover URL");

        var playlist = Unwrap(Read("playlist_detail_summary.json")).Deserialize<PlaylistDetail>(YandexJson.Options)!;
        T.Assert(playlist.Title.Length > 0, "playlist title");
        T.Assert(playlist.Tracks.Count > 0, "playlist full tracks");
        T.Assert(playlist.Owner != null && playlist.Owner.Uid.Length > 0, "playlist owner");
        T.Assert(playlist.CoverUrl != null, "playlist cover URL");
        T.Assert(playlist.PlaylistUuid != null && playlist.PlaylistUuid.Length > 0, "playlist uuid");

        using (var doc = JsonDocument.Parse(Read("account_status_variants.json")))
        {
            var statusEl = doc.RootElement.GetProperty("without_any_headers").GetProperty("result");
            var status = statusEl.Deserialize<AccountStatus>(YandexJson.Options)!;
            T.Assert(!status.IsAuthenticated, "anonymous account has no uid");
            T.Equal(225, status.Account.Region, "account region");
            T.Equal("ru", status.Account.RegionCode, "account region code");
            T.Assert(status.Account.ServiceAvailable == true, "service available");
            T.Assert(status.Permissions != null && status.Permissions.Values.Count == 3, "permissions parsed");
            T.Assert(status.Advertisement == null, "no advertisement in headerless variant");

            var withAd = doc.RootElement.GetProperty("with_default_headers").GetProperty("result").Deserialize<AccountStatus>(YandexJson.Options)!;
            T.Assert(withAd.Advertisement != null, "advertisement field tolerated (ignored by UI)");
        }

        var downloadItems = Unwrap(Read("download_info.json")).Deserialize<List<DownloadInfoItem>>(YandexJson.Options)!;
        T.Assert(downloadItems.Count == 1, "download-info single item");
        T.Equal("mp3", downloadItems[0].Codec, "download-info codec");
        T.Equal(true, downloadItems[0].Preview, "download-info preview flag");
        T.Equal(128, downloadItems[0].BitrateInKbps, "download-info bitrate");
        T.Assert(!string.IsNullOrEmpty(downloadItems[0].DownloadInfoUrl), "download-info URL present");

        using (var doc = JsonDocument.Parse(Read("track_get_summary.json")))
        {
            var trackEl = doc.RootElement.GetProperty("track");
            var track = trackEl.Deserialize<Track>(YandexJson.Options)!;
            T.Equal("18743864", track.Id, "track id normalized from number");
            T.Assert(track.Title.Length > 0, "track title");
            T.Assert(track.Artists.Count > 0, "track artists");
            T.Assert(track.DurationMs is > 0, "track duration");
            T.Assert(track.CoverUrl != null, "track cover URL");
        }

        return Task.CompletedTask;
    }

    public static Task DemoDataLoad()
    {
        var home = DemoData.Home;
        T.Assert(DemoData.IsDemo && !DemoData.HasAudio, "demo flags");
        T.Assert(DemoData.Stream == null, "no bundled audio stream");
        T.Assert(home.Feed != null, "demo feed parsed");
        T.Assert(home.Chart != null, "demo chart parsed");
        T.Assert(home.ChartAlbums != null, "demo chart albums parsed");
        T.Assert(home.Shelves.Count >= 4, "demo home shelves (feed tracks/albums + chart + chart albums), got " + home.Shelves.Count);
        T.Assert(home.Shelves.All(s => s.Count > 0), "demo shelves non-empty");
        T.Assert(home.Shelves.Any(s => s.Kind == "tracks"), "tracks shelf present");
        T.Assert(home.Shelves.Any(s => s.Kind == "albums"), "albums shelf present");
        T.Assert(home.Shelves.Any(s => s.Kind == "chart"), "chart shelf present");
        T.Assert(home.Shelves.Any(s => s.Kind == "chart-albums"), "chart-albums shelf present");
        T.Assert(home.Warnings.Contains("offline-demo"), "demo home is flagged");
        T.Assert(home.Chart!.Tracks.Count >= 50, "chart tracks parsed: " + home.Chart.Tracks.Count);
        T.Assert(home.ChartAlbums!.Albums.Count > 0, "chart albums parsed");
        T.Assert(home.Feed!.Days.Count > 0 && home.Feed.Days[0].Events.Count > 0, "feed days/events parsed");
        T.Assert(home.Feed.TracksToPlay.Count > 0, "feed tracksToPlay parsed");

        var search = DemoData.Search();
        T.Equal("test", search.Text, "demo search text");
        T.Assert(search.BestTrack != null, "search best track parsed");
        T.Assert(search.Tracks != null && search.Tracks.Results.Count == 20, "search tracks count");
        T.Assert(search.Albums != null && search.Albums.Results.Count == 10, "search albums count");
        T.Assert(search.Artists != null && search.Artists.Results.Count == 10, "search artists count");
        T.Assert(search.Playlists != null && search.Playlists.Results.Count == 4, "search playlists count");
        T.Assert(search.Podcasts != null && search.Podcasts.Results.Count == 10, "search podcasts count");
        T.Assert(search.PodcastEpisodes != null && search.PodcastEpisodes.Results.Count == 20, "search podcast episodes count");
        T.Assert(!search.IsEmpty, "search not empty");
        var custom = DemoData.Search("jazz");
        T.Equal("jazz", custom.Text, "demo search displays requested text");
        T.Equal("test", DemoData.Search().Text, "cached demo search text not mutated");

        var album = DemoData.Album();
        T.Assert(album.Id.Length > 0 && album.Title.Length > 0, "demo album identity");
        T.Assert(album.Tracks.Count > 0, "demo album tracks");
        T.Assert(album.CoverUrl != null, "demo album cover");
        T.Assert(DemoData.Album("ignored-id").Title == album.Title, "demo album accepts id arg");

        var artist = DemoData.Artist();
        T.Assert(artist.Artist.Id.Length > 0 && artist.Artist.Name.Length > 0, "demo artist identity");
        T.Assert(artist.PopularTracks.Count > 0, "demo artist popular tracks");
        T.Assert(artist.Tracks.Count == artist.PopularTracks.Count, "demo artist Tracks populated from popular");
        T.Assert(artist.TracksPager != null, "demo artist tracks pager");
        T.Assert(artist.Albums.Count > 0, "demo artist albums");

        var playlist = DemoData.Playlist();
        T.Assert(playlist.Title.Length > 0 && playlist.Tracks.Count > 0, "demo playlist content");
        T.Assert(playlist.Owner != null, "demo playlist owner");
        T.Assert(playlist.CoverUrl != null, "demo playlist cover");
        T.Equal("Test Drive 6", playlist.Title, "curated playlist title");

        var podcasts = DemoData.Podcasts;
        T.Assert(podcasts.Title.Length > 0, "podcasts title");
        T.Assert(podcasts.Blocks.Count > 0, "podcasts blocks");
        T.Assert(podcasts.Shelves.Count > 0, "podcasts shelves");
        T.Assert(podcasts.Shelves.Sum(s => s.Count) > 0, "podcasts entities projected");
        T.Assert(podcasts.Shelves.Any(s => s.Albums.Count > 0), "podcast shelves include albums");
        T.Assert(podcasts.Shelves.Any(s => s.Playlists.Count > 0), "podcast shelves include playlists");
        T.Assert(podcasts.Blocks.Any(b => b.Type == "editorial-playlists"), "editorial playlists block present");
        T.Assert(podcasts.Shelves.All(s => !s.IsEmpty), "no empty shelves");

        var acc = DemoData.Account;
        T.Assert(!acc.IsAuthenticated, "demo account anonymous");
        T.Equal(225, acc.Account.Region, "demo account region");
        T.Assert(!string.IsNullOrEmpty(acc.Account.RegionCode), "demo account region code");
        T.Assert(!string.IsNullOrEmpty(DemoData.Banner), "demo banner");
        return Task.CompletedTask;
    }

    public static Task StreamDerivation()
    {
        const string path = "/some/path/file.mp3";
        const string s = "abcdef123456";
        const string ts = "1700000000";
        const string md5 = "859833f1c45c356ca713594a5fdf3f34";
        T.Equal(md5, StreamUrlDeriver.DeriveMd5(path, s), "MD5 test vector");
        T.Equal(md5, StreamUrlDeriver.DeriveMd5("some/path/file.mp3", s), "leading slash stripped before hashing");
        T.Equal("https://strm-test.strm.yandex.net/get-mp3/" + md5 + "/" + ts + path,
            StreamUrlDeriver.BuildDirectUrl("strm-test.strm.yandex.net", path, ts, s), "direct URL construction");
        T.Equal(StreamUrlDeriver.DeriveMd5("/p", "s"), StreamUrlDeriver.DeriveMd5("/p", "s"), "deterministic md5");
        T.Assert(StreamUrlDeriver.DeriveMd5("/p", "s") != StreamUrlDeriver.DeriveMd5("/p", "t"), "s changes md5");

        var xml = "<download-info><host>api.music.yandex.net</host><path>/abc/def</path><ts>1700000000</ts><s>signedS</s></download-info>";
        var parsed = StreamUrlDeriver.ParseXml(xml);
        T.Equal("api.music.yandex.net", parsed.Host, "xml host");
        T.Equal("/abc/def", parsed.Path, "xml path");
        T.Equal("1700000000", parsed.Ts, "xml ts");
        T.Equal("signedS", parsed.S, "xml s");

        // Whitespace / wrapper element tolerance.
        var parsed2 = StreamUrlDeriver.ParseXml("\n<download-info>\n  <host>strm-x.strm.yandex.net</host>\n  <path>/p</path>\n  <ts>1</ts>\n  <s>z</s>\n</download-info>\n");
        T.Equal("strm-x.strm.yandex.net", parsed2.Host, "xml whitespace trimmed");

        // DTD / entity injection is prohibited.
        var dtd = "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><download-info><host>&e;</host><path>/p</path><ts>1</ts><s>z</s></download-info>";
        try
        {
            StreamUrlDeriver.ParseXml(dtd);
            throw new Exception("Assertion failed: DTD was accepted");
        }
        catch (StreamUnavailableException) { /* expected */ }

        try
        {
            StreamUrlDeriver.ParseXml("<download-info><host>h</host><path>/p</path><ts>1</ts></download-info>");
            throw new Exception("Assertion failed: missing <s> was accepted");
        }
        catch (StreamUnavailableException) { /* expected */ }

        try
        {
            StreamUrlDeriver.ParseXml("not xml");
            throw new Exception("Assertion failed: malformed XML was accepted");
        }
        catch (StreamUnavailableException) { /* expected */ }

        return Task.CompletedTask;
    }

    public static async Task StreamFakeChain()
    {
        const string directXmlPath = "/get-mp3/signedInfoPath";
        const string directPath = "/abc/def";
        var expectedUrl = StreamUrlDeriver.BuildDirectUrl("api.music.yandex.net", directPath, "1700000000", "signedS");

        var audit = new AuditLog();
        var handler = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/tracks/18743864/download-info")
                return FakeResponses.Json("{\"result\":[{\"codec\":\"mp3\",\"gain\":false,\"preview\":true,\"downloadInfoUrl\":\"https://api.music.yandex.net" + directXmlPath + "\",\"direct\":false,\"bitrateInKbps\":128}]}");
            if (path == "/tracks/18743864")
                return FakeResponses.Json("{\"result\":[{\"id\":\"18743864\",\"title\":\"Test\",\"durationMs\":200000,\"previewDurationMs\":30000}]}");
            if (path == directXmlPath)
                return FakeResponses.Xml("<download-info><host>api.music.yandex.net</host><path>" + directPath + "</path><ts>1700000000</ts><s>signedS</s></download-info>");
            return FakeResponses.Status(404);
        });
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);
        client.Token = "tok-stream";

        var stream = await client.ResolveStreamAsync("18743864");
        T.Assert(stream.Preview, "anonymous/only-preview result is flagged preview");
        T.Equal(30000L, stream.DurationMs, "effective preview duration from previewDurationMs");
        T.Equal(200000L, stream.TrackDurationMs, "full track duration preserved separately");
        T.Equal(30000L, stream.PreviewDurationMs, "preview duration field");
        T.Equal("mp3", stream.Codec, "codec");
        T.Equal(128, stream.BitrateKbps, "bitrate");
        T.Equal(expectedUrl, stream.Url, "MD5-derived direct URL");
        T.Equal(expectedUrl, stream.DirectUrl, "DirectUrl alias");
        T.Assert(!stream.ToString().Contains("get-mp3", StringComparison.OrdinalIgnoreCase), "ToString redacts signed URL");
        T.Assert(!stream.ToString().Contains("signedS"), "ToString redacts signature material");

        var infoReq = handler.Requests.First(r => r.Url.EndsWith("/tracks/18743864/download-info", StringComparison.Ordinal));
        T.Equal("GET", infoReq.Method, "download-info method");
        T.Equal("OAuth tok-stream", infoReq.Authorization, "download-info uses OAuth token");
        var xmlReq = handler.Requests.First(r => r.Url.EndsWith(directXmlPath, StringComparison.Ordinal));
        T.Assert(xmlReq.Authorization == null, "signed XML fetch carries no Authorization");
        T.Assert(!xmlReq.Url.Contains("tok-stream", StringComparison.Ordinal), "token never in URL");
        var metaReq = handler.Requests.First(r => r.Url.EndsWith("/tracks/18743864", StringComparison.Ordinal));
        T.Equal("OAuth tok-stream", metaReq.Authorization, "metadata call uses token");

        T.Assert(audit.Entries.Any(e => e.Path == "/get-mp3/[redacted]" && e.Allowed), "signed XML path redacted in audit");
        T.Assert(audit.Entries.All(e => !e.Path.Contains("signedInfoPath", StringComparison.Ordinal)), "signed download-info path absent from audit");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("tok-stream", StringComparison.Ordinal)), "token absent from audit");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("signedS", StringComparison.Ordinal)), "signature material absent from audit");
        T.Assert(handler.Requests.All(r => !r.Url.Contains("Authorization", StringComparison.Ordinal)), "no token in request URLs");

        // preferFull=false forces the anonymous preview path: no Authorization on download-info.
        var before = handler.Requests.Count(r => r.Url.EndsWith("/tracks/18743864/download-info", StringComparison.Ordinal));
        var preview = await client.ResolveStreamAsync("18743864", preferFull: false);
        var infoRequests = handler.Requests.Where(r => r.Url.EndsWith("/tracks/18743864/download-info", StringComparison.Ordinal)).ToList();
        T.Equal(before + 1, infoRequests.Count, "second download-info request made");
        T.Assert(infoRequests[^1].Authorization == null, "preferFull=false sends no Authorization on download-info");
        T.Assert(preview.Preview, "preview flag set");
        T.Equal(expectedUrl, preview.Url, "same derived URL for preview");

        // Explicit token parameter is honored when the client has none.
        var audit2 = new AuditLog();
        var handler2 = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path == "/tracks/42/download-info") return FakeResponses.Json("{\"result\":[{\"codec\":\"mp3\",\"preview\":false,\"downloadInfoUrl\":\"https://api.music.yandex.net/get-mp3/info42\",\"bitrateInKbps\":320}]}");
            if (path == "/tracks/42") return FakeResponses.Json("{\"result\":{\"id\":\"42\",\"title\":\"Full\",\"durationMs\":123456}}");
            if (path == "/get-mp3/info42") return FakeResponses.Xml("<download-info><host>strm-x.strm.yandex.net</host><path>/p</path><ts>5</ts><s>q</s></download-info>");
            return FakeResponses.Status(404);
        });
        using var client2 = new YandexMusicClient(handler2, ProxyInfo.Direct(), audit2);
        var full = await client2.ResolveStreamAsync("42", token: "explicit-token", preferFull: true);
        T.Assert(!full.Preview, "non-preview item flagged full");
        T.Equal(123456L, full.DurationMs, "full duration from track");
        T.Assert(full.Url.StartsWith("https://strm-x.strm.yandex.net/get-mp3/", StringComparison.Ordinal), "stream-host derived URL");
        T.Equal("OAuth explicit-token", handler2.Requests.First(r => r.Url.EndsWith("/tracks/42/download-info", StringComparison.Ordinal)).Authorization, "explicit token used");
        T.Assert(client2.Token == null, "explicit token not installed on client");
        T.Assert(audit2.Entries.All(e => !e.ToString().Contains("explicit-token", StringComparison.Ordinal)), "explicit token not audited");
    }
}
