using System.Net;
using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

internal static class PolicyProxyTests
{
    public static Task PolicyAllowlist()
    {
        var api = EndpointPolicy.ApiHost;
        var allowed = new (string Method, string Path)[]
        {
            ("GET", "/account/status"),
            ("GET", "/feed"),
            ("GET", "/landing3/chart"),
            ("GET", "/landing3/chart/world"),
            ("GET", "/landing3/chart/russia"),
            ("GET", "/chart/albums"),
            ("GET", "/genres"),
            ("GET", "/search"),
            ("GET", "/search/suggest"),
            ("GET", "/tracks"),
            ("GET", "/tracks/18743864"),
            ("GET", "/tracks/18743864/download-info"),
            ("GET", "/albums/9282967/with-tracks"),
            ("GET", "/artists/640570/brief-info"),
            ("GET", "/artists/640570/tracks"),
            ("GET", "/playlist/ed.fa77498c-4011-0aa6-b953-966cd63a42d4"),
            ("GET", "/users/103372440/playlists/2533"),
            ("GET", "/users/103372440/likes/tracks"),
            ("GET", "/users/103372440/likes/albums"),
            ("GET", "/users/103372440/likes/artists"),
            ("GET", "/users/103372440/likes/playlists"),
            ("GET", "/non-music/catalogue"),
            ("GET", "/rotor/stations/dashboard"),
            ("GET", "/get-mp3/signed-path"),
            ("POST", "/tracks"),
        };
        foreach (var (method, path) in allowed)
        {
            var d = EndpointPolicy.Evaluate(method, api, path);
            T.Assert(d.Allowed, $"expected allowed: {method} {path} (reason {d.Reason})");
        }

        // OAuth: only the two POSTs.
        T.Assert(EndpointPolicy.Evaluate("POST", EndpointPolicy.OAuthHost, "/device/code").Allowed, "POST oauth /device/code allowed");
        T.Assert(EndpointPolicy.Evaluate("post", EndpointPolicy.OAuthHost, "/token").Allowed, "POST oauth /token allowed (case-insensitive method)");
        T.Assert(!EndpointPolicy.Evaluate("GET", EndpointPolicy.OAuthHost, "/device/code").Allowed, "GET oauth /device/code denied");
        T.Assert(!EndpointPolicy.Evaluate("POST", EndpointPolicy.OAuthHost, "/authorize").Allowed, "POST oauth /authorize denied");

        // Images: GET only on the two avatar hosts.
        T.Assert(EndpointPolicy.Evaluate("GET", "avatars.yandex.net", "/get-music-content/1/a/400x400").Allowed, "avatars.yandex.net image allowed");
        T.Assert(EndpointPolicy.Evaluate("GET", "avatars.mds.yandex.net", "/get-music-content/1/a/400x400").Allowed, "avatars.mds.yandex.net image allowed");
        T.Assert(!EndpointPolicy.Evaluate("POST", "avatars.yandex.net", "/get-music-content/1/a/400x400").Allowed, "POST image denied");
        T.Assert(!EndpointPolicy.Evaluate("GET", "avatars.yandex.net.evil.example", "/x").Allowed, "avatar lookalike host denied");

        // Stream: GET on *.strm.yandex.net and strm.yandex.net.
        T.Assert(EndpointPolicy.Evaluate("GET", "strm-mar-237.strm.yandex.net", "/music-v2/raw/abc").Allowed, "strm host GET allowed");
        T.Assert(EndpointPolicy.Evaluate("GET", "strm.yandex.net", "/music-v2/raw/abc").Allowed, "strm apex GET allowed");
        T.Assert(!EndpointPolicy.Evaluate("POST", "strm-mar-237.strm.yandex.net", "/music-v2/raw/abc").Allowed, "strm POST denied");
        T.Assert(!EndpointPolicy.Evaluate("GET", "evilstrm.yandex.net", "/x").Allowed, "lookalike strm host denied");
        T.Assert(!EndpointPolicy.Evaluate("GET", "strm.yandex.net.evil.example", "/x").Allowed, "suffix lookalike strm host denied");
        T.Assert(!EndpointPolicy.Evaluate("GET", "music.yandex.ru", "/x").Allowed, "unlisted host denied");

        // Host helper.
        T.Assert(EndpointPolicy.IsHostAllowed("API.MUSIC.YANDEX.NET"), "host check case-insensitive");
        T.Assert(!EndpointPolicy.IsHostAllowed("api.music.yandex.net.evil.example"), "host suffix denied");
        T.Assert(!EndpointPolicy.IsHostAllowed(""), "empty host denied");
        T.Assert(EndpointPolicy.DescribeAllowlist().Count > 10, "allowlist description exposed");

        // audit paths: query-free, media paths redacted.
        T.Equal("/search", EndpointPolicy.AuditPath("api.music.yandex.net", "/search"), "audit path drops query by construction");
        T.Equal("/get-mp3/[redacted]", EndpointPolicy.AuditPath("api.music.yandex.net", "/get-mp3/secret-md5/123/path"), "signed get-mp3 path redacted");
        T.Equal("/[redacted]", EndpointPolicy.AuditPath("strm-mar-237.strm.yandex.net", "/music-v2/raw/secret"), "signed strm path redacted");
        T.Equal("/get-music-content/1/a/400x400", EndpointPolicy.AuditPath("avatars.yandex.net", "/get-music-content/1/a/400x400"), "image path kept");
        return Task.CompletedTask;
    }

    public static Task PolicyDenied()
    {
        var api = EndpointPolicy.ApiHost;
        var denied = new (string Method, string Path)[]
        {
            // Telemetry / ads / engagement / state tracking — must never be called.
            ("POST", "/account/app-metrica-events"),
            ("GET", "/account/app-metrica-events"),
            ("POST", "/account/mark-received-app-metrica-events"),
            ("POST", "/play-audio"),
            ("POST", "/plays"),
            ("GET", "/after-track"),
            ("POST", "/ads/save-ads"),
            ("POST", "/lyric-views"),
            ("POST", "/rotor/station/genre:pop/feedback"),
            ("POST", "/rotor/station/genre:pop/stream"),
            ("POST", "/rotor/session/abc/feedback"),
            ("POST", "/rotor/sessions/feedbacks"),
            ("POST", "/search/feedback"),
            ("POST", "/search/suggestions/q2v/feedback"),
            ("POST", "/streams/progress/sync"),
            ("POST", "/streams/progress/save-current"),
            ("GET", "/music-history"),
            ("POST", "/music-history"),
            ("GET", "/account/experiments"),
            ("GET", "/account/experiments/details"),
            ("GET", "/settings"),
            ("GET", "/account/settings"),
            ("GET", "/permission-alerts"),
            ("POST", "/queues"),
            ("GET", "/queues"),
            ("POST", "/queues/1/update-position"),
            ("GET", "/pins"),
            ("POST", "/pins/1"),
            ("POST", "/promo/feedback"),
            ("POST", "/wheel/feedbacks"),
            ("POST", "/words/cards/feedback"),
            ("POST", "/dynamic-pages/v1/trigger/polling"),
            ("POST", "/users/1/likes/tracks/add-multiple"),
            ("POST", "/users/1/likes/tracks/remove"),
            ("POST", "/users/1/playlists/create"),
            ("POST", "/users/1/playlists/12/name"),
            ("POST", "/users/1/presaves"),
            ("POST", "/loader/upload-url"),
            ("GET", "/library/all-ids"),
            ("GET", "/collection/sync"),
            ("GET", "/availability/tracks"),
            ("GET", "/get-file-info"),
            ("GET", "/tracks/1/full-info"),
            ("GET", "/tracks/1/similar"),
            ("GET", "/tracks/1/lyrics"),
            ("GET", "/tracks/1/supplement"),
            ("GET", "/artists/1/info"),
            ("GET", "/artists/1/similar"),
            ("GET", "/albums/1/related-content"),
            ("GET", "/landing3"),
            ("GET", "/landing3/metatags"),
            ("GET", "/users/1/playlists/list"),
            ("POST", "/albums"),
            ("POST", "/artists"),
            ("POST", "/users/1/playlists"),
            ("GET", "/playlists"),
            ("POST", "/playlists/list"),
            ("GET", "/rotor/stations/list"),
            ("GET", "/rotor/account/status"),
            // Wrong methods on allowed paths.
            ("POST", "/feed"),
            ("POST", "/account/status"),
            ("POST", "/search"),
            ("PUT", "/tracks/1"),
            ("DELETE", "/users/1/likes/tracks"),
            ("PATCH", "/tracks"),
            ("POST", "/tracks/1"),
            ("GET", "/tracks/1/download-info/extra"),
        };
        foreach (var (method, path) in denied)
        {
            var d = EndpointPolicy.Evaluate(method, api, path);
            T.Assert(!d.Allowed, $"expected denied: {method} {path}");
            T.Assert(!string.IsNullOrEmpty(d.Reason), $"denied reason present for {method} {path}");
        }

        // URL-level fail-closed checks.
        string[] badUrls =
        {
            "http://api.music.yandex.net/account/status",
            "https://api.music.yandex.net:8443/account/status",
            "https://user:pass@api.music.yandex.net/account/status",
            "https://api.music.yandex.net.evil.example/account/status",
            "https://evil.example/account/status",
            "ftp://api.music.yandex.net/account/status",
            "https://api.music.yandex.net/tracks/%2f..%2faccount/status",
            "https://api.music.yandex.net//account/status",
        };
        foreach (var url in badUrls)
        {
            var d = EndpointPolicy.EvaluateUrl("GET", new Uri(url));
            T.Assert(!d.Allowed, $"expected denied URL: {url}");
        }

        T.Assert(EndpointPolicy.EvaluateUrl("GET", new Uri("https://api.music.yandex.net/account/status?x=1&y=2")).Allowed, "query on allowed path accepted");
        T.Assert(!EndpointPolicy.Evaluate("GET", api, "account/status").Allowed, "relative path denied");
        T.Assert(!EndpointPolicy.Evaluate("GET", api, "/tracks/1/../../account/status").Allowed, "traversal denied");
        T.Assert(!EndpointPolicy.Evaluate("GET", api, "").Allowed, "empty path denied");
        return Task.CompletedTask;
    }

    public static async Task ProxyParsing()
    {
        // Bare host:port with WinINET bypass rules.
        var p = ProxyResolver.ParseProxyServer("127.0.0.1:10808", "<local>;localhost;127.*;10.*;172.16.*;192.168.*", null, enabled: true);
        T.Assert(p.Mode == ProxyMode.System, "mode system");
        T.Assert(p.UseProxy && !p.IsFailClosed, "bare proxy is usable and not fail-closed");
        T.Equal("http://127.0.0.1:10808", p.HttpProxy, "http proxy normalized");
        T.Equal("http://127.0.0.1:10808", p.EffectiveProxy, "effective proxy");
        var wp = p.CreateWebProxy()!;
        var apiUri = new Uri("https://api.music.yandex.net/account/status");
        T.Assert(!wp.IsBypassed(apiUri), "API host is not bypassed");
        T.Equal("http://127.0.0.1:10808/", wp.GetProxy(apiUri)!.AbsoluteUri, "API goes through explicit proxy");
        T.Assert(wp.IsBypassed(new Uri("http://localhost:1234/x")), "localhost bypassed");
        T.Assert(wp.IsBypassed(new Uri("http://127.0.0.1:1234/x")), "127.* bypassed");
        T.Assert(wp.IsBypassed(new Uri("http://192.168.1.10/x")), "192.168.* bypassed");
        T.Assert(!wp.IsBypassed(new Uri("http://192.169.1.10/x")), "non-matching bypass not applied");

        // WinINET scheme mapping.
        var mapped = ProxyResolver.ParseProxyServer("http=10.0.0.1:8080;https=10.0.0.2:8443;socks=10.0.0.3:1080", null, null, enabled: true);
        T.Equal("http://10.0.0.1:8080", mapped.HttpProxy, "mapped http");
        T.Equal("http://10.0.0.2:8443", mapped.HttpsProxy, "mapped https");
        T.Equal("socks5://10.0.0.3:1080", mapped.SocksProxy, "mapped socks");
        var wpm = mapped.CreateWebProxy()!;
        T.Equal("http://10.0.0.2:8443/", wpm.GetProxy(new Uri("https://api.music.yandex.net/x"))!.AbsoluteUri, "https target uses https proxy");
        T.Equal("http://10.0.0.1:8080/", wpm.GetProxy(new Uri("http://example.test/x"))!.AbsoluteUri, "http target uses http proxy");

        // SOCKS-only configuration (both explicit socks key and bare socks5 URI).
        var s = ProxyResolver.ParseProxyServer("socks=127.0.0.1:1080", null, null, enabled: true);
        T.Equal("socks5://127.0.0.1:1080", s.SocksProxy, "socks only endpoint");
        T.Assert(s.HttpProxy == null && s.HttpsProxy == null, "socks only has no http endpoint");
        var sp = s.CreateWebProxy()!.GetProxy(new Uri("https://api.music.yandex.net/x"))!;
        T.Assert(sp.Scheme == "socks5" && sp.Host == "127.0.0.1" && sp.Port == 1080, "socks proxy used for https target");
        var sb = ProxyResolver.ParseProxyServer("socks5://127.0.0.1:1081", null, null, enabled: true);
        T.Equal("socks5://127.0.0.1:1081", sb.SocksProxy, "bare socks5 URI parsed");
        var s4 = ProxyResolver.ParseProxyServer("socks4=127.0.0.1:1082", null, null, enabled: true);
        T.Equal("socks4://127.0.0.1:1082", s4.SocksProxy, "socks4 endpoint parsed");

        // Direct / disabled.
        var d = ProxyResolver.ParseProxyServer("", null, null, enabled: false);
        T.Assert(d.IsDirect && !d.UseProxy && !d.IsFailClosed, "disabled proxy with no PAC resolves direct");
        T.Assert(d.CreateWebProxy() == null, "direct has no web proxy");

        // Fail-closed configurations.
        var f1 = ProxyResolver.ParseProxyServer("", null, null, enabled: true);
        T.Assert(f1.IsFailClosed && f1.UseProxy == false, "enabled but empty ProxyServer => fail-closed");
        T.Assert(f1.EffectiveProxy == null, "fail-closed exposes no endpoint");
        var f2 = ProxyResolver.ParseProxyServer("", null, "http://pac.example/proxy.pac", enabled: true);
        T.Assert(f2.IsFailClosed && f2.AutoConfigUrl == "http://pac.example/proxy.pac", "PAC-only => fail-closed");
        var f3 = ProxyResolver.ParseProxyServer("", null, "http://pac.example/proxy.pac", enabled: false);
        T.Assert(f3.IsFailClosed, "PAC with ProxyEnable off => fail-closed");
        T.Assert(f2.Description.Contains("fail-closed"), "description names fail-closed");
        T.Assert(ProxyResolver.ParseProxyServer("http=", null, null, enabled: true).IsFailClosed, "empty mapping => fail-closed");

        // Resolver modes.
        T.Assert(ProxyResolver.Resolve(ProxyMode.Direct).IsDirect, "Resolve(Direct)");
        var custom = ProxyResolver.Resolve(ProxyMode.Custom, "127.0.0.1:10808");
        T.Assert(custom.Mode == ProxyMode.Custom && custom.UseProxy && custom.EffectiveProxy == "http://127.0.0.1:10808", "Resolve(Custom)");
        var customHttp = ProxyResolver.Resolve(ProxyMode.Custom, "http://127.0.0.1:10808");
        T.Equal("http://127.0.0.1:10808", customHttp.EffectiveProxy, "Resolve(Custom) with scheme");
        await T.ThrowsAsync<ProxyConfigurationException>(() => { ProxyResolver.Resolve(ProxyMode.Custom, ""); return Task.CompletedTask; }, "Custom without address throws");
        await T.ThrowsAsync<ProxyConfigurationException>(() => { ProxyResolver.ParseProxyServer("not a proxy !!", null, null, enabled: true); return Task.CompletedTask; }, "malformed proxy endpoint throws fail-closed");

        // Transport construction for fail-closed must throw, never silently go direct.
        await T.ThrowsAsync<ProxyConfigurationException>(() => { ProxyResolver.CreateSocketsHandler(f1); return Task.CompletedTask; }, "CreateSocketsHandler(fail-closed) throws");

        // Fail-closed behaviour in practice: an unreachable explicit proxy must not fall back to a direct connection.
        using (var unreachable = new YandexMusicClient(ProxyResolver.Resolve(ProxyMode.Custom, "127.0.0.1:1")))
        {
            var result = await unreachable.TestConnectionAsync();
            T.Assert(!result.Success, "unreachable explicit proxy must fail (no silent direct fallback)");
            T.Assert(result.Error != null && result.Error.Length > 0, "failure reason reported");
            T.Info("unreachable proxy probe failed as expected: " + result.Error);
        }

        // System registry read (environment-dependent, must not throw a non-proxy error).
        try
        {
            var sys = SystemProxyReader.Read();
            T.Info("system proxy: " + sys.Description);
            if (sys.UseProxy)
            {
                T.Assert(!string.IsNullOrEmpty(sys.EffectiveProxy), "system proxy endpoint present");
                T.Assert(sys.EffectiveProxy!.StartsWith("http://", StringComparison.Ordinal) || sys.EffectiveProxy.StartsWith("socks", StringComparison.Ordinal), "system proxy scheme sane");
            }
        }
        catch (ProxyConfigurationException ex2)
        {
            T.Info("system proxy resolved fail-closed: " + ex2.Message);
        }
    }
}
