using System.Text;
using System.Text.RegularExpressions;
using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

internal static class CredentialTests
{
    public static Task Credentials()
    {
        var prevId = Environment.GetEnvironmentVariable("YM_OAUTH_CLIENT_ID");
        var prevSecret = Environment.GetEnvironmentVariable("YM_OAUTH_CLIENT_SECRET");
        try
        {
            Environment.SetEnvironmentVariable("YM_OAUTH_CLIENT_ID", null);
            Environment.SetEnvironmentVariable("YM_OAUTH_CLIENT_SECRET", null);
            T.Assert(!OAuthCredentials.IsEnvironmentOverride, "baseline has no env override");
            T.Equal("23cabbbdc6cd418abb4b39c32c41195d", OAuthCredentials.ClientId, "public client id from open-source reference");
            T.Equal("CDiezMusic", OAuthCredentials.DeviceName, "device name");

            var root = T.FindRepoRoot();
            if (root != null)
            {
                var srcPath = Path.Combine(root, ".tools", "ref", "yandex-music-api-main", "yandex_music", "_client", "device_auth.py");
                if (File.Exists(srcPath))
                {
                    var text = File.ReadAllText(srcPath);
                    var m = Regex.Match(text, @"_DEFAULT_CLIENT_ID\s*=\s*'([^']+)'");
                    T.Assert(m.Success, "client id present in reference device_auth.py");
                    T.Equal(m.Groups[1].Value, OAuthCredentials.ClientId, "embedded client id matches reference (extracted programmatically)");
                    // Secret value is intentionally never read into the test output; just verify a public pair exists there.
                    T.Assert(Regex.IsMatch(text, @"_DEFAULT_CLIENT_SECRET\s*=\s*'[^']{16,}'"), "public client secret present in reference source (value not printed)");
                }
                else
                {
                    T.Info("reference device_auth.py not found; skipping source cross-check");
                }
            }

            // Environment override (no network involved).
            Environment.SetEnvironmentVariable("YM_OAUTH_CLIENT_ID", "env-client-id");
            Environment.SetEnvironmentVariable("YM_OAUTH_CLIENT_SECRET", "env-client-secret");
            T.Equal("env-client-id", OAuthCredentials.ClientId, "YM_OAUTH_CLIENT_ID override");
            T.Assert(OAuthCredentials.IsEnvironmentOverride, "override flag true");
        }
        finally
        {
            Environment.SetEnvironmentVariable("YM_OAUTH_CLIENT_ID", prevId);
            Environment.SetEnvironmentVariable("YM_OAUTH_CLIENT_SECRET", prevSecret);
        }
        T.Assert(!OAuthCredentials.IsEnvironmentOverride, "env restored");
        T.Equal("23cabbbdc6cd418abb4b39c32c41195d", OAuthCredentials.ClientId, "default client id restored");
        return Task.CompletedTask;
    }
}

internal static class LiveTests
{
    private static Task Skip(string name, string reason) =>
        T.Run(name, () => throw new SkipException(reason));

    public static async Task RunAll()
    {
        ProxyInfo proxy;
        try
        {
            proxy = SystemProxyReader.Read();
        }
        catch (Exception ex)
        {
            await Skip("live: network tests through system proxy", "registry proxy settings unreadable: " + ex.Message);
            return;
        }

        if (!proxy.UseProxy)
        {
            await Skip("live: network tests through system proxy", "no usable system proxy configured (" + proxy.Description + "); pass --offline to silence");
            return;
        }

        YandexMusicClient client;
        try
        {
            client = new YandexMusicClient(proxy, new AuditLog());
        }
        catch (Exception ex)
        {
            await Skip("live: network tests through system proxy", "client could not be constructed: " + ex.Message);
            return;
        }

        using (client)
        {
            var conn = await client.TestConnectionAsync();
            if (!conn.Success)
            {
                T.Info("connectivity check failed: " + conn.Error);
                await Skip("live: real connectivity to https://api.music.yandex.net/account/status via system proxy", "system proxy unreachable (soft-fail): " + conn.Error);
                return;
            }

            await T.Run("live: real connectivity to https://api.music.yandex.net/account/status via system proxy", () =>
            {
                T.Assert(conn.Success, "connection success");
                T.Equal(200, conn.StatusCode, "HTTP 200");
                T.Equal(proxy.Description, conn.Proxy, "result reports resolved proxy");
                T.Info("account/status via " + proxy.Description + " in " + conn.DurationMs + " ms; authenticated=" + conn.IsAuthenticated);
                return Task.CompletedTask;
            });

            await T.Run("live: GET /account/status parses AccountStatus (anonymous)", async () =>
            {
                var st = await client.GetAccountStatusAsync();
                var account = st.Account ?? throw new Exception("account object missing");
                T.Equal(225, account.Region, "region");
                T.Equal("ru", account.RegionCode, "regionCode");
                T.Assert(account.ServiceAvailable == true, "serviceAvailable");
                T.Assert(!st.IsAuthenticated, "no token was set -> anonymous account");
            });

            await T.Run("live: GET /feed + /landing3/chart + /chart/albums (GetHomeAsync)", async () =>
            {
                var home = await client.GetHomeAsync();
                T.Assert(home.Shelves.Count > 0, "home shelves built: " + home.Shelves.Count);
                T.Assert(home.Feed != null, "feed parsed");
                T.Assert(home.Chart != null, "chart parsed");
                T.Assert(home.ChartAlbums != null, "chart albums parsed");
                T.Assert(home.Chart!.Tracks.Count > 0, "chart tracks");
                T.Assert(home.ChartAlbums!.Albums.Count > 0, "chart albums");
                T.Info($"home: {home.Shelves.Count} shelves, chart tracks={home.Chart.Tracks.Count}, chart albums={home.ChartAlbums.Albums.Count}, warnings={home.Warnings.Count}");
            });

            await T.Run("live: GET /search?type=all parses tracks/albums/artists/playlists", async () =>
            {
                var search = await client.SearchAsync("test", "all");
                T.Assert(search.Tracks != null && search.Tracks.Results.Count > 0, "track results");
                T.Assert(search.Albums != null && search.Albums.Results.Count > 0, "album results");
                T.Assert(search.Artists != null && search.Artists.Results.Count > 0, "artist results");
                T.Assert(search.Playlists != null && search.Playlists.Results.Count > 0, "playlist results");
                T.Assert(search.Best != null, "best block");
                T.Info($"search: tracks={search.Tracks!.Results.Count}, albums={search.Albums!.Results.Count}, artists={search.Artists!.Results.Count}, playlists={search.Playlists!.Results.Count}");
                var typed = await client.SearchAsync("test", "track");
                T.Assert(typed.Tracks != null && typed.Tracks.Results.Count > 0, "typed track search");
                T.Assert(typed.Albums == null, "type=track has no album block");
            });

            await T.Run("live: GET /albums/9282967/with-tracks", async () =>
            {
                var album = await client.GetAlbumAsync("9282967");
                T.Assert(album.Id.Length > 0 && album.Title.Length > 0, "album identity");
                T.Assert(album.Tracks.Count > 0, "album tracks flattened");
                T.Assert(album.Artists.Count > 0, "album artists");
                T.Assert(album.CoverUrl != null, "album cover URL");
                T.Info($"album: {album.Title} — {album.Tracks.Count} tracks, {album.Artists.Count} artists");
            });

            await T.Run("live: GET /tracks/18743864/download-info + XML + MD5 deriver (no URL printed)", async () =>
            {
                var stream = await client.ResolveStreamAsync("18743864");
                T.Assert(stream.Preview, "anonymous resolve must be preview only");
                T.Assert(stream.Url.StartsWith("https://", StringComparison.Ordinal), "derived URL is https");
                T.Assert(EndpointPolicy.EvaluateUrl("GET", new Uri(stream.Url)).Allowed, "derived URL passes media allowlist");
                T.Assert(stream.DurationMs is > 0, "effective duration");
                T.Assert(stream.Codec == "mp3", "codec mp3");
                T.Info($"stream: preview={stream.Preview}, durationMs={stream.DurationMs}, trackDurationMs={stream.TrackDurationMs}, codec={stream.Codec}, bitrate={stream.BitrateKbps}, host={new Uri(stream.Url).Host}");
                var dir = T.Tmp("live-download");
                var file = Path.Combine(dir, "preview.mp3");
                var progress = new List<double>();
                var ok = await client.DownloadStreamAsync(stream.Url, file, new SyncProgress(v => { lock (progress) progress.Add(v); }));
                T.Assert(ok, "DownloadStreamAsync true");
                T.Assert(File.Exists(file), "downloaded file exists");
                var length = new FileInfo(file).Length;
                T.Assert(length > 10_000, "downloaded preview is substantial: " + length + " bytes");
                T.Assert(progress.Count > 0 && Math.Abs(progress[^1] - 1.0) < 0.0001, "progress reached 1.0");
                var head = new byte[3];
                using (var fs = File.OpenRead(file)) _ = fs.Read(head, 0, 3);
                T.Assert(!(head[0] == 0 && head[1] == 0 && head[2] == 0), "downloaded audio is not all zero bytes");
                T.Info($"downloaded preview: {length} bytes, progress reports={progress.Count}, first bytes={head[0]:X2} {head[1]:X2} {head[2]:X2}");
            });

            await T.Run("live: cover image via avatars host (no auth)", async () =>
            {
                var cover = DemoData.Album().CoverUri ?? DemoData.Album().OgImage;
                var bytes = await client.GetImageBytesAsync(cover, 200);
                T.Assert(bytes != null && bytes.Length > 500, "image bytes returned: " + (bytes?.Length ?? 0));
                T.Info("cover image bytes=" + bytes!.Length + " (from " + (cover ?? "?") + ")");
            });

            await T.Run("live: OAuth device-code request + one pending poll (no login, codes not printed)", async () =>
            {
                var code = await client.RequestDeviceCodeAsync();
                T.Assert(code.DeviceCode.Length > 0, "device_code issued");
                T.Assert(code.UserCode.Length > 0, "user_code issued");
                T.Assert(code.VerificationUrl.StartsWith("https://", StringComparison.Ordinal), "verification URL issued");
                T.Assert(code.ExpiresIn > 0 && code.Interval >= 1, "expiry/interval");
                T.Info($"device code issued: verification_url={code.VerificationUrl}, expires_in={code.ExpiresIn}s, interval={code.Interval}s (codes redacted)");
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, code.Interval)));
                OAuthToken? token = null;
                try
                {
                    token = await client.PollDeviceTokenAsync(code.DeviceCode);
                }
                catch (YandexAuthException ex) when (ex.ErrorCode == "slow_down")
                {
                    T.Info("poll returned slow_down (accepted; no login performed)");
                    return;
                }
                T.Assert(token == null, "unapproved device code must yield authorization_pending -> null");
                T.Assert(client.Token == null, "no token installed without approval");
                T.Info("poll -> authorization_pending (null); login intentionally not completed");
            });

            await T.Run("live: audit log is query-free and redacts signed media", async () =>
            {
                await Task.CompletedTask;
                var entries = client.Audit.Entries;
                T.Assert(entries.Count > 0, "audit entries recorded");
                T.Assert(entries.All(e => !e.Path.Contains('?', StringComparison.Ordinal)), "no query strings in audit paths");
                T.Assert(entries.All(e => !e.ToString().Contains("tok-", StringComparison.Ordinal)), "no tokens in audit");
                T.Assert(entries.Any(e => e.Path == "/get-mp3/[redacted]" || e.Path == "/[redacted]"), "signed media hops redacted");
                T.Assert(entries.Any(e => e.Path == "/account/status"), "account/status audited");
                T.Assert(entries.Any(e => e.Path == "/search"), "search audited without query");
                T.Assert(entries.Any(e => e.Path == "/token" || e.Path == "/device/code"), "OAuth endpoints audited");
                T.Assert(entries.All(e => e.Allowed && e.Status != null), "all live calls were allowlisted and completed with a status");
                T.Info($"audit: {entries.Count} entries, hosts={string.Join(",", entries.Select(e => e.Host).Distinct())}");
            });
        }
    }
}
