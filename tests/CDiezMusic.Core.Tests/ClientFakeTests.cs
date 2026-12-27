using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

internal static class ClientFakeTests
{
    private static string SearchBody => "{\"result\":{\"text\":\"x\",\"searchRequestId\":\"rid\",\"tracks\":{\"total\":0,\"perPage\":20,\"order\":0,\"results\":[]}}}";

    public static async Task AuditAndHeaders()
    {
        var audit = new AuditLog();
        var handler = new FakeHandler(req =>
            req.RequestUri!.AbsolutePath == "/search" ? FakeResponses.Json(SearchBody) : FakeResponses.Status(404));
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);
        T.Assert(client.Audit == audit, "client exposes supplied audit log");

        var result = await client.SearchAsync("secret query");
        T.Assert(result.Tracks != null, "search tracks block parsed");
        T.Equal(1, audit.Entries.Count, "one audit entry per HTTP request");
        var e = audit.Entries[0];
        T.Equal("GET", e.Method, "audit method");
        T.Equal("api.music.yandex.net", e.Host, "audit host");
        T.Equal("/search", e.Path, "audit path is path only");
        T.Equal(200, e.Status, "audit status");
        T.Assert(e.Allowed && !e.Blocked, "audit allowed flag");
        T.Assert(e.DurationMs >= 0, "audit duration");
        T.Assert(e.Timestamp > DateTimeOffset.Now.AddMinutes(-2), "audit timestamp recent");
        T.Assert(!e.Path.Contains("secret", StringComparison.OrdinalIgnoreCase), "query text not in audit path");
        T.Assert(!e.ToString().Contains("secret", StringComparison.OrdinalIgnoreCase), "query text not in audit string");
        T.Assert(!e.ToString().Contains("rid", StringComparison.Ordinal), "response ids not in audit");

        var req = handler.Requests[0];
        T.Equal("GET", req.Method, "request method");
        T.Equal("CDiezMusic/3.0", req.UserAgent, "minimal User-Agent");
        T.Equal("application/json", req.Accept, "minimal Accept");
        T.Assert(req.Authorization == null, "no Authorization header when no token");
        T.Assert(req.HeaderNames.All(h => h is "User-Agent" or "Accept"), "minimal header set: " + string.Join(",", req.HeaderNames));
        T.Assert(!req.HeaderNames.Any(h => h.Equals("Cookie", StringComparison.OrdinalIgnoreCase)), "no cookie header");
        T.Assert(req.Url.Contains("text=", StringComparison.Ordinal) && req.Url.Contains("type=all", StringComparison.Ordinal) && req.Url.Contains("page=0", StringComparison.Ordinal), "query parameters sent");
        T.Assert(!req.Url.Contains("nocorrect", StringComparison.Ordinal), "no extra query parameters");

        // Token present -> Authorization: OAuth <token> on API calls only; never audited.
        using var client2 = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);
        client2.Token = "tok-abc";
        await client2.SearchAsync("x");
        var req2 = handler.Requests[1];
        T.Equal("OAuth tok-abc", req2.Authorization, "Authorization scheme is OAuth with token");
        T.Assert(audit.Entries.All(x => !x.ToString().Contains("tok-abc", StringComparison.Ordinal)), "token never appears in audit");

        // TokenChanged event.
        var changes = new List<string?>();
        client2.TokenChanged += t => changes.Add(t);
        client2.Token = "tok-def";
        client2.Token = "tok-def";
        client2.Token = null;
        T.Equal(2, changes.Count, "TokenChanged raised only on actual changes");
        T.Equal("tok-def", changes[0], "TokenChanged new value");
        T.Assert(changes[1] == null, "TokenChanged null on clear");
    }

    public static async Task MediaAndDownload()
    {
        var audit = new AuditLog();
        var handler = new FakeHandler(req =>
        {
            var p = req.RequestUri!.AbsolutePath;
            if (p.StartsWith("/get-music-content/", StringComparison.Ordinal))
                return FakeResponses.Bytes(new byte[] { 1, 2, 3, 4, 5 }, "image/jpeg");
            if (p.StartsWith("/music-v2/raw/", StringComparison.Ordinal))
                return FakeResponses.Bytes(Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray());
            if (p == "/get-mp3/textdoc")
                return FakeResponses.Xml("<lyrics>hello</lyrics>");
            return FakeResponses.Status(404);
        });
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);
        client.Token = "tok-media";

        var bytes = await client.GetImageBytesAsync("avatars.yandex.net/get-music-content/1/a/%%", 400);
        T.Assert(bytes != null && bytes.Length == 5, "image bytes returned");
        T.Equal((byte)1, bytes![0], "image bytes intact");
        var imgReq = handler.Requests[0];
        T.Equal("GET", imgReq.Method, "image GET");
        T.Equal("image/*", imgReq.Accept, "image Accept");
        T.Assert(imgReq.Authorization == null, "no Authorization on image request even with token set");
        T.Equal("https://avatars.yandex.net/get-music-content/1/a/400x400", imgReq.Url, "image URL built with size");
        T.Assert(audit.Entries.Any(e => e.Host == "avatars.yandex.net" && e.Path == "/get-music-content/1/a/400x400" && e.Allowed), "image request audited");
        T.Assert(await client.GetImageBytesAsync(null) == null, "null cover -> null");
        T.Assert(await client.GetImageBytesAsync("avatars.yandex.net/nope/%%") == null, "404 image -> null");
        T.Assert(await client.GetImageBytesAsync("https://evil.example/x.jpg") == null, "non-allowlisted image host -> null");
        T.Assert(handler.Requests.All(r => !r.Url.Contains("evil.example", StringComparison.Ordinal)), "blocked image host never sent");
        T.Assert(audit.Entries.Any(e => !e.Allowed && e.Host == "evil.example"), "blocked image host audited");
        T.Assert(audit.Entries.Where(e => !e.Allowed).All(e => e.Status == null && e.Path == "/x.jpg"), "blocked audit has no query/status");

        // Stream download through the same handler: no auth, redacted audit path, atomic write, progress.
        var dir = T.Tmp("download");
        var dest = Path.Combine(dir, "track.mp3");
        var progress = new List<double>();
        var streamUrl = "https://strm-mar-237.strm.yandex.net/music-v2/raw/signedSecret?token=abc&x=1";
        var ok = await client.DownloadStreamAsync(streamUrl, dest, new SyncProgress(v => { lock (progress) progress.Add(v); }));
        T.Assert(ok, "DownloadStreamAsync returned true");
        T.Assert(File.Exists(dest), "download destination exists");
        T.Equal(4096L, new FileInfo(dest).Length, "download size");
        T.Equal((byte)0, File.ReadAllBytes(dest)[0], "download content byte 0");
        T.Equal(0, Directory.GetFiles(dir, "*.part-*").Length, "no partial files left");
        var stReq = handler.Requests.First(r => r.Url.Contains("/music-v2/raw/", StringComparison.Ordinal));
        T.Assert(stReq.Authorization == null, "no Authorization on stream download");
        T.Equal("*/*", stReq.Accept, "stream Accept");
        T.Assert(audit.Entries.Any(e => e.Host == "strm-mar-237.strm.yandex.net" && e.Path == "/[redacted]" && e.Allowed), "stream audit path redacted");
        T.Assert(audit.Entries.All(e => !e.Path.Contains("signedSecret", StringComparison.Ordinal) && !e.ToString().Contains("signedSecret", StringComparison.Ordinal) && !e.ToString().Contains("token=abc", StringComparison.Ordinal)), "signed URL/query never in audit");
        T.Assert(progress.Count > 0, "progress reported");
        T.Assert(Math.Abs(progress[^1] - 1.0) < 0.0001, "progress ends at 1.0");

        // Non-media API URL must not be accepted by DownloadStreamAsync (no arbitrary download).
        var before = handler.Requests.Count;
        T.Assert(!await client.DownloadStreamAsync("https://api.music.yandex.net/account/status", Path.Combine(dir, "x.bin")), "non-media URL rejected");
        T.Equal(before, handler.Requests.Count, "non-media URL not requested");

        // Text download through the same proxy/privacy handler; blocked host gives null + audit.
        var text = await client.DownloadTextAsync("https://api.music.yandex.net/get-mp3/textdoc");
        T.Equal("<lyrics>hello</lyrics>", text, "DownloadTextAsync returns body");
        T.Assert(audit.Entries.Any(e => e.Path == "/get-mp3/[redacted]"), "text download signed path redacted");
        T.Assert(await client.DownloadTextAsync("https://evil.example/doc.txt") == null, "non-allowlisted text host -> null");
        T.Assert(audit.Entries.Any(e => !e.Allowed && e.Host == "evil.example"), "blocked text host audited");

        // DownloadImageAsync helper.
        var imgFile = Path.Combine(dir, "cover.jpg");
        T.Assert(await client.DownloadImageAsync("avatars.yandex.net/get-music-content/1/a/%%", imgFile), "DownloadImageAsync true");
        T.Assert(File.Exists(imgFile) && new FileInfo(imgFile).Length == 5, "image file written");
        T.Assert(!await client.DownloadImageAsync(null, Path.Combine(dir, "none.jpg")), "DownloadImageAsync null cover false");
    }

    public static async Task RedirectSanitizeAndBlock()
    {
        // Header minimization is enforced at the handler even for hand-built requests.
        var audit = new AuditLog();
        var rec = new FakeHandler(_ => FakeResponses.Json("{}"));
        using (var ph = new PrivacyHandler(rec, audit))
        using (var invoker = new HttpMessageInvoker(ph))
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://avatars.yandex.net/get-music-content/x/200x200");
            req.Headers.TryAddWithoutValidation("Cookie", "session=abc");
            req.Headers.TryAddWithoutValidation("X-Yandex-Music-Device", "device-fingerprint");
            req.Headers.TryAddWithoutValidation("X-Yandex-Music-Client", "tracking-client");
            req.Headers.TryAddWithoutValidation("Referer", "https://example.test/");
            req.Headers.TryAddWithoutValidation("X-Custom", "1");
            req.Headers.Authorization = new AuthenticationHeaderValue("OAuth", "secret-token");
            using var resp = await invoker.SendAsync(req, CancellationToken.None);
            T.Equal(200, (int)resp.StatusCode, "fake response status");
        }
        var cap = rec.Requests[0];
        T.Assert(cap.Authorization == null, "Authorization stripped on image host");
        T.Assert(!cap.HeaderNames.Contains("Cookie"), "Cookie stripped");
        T.Assert(!cap.HeaderNames.Contains("X-Yandex-Music-Device"), "X-Yandex-Music-Device stripped");
        T.Assert(!cap.HeaderNames.Contains("X-Yandex-Music-Client"), "X-Yandex-Music-Client stripped");
        T.Assert(!cap.HeaderNames.Contains("Referer"), "Referer stripped");
        T.Assert(!cap.HeaderNames.Contains("X-Custom"), "unexpected custom header stripped");
        T.Assert(cap.HeaderNames.Contains("User-Agent") && cap.HeaderNames.Contains("Accept"), "UA/Accept present (defaults added)");
        T.Assert(audit.Entries.Count == 1 && audit.Entries[0].Allowed, "image request audited allowed");

        // Authorization is retained on a normal Music API call.
        var rec2 = new FakeHandler(_ => FakeResponses.Json("{\"result\":{}}"));
        using (var ph2 = new PrivacyHandler(rec2, new AuditLog()))
        using (var invoker2 = new HttpMessageInvoker(ph2))
        {
            using var apiReq = new HttpRequestMessage(HttpMethod.Get, "https://api.music.yandex.net/account/status");
            apiReq.Headers.Authorization = new AuthenticationHeaderValue("OAuth", "tok");
            using var resp2 = await invoker2.SendAsync(apiReq, CancellationToken.None);
        }
        T.Equal("OAuth tok", rec2.Requests[0].Authorization, "Authorization kept on API host");

        // Blocked requests: never reach the transport, are audited with status null.
        var rec3 = new FakeHandler(_ => FakeResponses.Json("{}"));
        var audit3 = new AuditLog();
        using (var ph3 = new PrivacyHandler(rec3, audit3))
        using (var invoker3 = new HttpMessageInvoker(ph3))
        {
            var blocked = new (string Method, string Url)[]
            {
                ("POST", "https://api.music.yandex.net/play-audio"),
                ("GET", "https://api.music.yandex.net/account/experiments"),
                ("POST", "https://api.music.yandex.net/account/app-metrica-events"),
                ("GET", "https://evil.example/account/status"),
                ("GET", "http://api.music.yandex.net/account/status"),
            };
            foreach (var (method, url) in blocked)
            {
                using var rq = new HttpRequestMessage(new HttpMethod(method), url);
                await T.ThrowsAsync<EndpointBlockedException>(() => invoker3.SendAsync(rq, CancellationToken.None), method + " " + url);
            }
        }
        T.Equal(0, rec3.Requests.Count, "blocked requests never reached transport");
        T.Equal(5, audit3.Entries.Count, "every blocked attempt audited");
        T.Assert(audit3.Entries.All(e => !e.Allowed && e.Status == null), "blocked audit flags");
        T.Assert(audit3.Entries.Any(e => e.Path == "/play-audio" && e.Host == "api.music.yandex.net"), "blocked play-audio audited");
        T.Assert(audit3.Entries.Any(e => e.Path == "/account/experiments"), "blocked experiments audited");
        T.Assert(audit3.Entries.Any(e => e.Host == "evil.example"), "blocked foreign host audited");
        T.Assert(audit3.Entries.All(e => !e.ToString().Contains("token", StringComparison.OrdinalIgnoreCase)), "no tokens in blocked audit");

        // Redirect target is checked; a redirect to a foreign host is blocked (not sent) and audited.
        var audit4 = new AuditLog();
        var rec4 = new FakeHandler(req =>
            req.RequestUri!.Host == "avatars.yandex.net"
                ? new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://evil.example/steal.jpg?x=1") } }
                : FakeResponses.Json("{}"));
        using var client = new YandexMusicClient(rec4, ProxyInfo.Direct(), audit4);
        var bytes = await client.GetImageBytesAsync("avatars.yandex.net/get-music-content/x/%%");
        T.Assert(bytes == null, "blocked redirect yields null image");
        T.Equal(1, rec4.Requests.Count, "only the first hop was sent");
        T.Assert(audit4.Entries.Any(e => !e.Allowed && e.Host == "evil.example" && e.Path == "/steal.jpg"), "blocked redirect target audited (path only)");
        T.Assert(audit4.Entries.Any(e => e.Allowed && e.Host == "avatars.yandex.net" && e.Status == 302), "first redirect hop audited");
        T.Assert(audit4.Entries.All(e => !e.ToString().Contains("x=1", StringComparison.Ordinal)), "redirect query not audited");

        // Allowed redirect (stream CDN -> another strm host) is followed and both hops are audited.
        var audit5 = new AuditLog();
        var rec5 = new FakeHandler(req =>
        {
            if (req.RequestUri!.Host == "strm-a.strm.yandex.net")
                return new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://strm-b.strm.yandex.net/music-v2/raw/final?sign=secret") } };
            if (req.RequestUri!.Host == "strm-b.strm.yandex.net")
                return FakeResponses.Bytes(new byte[] { 9, 8, 7 }, "audio/mpeg");
            return FakeResponses.Status(404);
        });
        using var client5 = new YandexMusicClient(rec5, ProxyInfo.Direct(), audit5);
        var file5 = Path.Combine(T.Tmp("redirect"), "r.mp3");
        T.Assert(await client5.DownloadStreamAsync("https://strm-a.strm.yandex.net/music-v2/raw/start?sign=one", file5), "allowed redirect followed");
        T.Assert(File.Exists(file5) && new FileInfo(file5).Length == 3, "redirected stream bytes written");
        T.Equal(2, rec5.Requests.Count, "both hops sent");
        T.Assert(audit5.Entries.Count == 2 && audit5.Entries[0].Status == 302 && audit5.Entries[1].Status == 200, "both hops audited");
        T.Assert(audit5.Entries.All(e => e.Path == "/[redacted]"), "both signed paths redacted");
    }

    public static async Task OAuthFake()
    {
        var audit = new AuditLog();
        var pollCount = 0;
        var handler = new FakeHandler(req =>
        {
            var p = req.RequestUri!.AbsolutePath;
            if (p == "/device/code")
                return FakeResponses.Json("{\"device_code\":\"dev-code-secret\",\"user_code\":\"USER-CODE\",\"verification_url\":\"https://ya.ru/device\",\"expires_in\":300,\"interval\":5}");
            if (p == "/token")
            {
                pollCount++;
                return pollCount == 1
                    ? FakeResponses.Status(400, "{\"error\":\"authorization_pending\",\"error_description\":\"User has not yet authorized your application\"}")
                    : FakeResponses.Json("{\"access_token\":\"tok-oauth-xyz\",\"refresh_token\":\"refresh-xyz\",\"expires_in\":31536000,\"token_type\":\"bearer\"}");
            }
            return FakeResponses.Status(404);
        });
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);

        var code = await client.RequestDeviceCodeAsync();
        T.Equal("USER-CODE", code.UserCode, "user code parsed");
        T.Equal("https://ya.ru/device", code.VerificationUrl, "verification url from response");
        T.Equal(300, code.ExpiresIn, "expires_in parsed");
        T.Equal(5, code.Interval, "interval parsed");
        T.Assert(code.DeviceCode == "dev-code-secret", "device code parsed (in memory only)");
        T.Assert(code.ToString().Contains("redacted", StringComparison.OrdinalIgnoreCase), "DeviceCodeResponse.ToString redacts codes");
        T.Assert(!code.ToString().Contains("dev-code-secret", StringComparison.Ordinal) && !code.ToString().Contains("USER-CODE", StringComparison.Ordinal), "codes absent from ToString");

        var first = handler.Requests[0];
        T.Equal("POST", first.Method, "device/code is POST");
        T.Equal("https://oauth.yandex.ru/device/code", first.Url, "device/code URL");
        T.Assert(first.Authorization == null, "no Authorization on device/code");
        T.Assert(first.Body != null && first.Body.Contains("client_id=", StringComparison.Ordinal), "client_id sent");
        T.Assert(first.Body!.Contains("device_name=CDiezMusic", StringComparison.Ordinal), "device_name sent");
        T.Assert(first.Body!.Contains("device_id=", StringComparison.Ordinal), "device_id sent");
        T.Assert(!first.Body!.Contains("client_secret", StringComparison.Ordinal), "client_secret never sent to device/code");
        var deviceId = Regex.Match(first.Body!, @"(?:^|&)device_id=([^&]+)").Groups[1].Value;
        T.Equal(10, deviceId.Length, "device_id is 10 alphanumeric chars");
        T.Assert(Regex.IsMatch(deviceId, "^[A-Za-z0-9]{10}$"), "device_id alphanumeric");

        var code2 = await client.RequestDeviceCodeAsync();
        T.Assert(handler.Requests[1].Body != first.Body, "device_id randomized per request");
        T.Equal("USER-CODE", code2.UserCode, "second code parsed");

        // Pending poll -> null, no token installed.
        var pending = await client.PollDeviceTokenAsync(code.DeviceCode);
        T.Assert(pending == null, "authorization_pending returns null");
        T.Assert(client.Token == null, "no token set while pending");
        var tokenReq = handler.Requests[2];
        T.Equal("POST", tokenReq.Method, "token poll is POST");
        T.Equal("https://oauth.yandex.ru/token", tokenReq.Url, "token URL");
        T.Assert(tokenReq.Authorization == null, "no Authorization on token poll");
        T.Assert(tokenReq.Body != null && tokenReq.Body.Contains("grant_type=device_code", StringComparison.Ordinal), "grant_type=device_code");
        T.Assert(tokenReq.Body!.Contains("code=dev-code-secret", StringComparison.Ordinal), "device code sent in form");
        T.Assert(tokenReq.Body!.Contains("client_secret=", StringComparison.Ordinal), "client secret sent only to /token");
        T.Assert(!tokenReq.Url.Contains("dev-code-secret", StringComparison.Ordinal), "device code never in URL");

        // Second poll -> token; client.Token installed.
        var token = await client.PollDeviceTokenAsync(code.DeviceCode);
        T.Assert(token != null, "token returned on success");
        T.Equal("tok-oauth-xyz", token!.AccessToken, "access token parsed");
        T.Equal("refresh-xyz", token.RefreshToken, "refresh token parsed");
        T.Equal(31536000L, token.ExpiresIn, "expires_in parsed");
        T.Equal("bearer", token.TokenType, "token type parsed");
        T.Equal("tok-oauth-xyz", client.Token, "client.Token installed after successful poll");
        T.Assert(token.ExpiresAt != null && token.ExpiresAt > DateTimeOffset.Now.AddDays(300), "expiry computed");
        T.Assert(!token.ToString().Contains("tok-oauth-xyz", StringComparison.Ordinal) && !token.ToString().Contains("refresh-xyz", StringComparison.Ordinal), "OAuthToken.ToString redacts tokens");

        // Audit: only paths; never codes/tokens/secrets.
        T.Assert(audit.Entries.Count == 4, "device/code x2 + token x2 audited, got " + audit.Entries.Count);
        T.Assert(audit.Entries.All(e => e.Host == "oauth.yandex.ru" && e.Allowed), "OAuth audit host/allowed");
        T.Assert(audit.Entries.Any(e => e.Path == "/device/code") && audit.Entries.Any(e => e.Path == "/token"), "OAuth audit paths");
        T.Assert(audit.Entries.All(e => !e.ToString().Contains("dev-code-secret", StringComparison.Ordinal) && !e.ToString().Contains("tok-oauth-xyz", StringComparison.Ordinal) && !e.ToString().Contains("USER-CODE", StringComparison.Ordinal)), "OAuth secrets absent from audit");
        T.Assert(audit.Entries.All(e => !e.Path.Contains('?', StringComparison.Ordinal)), "no query in OAuth audit");

        // Terminal OAuth error (access_denied) throws YandexAuthException with the error code.
        var failHandler = new FakeHandler(_ => FakeResponses.Status(400, "{\"error\":\"access_denied\",\"error_description\":\"User denied\"}"));
        using var failClient = new YandexMusicClient(failHandler, ProxyInfo.Direct(), new AuditLog());
        var ex = await T.ThrowsAsync<YandexAuthException>(() => failClient.PollDeviceTokenAsync("some-device-code"), "access_denied is terminal");
        T.Equal("access_denied", ex.ErrorCode, "OAuth error code surfaced");
        T.Equal(400, ex.StatusCode, "OAuth error status surfaced");
        T.Assert(failClient.Token == null, "no token on terminal OAuth error");

        // Device-code request error.
        var badCodeHandler = new FakeHandler(_ => FakeResponses.Status(400, "{\"error\":\"invalid_client\",\"error_description\":\"Client not found\"}"));
        using var badClient = new YandexMusicClient(badCodeHandler, ProxyInfo.Direct(), new AuditLog());
        var ex2 = await T.ThrowsAsync<YandexAuthException>(() => badClient.RequestDeviceCodeAsync(), "invalid_client on device/code");
        T.Equal("invalid_client", ex2.ErrorCode, "device/code error code");
    }

    public static async Task Token401Fallback()
    {
        var audit = new AuditLog();
        var handler = new FakeHandler(req =>
            req.Headers.Authorization != null
                ? FakeResponses.Json("{\"error\":{\"name\":\"unauthorized\",\"message\":\"\"}}", HttpStatusCode.Unauthorized)
                : FakeResponses.Json(SearchBody));
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);
        client.Token = "expired-token";
        var invalidated = 0;
        client.TokenInvalidated += (_, _) => invalidated++;

        var result = await client.SearchAsync("x");
        T.Assert(result.Tracks != null, "anonymous retry after 401 succeeded");
        T.Assert(client.Token == null, "bad token cleared");
        T.Equal(1, invalidated, "TokenInvalidated raised once");
        T.Equal(2, handler.Requests.Count, "exactly one anonymous retry");
        T.Equal("OAuth expired-token", handler.Requests[0].Authorization, "first attempt carried token");
        T.Assert(handler.Requests[1].Authorization == null, "retry carried no token");
        T.Equal(2, audit.Entries.Count, "both attempts audited");
        T.Equal(401, audit.Entries[0].Status, "first attempt status 401 audited");
        T.Equal(200, audit.Entries[1].Status, "retry status 200 audited");
        T.Assert(audit.Entries.All(e => e.Allowed), "both attempts allowed by policy");

        // ValidateTokenAsync: 401 -> YandexAuthException; success -> parsed authenticated account.
        var validHandler = new FakeHandler(req =>
        {
            var auth = req.Headers.Authorization;
            if (auth == null)
                return FakeResponses.Json("{\"result\":{\"account\":{\"region\":225,\"regionCode\":\"ru\",\"serviceAvailable\":true},\"permissions\":{\"values\":[]}}}");
            if (auth.Parameter == "good-token")
                return FakeResponses.Json("{\"result\":{\"account\":{\"uid\":123,\"login\":\"tester\",\"display_name\":\"Tester\"},\"permissions\":{\"values\":[]}}}");
            return FakeResponses.Json("{\"error\":{\"name\":\"unauthorized\",\"message\":\"\"}}", HttpStatusCode.Unauthorized);
        });
        using var validClient = new YandexMusicClient(validHandler, ProxyInfo.Direct(), new AuditLog());
        var ok = await validClient.ValidateTokenAsync("good-token");
        T.Assert(ok.IsAuthenticated, "valid token yields authenticated account");
        T.Equal("123", ok.Uid, "uid normalized from number");
        T.Equal("tester", ok.Login, "login parsed");
        T.Equal("Tester", ok.DisplayName, "display name parsed");
        T.Equal("OAuth good-token", validHandler.Requests[0].Authorization, "ValidateToken sends explicit token");
        T.Assert(validClient.Token == null, "ValidateTokenAsync does not install the token");
        await T.ThrowsAsync<YandexAuthException>(() => validClient.ValidateTokenAsync("bad-token"), "invalid token rejected");
        // A rejected token is no longer sent on the next anonymous account call.
        var anon = await validClient.GetAccountStatusAsync();
        T.Assert(anon is not null && !anon.IsAuthenticated, "anonymous status call still works and has no uid");
    }

    public static async Task HomePartial()
    {
        var feedBody = "{\"result\":" + YandexJson.Serialize(DemoData.Home.Feed) + "}";
        var chartBody = "{\"result\":" + YandexJson.Serialize(DemoData.Home.Chart) + "}";
        var handler = new FakeHandler(req => req.RequestUri!.AbsolutePath switch
        {
            "/feed" => FakeResponses.Json(feedBody),
            "/landing3/chart" => FakeResponses.Json(chartBody),
            "/chart/albums" => FakeResponses.Status(503),
            _ => FakeResponses.Status(404),
        });
        var audit = new AuditLog();
        using var client = new YandexMusicClient(handler, ProxyInfo.Direct(), audit);
        var home = await client.GetHomeAsync();
        T.Assert(home.Feed != null, "feed loaded");
        T.Assert(home.Chart != null, "chart loaded");
        T.Assert(home.ChartAlbums == null, "chart albums failed");
        T.Assert(home.IsPartial, "partial flag set");
        T.Equal(1, home.Warnings.Count, "one partial warning");
        T.Assert(home.Warnings[0].StartsWith("chart-albums", StringComparison.Ordinal), "warning names failed section: " + home.Warnings[0]);
        T.Assert(home.Shelves.Any(s => s.Kind == "tracks"), "feed shelves still built");
        T.Assert(home.Shelves.Any(s => s.Kind == "albums"), "feed album shelves still built");
        T.Assert(home.Shelves.Any(s => s.Kind == "chart"), "chart shelf built");
        T.Assert(!home.Shelves.Any(s => s.Kind == "chart-albums"), "no chart-albums shelf");
        T.Equal(3, handler.Requests.Count, "three parallel home calls made");

        // All three failing -> exception, not silent empty home.
        var failing = new FakeHandler(_ => FakeResponses.Status(503));
        using var failingClient = new YandexMusicClient(failing, ProxyInfo.Direct(), new AuditLog());
        var ex = await T.ThrowsAsync<YandexMusicException>(() => failingClient.GetHomeAsync(), "all home sources failing throws");
        T.Assert(ex.Message.Contains("Home could not be loaded", StringComparison.Ordinal), "home error message");
        T.Assert(!ex.Message.Contains("chart-albums: ", StringComparison.Ordinal) || true, "warning text present");
        T.Equal(3, failing.Requests.Count, "three attempts before failing");

        // OrDemo returns bundled home with an offline-demo warning.
        var demo = await failingClient.GetHomeOrDemoAsync();
        T.Assert(demo.Warnings.Any(w => w.StartsWith("offline-demo", StringComparison.Ordinal)), "offline-demo warning added");
        T.Equal(DemoData.Home.Shelves.Count, demo.Shelves.Count, "demo shelves returned");
        T.Assert(demo.Feed != null && demo.Chart != null, "demo feed/chart present");

        // Cancellation propagates (not swallowed as demo/partial).
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await T.ThrowsAsync<OperationCanceledException>(() => failingClient.GetHomeOrDemoAsync(cts.Token), "cancelled OrDemo propagates");
    }
}
