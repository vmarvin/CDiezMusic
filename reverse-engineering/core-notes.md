# CDiezMusic.Core — implementation notes

**Status:** implemented, builds clean, self-tests pass (36 passed, 0 failed, 0 skipped on 2026-12-27; v2.1.0 adds two-way own-playlist editing under opt-in server sync (create/rename/delete/add/remove tracks, fresh revision + 412 retry, 35 tests); v2.0.0 rebranded the app as C-Diez Music / Си-Диез and added legacy YandexMusicWpf → CDiezMusic migration).
**Owner:** core-dev · **Task:** task-4 · **Namespace:** `CDiezMusic.Core` (single `using CDiezMusic.Core;`)
**Scope:** `src/CDiezMusic.Core/` (library), `tests/CDiezMusic.Core.Tests/` (console self-test runner), this note.
The WPF UI (`src/CDiezMusic.Wpf/`) is owned by the lead; this note covers the Core side.

The library has **no third-party NuGet packages** (net8.0, BCL only) and no embedded analytics, ads,
cookies, device fingerprinting, playback reporting or tracking headers. It is an independent
reconstruction; no target-app embedded secrets are used. OAuth uses only the public Android
Music client credentials from the open-source reference.

---

## 1. Source map

| File(s) | Purpose |
|---|---|
| `YandexMusicClient.cs` (+ `.OAuth.cs`, `.Media.cs`, `.Demo.cs`) | API calls, OAuth device flow, stream resolution, image/text/stream downloads, connectivity test, demo fallbacks |
| `Models/CatalogModels.cs`, `FeedSearchModels.cs`, `ArtistDetailModels.cs`, `OAuthModels.cs` | Tolerant API models, `AccountStatus`, `StreamInfo`, `OAuthToken`, `DeviceCodeResponse`, `AppPaths`, `OAuthCredentials` |
| `Json/YandexJson.cs` | Shared `JsonSerializerOptions`, tolerant string converter (polymorphic titles, numeric ids), `SearchBestConverter`, `PodcastEntityConverter` |
| `Privacy/EndpointPolicy.cs` | Hard-coded allowlist (host + scheme + port + method + path), audit path redaction, allowlist description for UI |
| `Privacy/PrivacyHandler.cs` | Single HTTP chokepoint: policy check, header minimization, manual per-hop redirect checks, audit entries |
| `Privacy/AuditLog.cs` | Bounded thread-safe in-memory audit log, `AuditEntry`, events |
| `Proxy/ProxyInfo.cs` | `ProxyMode`, `ProxyInfo`, explicit `IWebProxy` with per-scheme endpoints and WinINET-style bypass |
| `Proxy/ProxyResolver.cs` | HKCU WinINET reader (`SystemProxyReader`), parser, resolver, `SocketsHttpHandler` factory (fail-closed) |
| `StreamUrlDeriver.cs` | Pure MD5/direct-URL derivation + defensive XML parser |
| `Local/LocalLibrary.cs`, `SettingsStore.cs`, `Dpapi.cs`, `AtomicFile.cs` | Local library, settings, DPAPI token store, atomic writes |
| `Demo/*.json` + `Demo/DemoData.cs` | Embedded sanitized live responses and offline demo accessors |
| `OAuthDefaults.g.cs` + `tools/extract_oauth_defaults.py` | Generated public client id/secret extraction from the reference and its reproducible regeneration script (value never printed; see §6) |
| `tests/CDiezMusic.Core.Tests/` | Console runner (`--offline`, `--no-live`); `last-run.log` holds the latest full output (no secrets/URLs) |

---

## 2. Public API (what the UI compiles against)

Everything is in `namespace CDiezMusic.Core`.

### `YandexMusicClient` (sealed, `IDisposable`)

```csharp
public YandexMusicClient(ProxyInfo? proxy = null, AuditLog? auditLog = null);       // null proxy => ProxyMode.System
public YandexMusicClient(HttpMessageHandler innerHandler, ProxyInfo? proxy = null, AuditLog? auditLog = null); // tests/DI
public ProxyInfo Proxy { get; }
public AuditLog Audit { get; }
public string? Token { get; set; }                 // in-memory only; never logged
public event Action<string?>? TokenChanged;        // raised on actual change (arg = new token / null; do not log)
public event EventHandler? TokenInvalidated;        // raised only when a token-bearing 401 cleared the token

// account / home / search / details
Task<AccountStatus> GetAccountStatusAsync(CancellationToken ct = default);
Task<AccountStatus> ValidateTokenAsync(string token, CancellationToken ct = default);
Task<FeedResult> GetFeedAsync(CancellationToken ct = default);
Task<Chart> GetChartAsync(string? region = null, CancellationToken ct = default);
Task<ChartAlbums> GetChartAlbumsAsync(CancellationToken ct = default);
Task<HomeData> GetHomeAsync(CancellationToken ct = default);          // feed+chart+chart albums in parallel, partial tolerant
Task<HomeData> GetHomeOrDemoAsync(CancellationToken ct = default);    // demo result carries "offline-demo: ..." warning
Task<SearchResult> SearchAsync(string query, string type = "all", int page = 0, CancellationToken ct = default);
Task<AlbumDetail> GetAlbumAsync(string id, CancellationToken ct = default);
Task<ArtistDetail> GetArtistAsync(string id, CancellationToken ct = default); // brief-info + best-effort first /tracks page
Task<ArtistTracksPage> GetArtistTracksAsync(string id, int page = 0, int pageSize = 50, CancellationToken ct = default);
Task<PlaylistDetail> GetPlaylistAsync(string id, string? kind = null, CancellationToken ct = default);
     // one arg: "uid:kind" or a playlist UUID; or explicit kind: GetPlaylistAsync(uid, kind)
Task<PlaylistDetail> GetUserPlaylistAsync(string uid, string kind, CancellationToken ct = default);
Task<PodcastsData> GetPodcastsAsync(CancellationToken ct = default);
Task<List<Track>> GetTracksAsync(IEnumerable<string> ids, CancellationToken ct = default); // read-only POST /tracks batch
Task<List<Track>> GetLikedTracksAsync(string uid, CancellationToken ct = default);          // likes refs -> batch tracks

// media
Task<StreamInfo> ResolveStreamAsync(string trackId, string? token = null, bool preferFull = true, CancellationToken ct = default);
Task<byte[]?> GetImageBytesAsync(string? coverUri, int size = 400, CancellationToken ct = default);
Task<bool> DownloadImageAsync(string? coverUri, string destinationPath, int size = 400, CancellationToken ct = default);
Task<bool> DownloadStreamAsync(string directUrl, string destinationPath, IProgress<double>? progress = null, CancellationToken ct = default);
Task<string?> DownloadTextAsync(string url, CancellationToken ct = default);

// OAuth device flow
Task<DeviceCodeResponse> RequestDeviceCodeAsync(CancellationToken ct = default);
Task<OAuthToken?> PollDeviceTokenAsync(string deviceCode, CancellationToken ct = default); // null = authorization_pending
Task<OAuthToken> WaitForDeviceTokenAsync(DeviceCodeResponse code, CancellationToken ct = default);

// health
Task<ConnectionTestResult> TestConnectionAsync(CancellationToken ct = default); // no throw for network errors

// demo fallbacks (substitute bundled DemoData only for YandexMusicException/HttpRequestException; cancellation propagates)
Task<SearchResult> SearchOrDemoAsync(string query, string type = "all", int page = 0, CancellationToken ct = default);
Task<AlbumDetail> GetAlbumOrDemoAsync(string id, CancellationToken ct = default);
Task<ArtistDetail> GetArtistOrDemoAsync(string id, CancellationToken ct = default);
Task<PlaylistDetail> GetPlaylistOrDemoAsync(string id, string? kind = null, CancellationToken ct = default);
Task<PodcastsData> GetPodcastsOrDemoAsync(CancellationToken ct = default);
```

`Token` is not persisted automatically. The UI decides: `TokenStore.SaveToken(client.Token)` after a
successful poll / paste, `TokenStore.LoadToken()` → `client.Token = ...` at startup, `TokenStore.Clear()`
on sign-out. On a token-bearing 401 the client clears its in-memory token, raises
`TokenInvalidated`/`TokenChanged`, and retries the call once anonymously (never a loop); `TokenStore` is
not touched by the client. `ValidateTokenAsync(token)` validates a pasted token without installing it.

`ConnectionTestResult { Success, StatusCode, Error, DurationMs, Proxy, IsAuthenticated, Uid }`.
`GetHomeOrDemoAsync` returns the bundled demo with a warning starting `offline-demo:` so the UI can
show a Demo badge; other `*OrDemoAsync` return `DemoData` items (UI knows it called the OrDemo variant).

### Proxy / privacy

```csharp
public enum ProxyMode { System = 0, Direct = 1, Custom = 2 }
public sealed class ProxyInfo {
    ProxyMode Mode; bool UseProxy; string? ProxyServer, HttpProxy, HttpsProxy, SocksProxy, BypassList, AutoConfigUrl;
    bool IsFailClosed; string? FailureReason; bool IsDirect; string? EffectiveProxy; string Description;
    IWebProxy? CreateWebProxy(); static ProxyInfo Direct(ProxyMode mode = ProxyMode.Direct);
}
public static class ProxyResolver {
    ProxyInfo Resolve(ProxyMode mode, string? customProxy = null);          // System reads HKCU; Custom requires address
    ProxyInfo ParseProxyServer(string? proxyServer, string? bypass = null, string? autoConfigUrl = null,
                               bool enabled = true, ProxyMode mode = ProxyMode.System);
    SocketsHttpHandler CreateSocketsHandler(ProxyInfo proxy);              // throws on IsFailClosed
}
public static class SystemProxyReader { ProxyInfo Read(); }                 // HKCU ...\Internet Settings

public static class EndpointPolicy {
    PolicyDecision Evaluate(string method, string host, string path);
    PolicyDecision EvaluateUrl(string method, Uri uri);  // https only, port 443 only, no userinfo
    bool IsHostAllowed(string? host); bool IsMediaPath(string host, string path);
    string AuditPath(string host, string path);          // query-free; signed media paths => /[redacted]
    IReadOnlyList<string> DescribeAllowlist();
}
public sealed class AuditLog { int Capacity; IReadOnlyList<AuditEntry> Entries; int Count; IReadOnlyList<AuditEntry> Recent(int n);
    void Clear(); event Action<AuditEntry>? EntryAdded; event EventHandler? Changed; }
public sealed class AuditEntry { DateTimeOffset Timestamp; string Method, Host, Path; int? Status; long DurationMs; bool Allowed, Blocked; string? Reason; }
public sealed class EndpointBlockedException : YandexMusicException { Host, Path, Reason, Method }
```

Exceptions: `YandexMusicException` (base; Method/Path/StatusCode), `YandexApiException` (+ErrorName),
`YandexAuthException` (+ErrorCode/ErrorDescription), `EndpointBlockedException`, `StreamUnavailableException`,
`ProxyConfigurationException`. Messages never contain tokens, query strings or signed URLs.

### Models (selected members; see source for the full set)

- `AccountStatus { Account, Permissions, Advertisement, Subscription, Plus, IsAuthenticated, Uid, Login, DisplayName, HasPlus, HasMusicSubscription }`;
  `Account { Uid, Login, FullName, DisplayName, FirstName, SecondName, Region, RegionCode, ServiceAvailable, DefaultEmail, Now, ... }`;
  `Permissions { Until, Values, Default }`. Both camelCase anonymous fields and snake_case authenticated fields are accepted.
- `Track { Id, RealId, Title, Version, Major, Available, AvailableForPremiumUsers, DurationMs, PreviewDurationMs, Artists, Albums,
  CoverUri, OgImage, LyricsInfo, LyricsAvailable, TrackSource, ...; CoverUrl, CoverUrlFor(size), ArtistsText, TitleWithVersion, Duration, IsPlayable }`.
- `Album` / `AlbumDetail : Album { Id, Title, Type, MetaType, Year, ReleaseDate, CoverUri, Cover, OgImage, Genre, TrackCount, LikesCount,
  Artists, Labels (List<string>), Available, AvailableForPremiumUsers, Volumes (List<List<Track>>), Pager, Tracks (flattened), CoverUrl, ArtistsText, IsPlayable }`.
- `Artist { Id, Name, Various, Composer, Cover, OgImage, Genres, LikesCount, Counts, Available, ...; CoverUrl, CoverUrlSmall }`.
- `ArtistDetail { Artist, ListCounts (Dictionary<string,int>?), Albums, AlsoAlbums, PopularTracks, SimilarArtists, LastReleaseIds,
  Playlists, Videos, AllCovers, HasTrailer, Tracks, TracksPager, TracksUnavailable }`;
  `ArtistTracksPage { Pager, Tracks }`.
- `Playlist` / `PlaylistDetail : Playlist { Owner, PlaylistUuid, Available, Uid, Kind, Title, Description, DescriptionFormatted,
  Revision, Snapshot, TrackCount, DurationMs, Cover, OgImage, Tags, LikesCount, Pager, TrackEntries (raw wrappers), Tracks (full List<Track>),
  CoverUrl, CoverUrlFor(size), OwnerName, OwnerUid, Key, IsPlayable }`.
  `PlaylistTrackEntry { Id, OriginalIndex, Timestamp, Track, Recent, OriginalShuffleIndex }`; `Owner { Uid, Login, Name, Sex, Verified }`.
- `FeedResult { CanGetMoreEvents, IsWizardPassed, GeneratedPlaylists, Headlines, Today, Days, TracksToPlay (all full tracks from days) }`;
  `FeedDay { Day, Events, TracksToPlay, TracksToPlayWithAds }`; `FeedEvent { Id, Type, TypeForFrom, Title, Genre, Message, Tracks, Albums,
  Playlists, Artists, Promo, Extra, RadioIsAvailable }`; `FeedTrackWrapper { Type, Track }`; `Headline { Type, Id, Message, Title, Color }`.
- `HomeData { Feed, Chart, ChartAlbums, Shelves, Warnings, IsPartial, IsEmpty }`; `HomeShelf { Kind, Title, Subtitle, Genre, Tracks, Albums, Playlists, Count }`.
  `HomeShelf.Kind`: `"tracks"`, `"albums"`, `"playlists"`, `"chart"`, `"chart-albums"`.
  `HomeData.Create(feed, chart, chartAlbums, warnings)` builds shelves; `GetHomeAsync` calls it.
- `Chart { Id, Type, TypeForFrom, Title, ChartDescription, Menu, ChartPlaylist (JSON "chart"), Tracks, CoverUrl }`;
  `ChartMenu { Items }`; `ChartMenuItem { Title, Url, Selected }`.
  `ChartAlbums { ChartType, TypeForFrom, Title, Description, BackgroundImageUrl, ChartPositions, Albums }`;
  `ChartAlbumPosition { Album, ChartPosition (object {Position, Progress, Shift}), Position (int? convenience) }`.
- `SearchResult { Text, MisspellCorrected, Nocorrect, SearchRequestId, Type, Page, PerPage, Best, Tracks, Albums, Artists, Playlists,
  Podcasts, PodcastEpisodes (JSON "podcast_episodes"), BestTrack, IsEmpty, WithText(text) }`;
  `SearchBlock<T> { Total, PerPage, Order, Results, IsEmpty, Count }`;
  `SearchBest { Type, Track, Album, Artist, Playlist, Podcast, Raw, Title, IsEmpty }` (parsed by `type`).
- `PodcastsData { Title, Blocks, Shelves }`; `PodcastBlock { Id, Type, TypeForFrom, Title, Entities, Playlists, Albums, Tracks }`;
  `PodcastEntity { Id, Type, Title, Url, Playlist, Album, Track, Raw, DisplayTitle }`; `PodcastShelf { Id, Title, Kind, Playlists, Albums, Tracks, Count }`.
- `StreamInfo { TrackId, Url, DirectUrl, Preview, IsPreview, IsFull, DurationMs, TrackDurationMs, PreviewDurationMs, Codec,
  BitrateKbps, Gain, ResolvedAt }` — `ToString()` redacts the URL. `DownloadInfoItem { Codec, Gain, Preview, DownloadInfoUrl, Direct, BitrateInKbps }`.
- `ImageUrl.Resolve(string? coverUri, string? ogImage = null, int size = 400)`; `ImageUrl.DefaultSize = 400`.
- `OAuthCredentials.ClientId`, `OAuthCredentials.DeviceName`, `OAuthCredentials.IsEnvironmentOverride`;
  `DeviceCodeResponse { DeviceCode, UserCode, VerificationUrl, ExpiresIn, Interval }`; `OAuthToken { AccessToken, RefreshToken, ExpiresIn, TokenType, ObtainedAt, ExpiresAt }`
  (both redact codes/tokens in `ToString()`).
- JSON helper: `YandexJson.Options`, `YandexJson.WriteOptions`, `YandexJson.Deserialize<T>`, `YandexJson.TryDeserialize<T>`, `YandexJson.Serialize`.

### Local stores

```csharp
public static class AppPaths {
    string DataDirectory;      // %LocalAppData%\CDiezMusic
    string ResolvedDataDirectory; // YM_DATA_DIR override (tests/portable) else DataDirectory
    string LibraryFile;        // ...\library.json
    string SettingsFile;       // ...\settings.json
    string TokenFile;          // ...\session.dat
    string CacheDirectory;     // ...\cache
}
public sealed class LocalLibrary {
    LocalLibrary(string? path = null, bool autoSave = true); string FilePath; bool AutoSave; event EventHandler? Changed;
    IReadOnlyList<Track> LikedTracks; IReadOnlyList<Album> SavedAlbums; IReadOnlyList<Artist> SavedArtists;
    IReadOnlyList<Playlist> SavedPlaylists; IReadOnlyList<LocalAudioFile> LocalAudioFiles; int ...Count; DateTimeOffset UpdatedAt;
    bool IsTrackLiked(string? id); Track? FindLikedTrack(string? id); bool AddLikedTrack(Track); bool RemoveLikedTrack(string? id); bool ToggleTrackLike(Track);
    bool IsAlbumSaved(string? id); Album? FindAlbum(string? id); bool AddAlbum(Album); bool RemoveAlbum(string? id); bool ToggleAlbum(Album);
    bool IsArtistSaved(string? id); Artist? FindArtist(string? id); bool AddArtist(Artist); bool RemoveArtist(string? id); bool ToggleArtist(Artist);
    bool IsPlaylistSaved(string? key); Playlist? FindPlaylist(string? key); bool AddPlaylist(Playlist); bool RemovePlaylist(string? key); bool TogglePlaylist(Playlist);
         // playlist keys: uuid or "uid:kind"
    bool IsLocalAudioFileAdded(string? path); LocalAudioFile? FindLocalAudioFile(string? path);
    LocalAudioFile AddLocalAudioFile(string path, string? title = null, string? artist = null, string? album = null, long? durationMs = null);
    LocalAudioFile AddLocalAudioFile(LocalAudioFile file); bool RemoveLocalAudioFile(string? path);
    LocalLibraryData Export(); void Reload(); void Save(); void ClearAll();
}
public sealed class LocalAudioFile { FilePath, Title, Artist, Album, DurationMs, AddedAt; Id, DisplayTitle, Exists }
public sealed class LocalLibraryData { Version, UpdatedAt, LikedTracks, SavedAlbums, SavedArtists, SavedPlaylists, LocalAudioFiles }
public sealed class AppSettings { Theme = "Dark"; ProxyMode = ProxyMode.System; CustomProxy; Volume = 0.8; CacheLimitMb = 512; Clone(); Normalize(); }
public sealed class SettingsStore { SettingsStore(string? path = null); string FilePath; AppSettings Current; AppSettings Load(); void Save(); void Save(AppSettings); void Reset(); event EventHandler? Changed; }
public sealed class TokenStore { TokenStore(string? path = null); string FilePath; bool HasToken; void SaveToken(string token); string? LoadToken(); void Clear(); }
```

Mutation semantics: `Add*` returns true when newly added, false when refreshing an existing entry; `Remove*`/`Toggle*`
return whether the item is now present/removed; `Toggle*` returns the **new** saved state; `Changed` is raised once
after each mutation/reload. Auto-save writes atomically (temp file + rename-over) on each mutation; a corrupt or
missing `library.json` / `settings.json` yields empty/default state (no crash); `Reload()` re-reads. `ClearAll()` does
not delete audio files from disk.

### Demo

`DemoData` (static): `IsDemo = true`, `HasAudio = false`, `Banner`, `Home`, `Search(string? text = null)`,
`Album(string? id = null)`, `Artist(string? id = null)`, `Playlist(string? id = null)`, `Podcasts`, `Account`,
`Stream` (always null — no copyrighted audio bundled). `Album/Artist/Playlist` ignore the optional id and return the
curated sample; `DemoData.Home.Warnings` contains `"offline-demo"`. `ArtistDetail.Tracks` is populated from
`PopularTracks` for demo so the artist page has content.

Embedded assets (`src/CDiezMusic.Core/Demo/`, ~1.9 MB total): `feed.json`, `chart.json`, `chart_albums.json`,
`nonmusic.json`, `search_all.json` copied from `.scratch/live/`; `album.json`, `artist.json`, `playlist.json` copied
from `reverse-engineering/api/samples/*_summary.json`. They are sanitized samples (no tokens/signed URLs; playlist
owner login/name redacted upstream). Demo cover URLs are templates; the UI may still fetch images live (not bundled).

---

## 3. Privacy guard

Every request from `YandexMusicClient` — API, OAuth, images, download-info XML, derived media, text, redirects —
goes through `PrivacyHandler`, which wraps `SocketsHttpHandler` (or the injected test transport). There is no
alternate `HttpClient` in Core.

**Transport settings:** `SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = None,
ConnectTimeout = 15 s, PooledConnectionIdleTimeout = 2 min, PooledConnectionLifetime = 10 min, MaxConnectionsPerServer = 8,
UseProxy = true/Proxy = explicit IWebProxy, or UseProxy = false for Direct }`. API calls use a linked 25 s
cancellation timeout (`ApiTimeout`); image fetch 20 s; stream downloads use only the caller token (no overall cap);
`TestConnectionAsync` uses the API path. No certificate-validation bypass. No proxy fallback to direct.

**Headers:** handler keeps only `User-Agent` (sets `CDiezMusic/1.0` if absent), `Accept` (sets `application/json`
if absent), and `Authorization` only for ordinary `api.music.yandex.net` API calls; it strips `Authorization` from
`/get-mp3/*`, stream hosts, images, OAuth and any other host, and strips `Cookie`, `Referer`, `Origin`, all
`X-Yandex-*`, and any other unexpected request header. No `X-Yandex-Music-Device`/`X-Yandex-Music-Client` is ever
sent. `Authorization` format is `OAuth <token>`; the token is never put in a URL and is never forwarded on redirect to a
different host or to a media URL. Cookies are neither persisted nor replayed (`UseCookies=false`, no cookie jar).

**Allowlist** (default deny; `EndpointPolicy` — exact path patterns, regex-anchored):

- `GET api.music.yandex.net`: `/account/status`, `/feed`, `/landing3/chart` (+ `/landing3/chart/{region}`),
  `/chart/albums`, `/genres`, `/search`, `/search/suggest`, `/tracks` (GET batch), `/tracks/{id}`,
  `/tracks/{id}/download-info`, `/albums/{id}/with-tracks`, `/artists/{id}/brief-info`, `/artists/{id}/tracks`,
  `/playlist/{uuid}`, `/users/{uid}/playlists/{kind}` (explicitly not `list`), `/users/{uid}/likes/{tracks|albums|artists|playlists}`,
  `/non-music/catalogue`, `/rotor/stations/dashboard`, `/get-mp3/*` (signed download-info XML + derived media).
- `POST api.music.yandex.net/tracks` only (read-only batch fetch, form body — the actual batch endpoint; used when
  resolving liked track refs). No other API POST/PUT/PATCH/DELETE.
- `POST oauth.yandex.ru/device/code`, `POST oauth.yandex.ru/token` only.
- `GET avatars.yandex.net/*`, `GET avatars.mds.yandex.net/*` (images only).
- `GET *.strm.yandex.net/*` and `GET strm.yandex.net/*` (signed media only).

**Explicitly denied examples (tested):** `/account/app-metrica-events`, `/account/mark-received-app-metrica-events`,
`/play-audio`, `/plays`, `/after-track`, `/ads/save-ads`, `/lyric-views`, `/rotor/station/*/feedback|stream`,
`/rotor/session*/feedback(s)`, `/search/feedback`, `/search/suggestions/q2v/feedback`, `/streams/progress/*`,
`/music-history*`, `/account/experiments*`, `/settings`, `/account/settings`, `/permission-alerts`, `/queues*`,
`/pins*`, `/promo/feedback`, `/wheel/feedbacks`, `/words/cards/feedback`, `/dynamic-pages/v*/trigger/*`,
`/users/*/likes/*/add-multiple|remove`, playlist mutations, `/users/*/presaves*`, `/loader/upload-url`,
`/library/all-ids`, `/collection/sync`, `/availability/tracks`, `/get-file-info`, `/tracks/{id}/full-info|similar|lyrics|supplement`,
`/artists/{id}/info|similar`, `/albums/{id}/related-content`, `/landing3` (bare), `/landing3/metatags`,
`/users/{uid}/playlists/list`, `POST /albums`, `POST /artists`, `POST /users/{uid}/playlists`, `/playlists*`,
`/rotor/stations/list`, `/rotor/account/status`, and any non-GET on ordinary paths. Hosts not in the allowlist, non-HTTPS,
non-443 ports, userinfo, path traversal (`..`, `%2e`, `%2f`, `%5c`, `%00`, `//`, `\`) are denied. `EvaluateUrl`
relies on standard `Uri` normalization; normalized dot-segments resolve to the canonical path, which is then checked
against the allowlist (they cannot escape it). `EndpointPolicy.Evaluate(method, host, rawPath)` rejects raw traversal
sequences directly.

**Audit:** each attempt (allowed, blocked, redirect hop) appends `AuditEntry { Timestamp, Method, Host, Path, Status,
DurationMs, Allowed, Blocked, Reason }`. Path never includes query/fragment/body; signed media paths become
`/get-mp3/[redacted]` (api host) or `/[redacted]` (strm hosts); `Reason` is a fixed policy/network code
(`host-not-allowed`, `path-not-allowlisted`, `method-not-allowlisted`, `oauth-endpoint-not-allowlisted`,
`path-traversal`, `network-error`, `timeout`, `cancelled`). No headers, tokens, cookies, query text, OAuth codes,
request/response bodies or signed URLs are stored. Blocked attempts never reach the transport (`EndpointBlockedException`)
and are audited with `Status=null, Allowed=false`. Redirects are followed manually (max 5, GET only) with a fresh
policy check + audit per hop; a redirect to a non-allowlisted host is blocked before sending. Audit is in-memory only
(bounded default 500, `Recent(n)`, `Clear`, `EntryAdded`, `Changed`); it is not written to disk.

---

## 4. Proxy

- `SystemProxyReader.Read()` reads HKCU `Software\Microsoft\Windows\CurrentVersion\Internet Settings`:
  `ProxyEnable`, `ProxyServer`, `ProxyOverride`, `AutoConfigURL`. Non-Windows resolves to direct.
- `ProxyServer` forms: bare `host:port`; WinINET mapping `http=...;https=...;socks=...` (also `socks4`, `socks5`,
  `socks5h`); SOCKS bare URI. `http=`/`https=` default to `http://host:port` (HTTP CONNECT for HTTPS);
  `socks=`/`socks5=` → `socks5://host:port`; `socks4=` → `socks4://host:port`. FTP/unknown keys ignored.
- `EffectiveProxy` prefers `HttpsProxy`, then `HttpProxy`, then `SocksProxy`; `ExplicitWebProxy.GetProxy` picks
  `_https ?? _http ?? _socks` for HTTPS targets, `_http ?? _https ?? _socks` for HTTP targets. Bypass rules follow
  WinINET style: `<local>` (loopback/single-label hosts), exact hosts, wildcards (`127.*`, `10.*`, `172.16.*`,
  `192.168.*`), optional `:port`; bypassed destinations return the destination URI (no proxy); all others return the
  configured proxy. `GetProxy` never returns null for a non-bypassed host — it either routes via proxy or throws.
- **Fail-closed:** `ProxyEnable=1` with empty `ProxyServer`, only `AutoConfigURL` (PAC evaluation is not implemented),
  unparseable endpoints, or `ProxyMode.Custom` with a blank address produce `ProxyInfo.IsFailClosed=true` and
  `ProxyResolver.CreateSocketsHandler` throws `ProxyConfigurationException`; the client constructor throws. A PAC-only
  system configuration deliberately fails closed rather than silently going direct (documented limitation; user can
  choose Custom/Direct explicitly). An enabled but unreachable proxy yields a network error/timeout and no direct
  fallback (verified with `127.0.0.1:1` in the proxy test; `TestConnectionAsync` returns `Success=false`).
- `ProxyInfo.CreateWebProxy()` returns the explicit `IWebProxy` (or null for direct); `SocketsHttpHandler` receives it
  via `Proxy` + `UseProxy=true`; Direct sets `UseProxy=false, Proxy=null`. `ProxyConfigurationException` from
  `Resolve` is the only error type for invalid user proxy input.

---

## 5. Stream resolution & media downloads

`ResolveStreamAsync(trackId, token, preferFull)`:

1. `GET /tracks/{id}/download-info` (token = explicit arg, else client token, only when `preferFull`; else anonymous).
   Also best-effort `GET /tracks/{id}` for duration metadata (in parallel; failure ignored).
   A token-bearing 401 clears the token and retries once anonymously (preview).
2. Choose item: `preferFull` → non-preview first, then highest bitrate; `!preferFull` → preview first (no token sent to
   download-info). `DownloadInfoUrl` is fetched unsigned (no Authorization) through the privacy handler.
3. Parse XML defensively (`DtdProcessing=Prohibit`, no external resolver) → `host/path/ts/s`.
4. `md5 = MD5("XGRlBW9FXlekgbPrRHuSiA" + path[1:] + s)` lowercase hex; URL =
   `https://{host}/get-mp3/{md5}/{ts}{path}`. The derived URL is passed through `EndpointPolicy.EvaluateUrl` — a host
   outside the media allowlist is refused.
5. `StreamInfo.Preview = item.preview`; `DurationMs` = preview duration when preview (`previewDurationMs` or 30000
   fallback), else track `durationMs`; `TrackDurationMs`/`PreviewDurationMs` kept separately. `preferFull`/token is
   best-effort; **no full-track guarantee without a token** and authenticated full/lossless playback was not verified
   (no login completed).

The signed URL lives only in `StreamInfo.Url` (in-memory) and is never logged/persisted; `ToString()` redacts it.
`DownloadStreamAsync(directUrl, destinationPath, progress, ct)` accepts only media URLs (`*.strm.yandex.net` or
`api.music.yandex.net/get-mp3/*`), goes through the same proxy/privacy handler with no Authorization, writes a
`.part-*` temp file in the destination directory, reports progress 0..1 when Content-Length is known, then
`File.Move(temp, dest, overwrite:true)`; returns false on HTTP/IO/blocked failure, throws on caller cancellation.
`GetImageBytesAsync(coverUri, size)` builds `https://{coverUri with %% -> {size}x{size}}` (or absolute/ogImage),
fetches through the handler with `Accept: image/*`, no auth/cookies, returns null for missing/blocked/non-success.
`DownloadImageAsync` writes atomically. `DownloadTextAsync(url)` fetches text through the same handler; hosts outside
the current allowlist are refused (so lyrics on an unlisted host cannot be fetched until the allowlist is extended).
Lyrics endpoints are intentionally not implemented yet (auth required; host/shape unverified; not in allowlist).

Stream derivation vector (test): path `/some/path/file.mp3`, `s=abcdef123456` → md5
`859833f1c45c356ca713594a5fdf3f34` → `https://strm-test.strm.yandex.net/get-mp3/859833f1c45c356ca713594a5fdf3f34/1700000000/some/path/file.mp3`.

---

## 6. OAuth device flow

- Public client credentials are the public Android Music client pair documented by the open-source reference
  `MarshalX/yandex-music-api`; they were extracted programmatically from
  `.tools/ref/yandex-music-api-main/yandex_music/_client/device_auth.py` (`_DEFAULT_CLIENT_ID`,
  `_DEFAULT_CLIENT_SECRET`) into generated `src/CDiezMusic.Core/OAuthDefaults.g.cs` by
  `python src/CDiezMusic.Core/tools/extract_oauth_defaults.py` (regenerable; prints only the public client id and
  secret length). **The secret value is not printed
  in this note, test output, logs or audit.** No target-app embedded credentials are used. Env
  `YM_OAUTH_CLIENT_ID` / `YM_OAUTH_CLIENT_SECRET` override each value at runtime (`OAuthCredentials.IsEnvironmentOverride`).
- `RequestDeviceCodeAsync`: `POST https://oauth.yandex.ru/device/code` form `client_id`, random 10-char `[A-Za-z0-9]`
  `device_id` (fresh per request; never hardware id), `device_name=CDiezMusic`; parses
  `{device_code, user_code, verification_url, expires_in, interval}`; validation + redacted `ToString()`.
- `PollDeviceTokenAsync(deviceCode)`: `POST /token` form `grant_type=device_code`, `code`, `client_id`,
  `client_secret`; 200 → `OAuthToken`, installs `client.Token`; 400 `authorization_pending` → `null`; any other OAuth
  error → `YandexAuthException { ErrorCode, ErrorDescription, StatusCode }` (terminal, stop polling).
- `WaitForDeviceTokenAsync(code)` polls every `Interval` seconds until `ExpiresIn`, honouring cancellation; throws
  `YandexAuthException("expired_token")` on expiry.
- `ValidateTokenAsync(token)` → `GET /account/status` with explicit `OAuth` header; throws `YandexAuthException` on 401
  or when `account.uid` is missing; does not install/clear the client token.
- Login was **not** completed. Live evidence: device code issued (`verification_url=https://ya.ru/device`,
  `expires_in=300`, `interval=5`), one poll after the interval → `authorization_pending` (null). No codes printed/stored.
- Token storage: `TokenStore` (default `%LocalAppData%\CDiezMusic\session.dat`) prefixes `YMT1` + kind byte:
  kind 1 = Windows DPAPI `CryptProtectData` CurrentUser (verified on this host), kind 2 = AES-256-GCM fallback keyed
  from user+machine via PBKDF2 when DPAPI is unavailable. Atomic write; tamper/garbage → `LoadToken()` null;
  `Clear()` deletes; blank token clears. Tests assert the token bytes never appear in UTF-8/UTF-16 plaintext in the file.
  The client never writes tokens anywhere; `TokenStore` is UI-driven.

---

## 7. Tolerant parsing notes (live/sample quirks found)

All JSON goes through `YandexJson.Options` (`PropertyNameCaseInsensitive`, `AllowReadingFromString` numbers,
comments/trailing commas tolerated, tolerant string converter for **every string property**):
- `id` numeric or string → string; `uid`/`kind`/`albumId` numeric → string. Nested numeric IDs likewise.
- Polymorphic title: string, `[{type,text},…]` (concatenated), or `{text}` object; applies to any string field incl.
  titles/names. Null string → `""`.
- Missing/truncated fields → null/default empty lists; `Track` with only `{id}` parses; `IsPlayable` treats null
  availability as playable; cover helpers return null when nothing known.
- Live quirks that required tolerant types: album `contentWarning` is not always bool (kept as string);
  album `labels` mixes strings and `{id,name}` objects (→ `List<string>`); artist `list_counts` is a dictionary
  (→ `Dictionary<string,int>?`); chart `chartPosition` is `{position, progress, shift}` (→ `ChartPositionInfo`,
  with `ChartAlbumPosition.Position` convenience); search key `podcast_episodes` is snake_case; authenticated account
  fields are snake_case while anonymous ones are camelCase (both accepted).
- Pods/non-music catalogue: `blocks[].entities[].data` is a union of playlist/album/album-chart-item/menu-tab/banner;
  `PodcastEntityConverter` projects typed `Playlist`/`Album`/`Track` and keeps `Raw`; `PodcastsData.Shelves` exposes
  bindable shelves (`Kind`: playlists/albums/tracks/mixed), menu/banner blocks without content are skipped.
- Envelopes: `{result: …}` unwrapped; bare objects/arrays tolerated (`/tracks` POST array, `/artists/{id}/info` bare);
  API errors (`error.name/message`, `result.name/message`, OAuth `error/error_description`) → `YandexApiException`
  with status/name/message (fixed text, no raw body).
- `SearchBest` is parsed by `type` into Track/Album/Artist/Playlist/Podcast plus `Raw`.

---

## 8. Tests

`tests/CDiezMusic.Core.Tests` — console runner, no test framework dependencies, exits non-zero on failure.

```
dotnet build tests/CDiezMusic.Core.Tests/CDiezMusic.Core.Tests.csproj
dotnet run --project tests/CDiezMusic.Core.Tests/CDiezMusic.Core.Tests.csproj            # offline + live (live soft-skips)
dotnet run --project tests/CDiezMusic.Core.Tests/CDiezMusic.Core.Tests.csproj -- --offline
```

Latest full run (saved at `tests/CDiezMusic.Core.Tests/last-run.log`): **36 passed, 0 failed, 0 skipped** (27 offline + 9 live).
Offline portion: 25 test groups covering policy allow/deny + URL fail-closed, proxy parsing/bypass/SOCKS/fail-closed,
unreachable-proxy no-fallback probe, tolerant models, samples, demo data, stream MD5/XML, stream chain on fake
transport + audit redaction, local library roundtrip/change event/atomic/corrupt, settings roundtrip/normalization,
DPAPI token roundtrip/no-plaintext/tamper, audit+headers, images/stream download/progress/text, blocked requests/header
sanitization/redirect allowlist, OAuth fake flow + errors, 401 token clear/retry/validation, home partial + demo
fallback, credential extraction/env override, plus the opt-in policy gating, settings defaults, server sync/playlists,
recommendations, listening-activity, authenticated-feed personalization, session-state (last tab, playback snapshot, window placement) and legacy-data migration groups (see docs/VERIFICATION.md). Live portion (system proxy `http://127.0.0.1:10808`):
- `GET /account/status` → 253–381 ms, HTTP 200, anonymous (`authenticated=False`), via explicit system proxy.
- `GetHomeAsync` → 4 shelves, chart 100 tracks, chart albums 88, 0 warnings.
- `SearchAsync("test","all")` → tracks 20, albums 10, artists 10, playlists 4; typed `type=track` also verified.
- `GetAlbumAsync("9282967")` → 4 tracks (live current count), 1 artist.
- `ResolveStreamAsync("18743864")` → preview=True, duration 30000 ms, track 304070 ms, mp3 128, derived host
  `api.music.yandex.net` (URL not printed). `DownloadStreamAsync` → 481115 bytes, progress 31 reports, first bytes
  `49 44 33` (`ID3`).
- Cover image via avatars host → 61520 bytes at 200×200; no auth sent.
- OAuth: device code issued, one poll after 5 s → `authorization_pending`; no login; codes/tokens not printed.
- Audit: 16 entries, hosts `api.music.yandex.net`, `strm-*.strm.yandex.net`, `avatars.yandex.net`, `oauth.yandex.ru`;
  all allowed, query-free, signed media redacted, no tokens.

No OAuth login was completed; no token, device code, user code, client secret or signed URL is present in the test log.
Tests assert the audit log never contains the seeded tokens, OAuth codes or signed path/query material.

WPF integration: `src/CDiezMusic.Wpf` references this Core. A `dotnet build` of the WPF project after the API was
stable reported **no C# compile errors**; it only failed at the final apphost copy because `CDiezMusic.exe` was
running and locking `bin\Debug\net8.0-windows\CDiezMusic.exe` (lead's app). Core is not modified further by that.

---

## 9. Limitations / deliberate omissions

- No telemetry, AppMetrica, ads, experiments, history, queues, stream-progress, feedback, likes writes, playlist
  mutations or uploads; these paths are denied and not implemented. Likes/saves are local-only in `LocalLibrary`.
- Full-track / lossless playback requires a valid token and was not verified (no login). `download-info` with token is
  implemented and falls back to anonymous preview on 401; `/get-file-info` (signed desktop quality) is not implemented
  and is denied by the allowlist.
- Lyrics, radio playback/session, search suggestions client method, full user playlist listing, genres typed model,
  caching layer, image disk cache and request retry/backoff beyond the single 401 fallback are not implemented.
  `/search/suggest`, `/genres`, `/rotor/stations/dashboard` remain allowlisted for future UI use.
- PAC/AutoConfigURL is read and reported but not evaluated → fail-closed. SOCKS proxy mapping is unit-tested against
  `IWebProxy.GetProxy`, not live-verified. DPAPI was verified on this Windows host; AES-GCM fallback is unit-tested by
  code path only if DPAPI is unavailable (this run used DPAPI).
- `DemoData.Album(id)/Artist(id)/Playlist(id)` return the single curated sample regardless of id; demo has no audio.
- `DownloadStreamAsync` has no overall timeout (caller cancellation only); a stalled server can hold it open. API calls
  are capped at 25 s. `GetHomeAsync` treats any per-source failure as partial; if all fail it throws.
- `GetArtistAsync` performs a second best-effort `/tracks` call; `GetPlaylistAsync` supports uuid or `uid:kind`.
- `YandexMusicClient` is sealed by design; tests inject an `HttpMessageHandler` through the public DI constructor.
- `OAuthDefaults.g.cs` necessarily contains the public reference client pair in source (like the reference); this is
  not a target-app secret and its values are not logged/printed. Do not copy it into reports/logs.
