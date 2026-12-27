# Yandex.Music 4.54.8517.0 (UWP) — static reverse-engineering report

**Target:** `C:\Program Files\WindowsApps\A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6\Y.Music.dll`
(42,438,144 bytes; SHA-256 `ED9213B0349181623EA20C9825FF1A99FC2D986C518AF542FAFD44C3A4B339A6`).
**Companion artifacts:** `resources.pri` (SHA-256 `3C82DE62…9759411F`), `AppxManifest.xml`, and the
bundled `winsdkfb.dll`, `VK.WindowsPhone.SDK-XAML`, `Y.Music.Core`, `YXAccountManager` folders.
**Method:** static inspection of PE sections, extracted ASCII/UTF-16 strings (existing extracts in
`reverse-engineering/`), app string pools, method-name metadata, and resources.pri values; plus
read-only live state samples. **No execution of the app, no disassembly of app logic, no traffic
capture, no registry/network/app/account changes.** `.NET Native` has no managed metadata, so
ILSpy produces nothing; conclusions are literal/field/method-name and platform-documentation based.
**Evidence:** detailed dossiers and a validated 277-row offset table are under `static/evidence/`:
`proxy-network-evidence.md`, `privacy-evidence.md`, `feature-api-evidence.md`, `live-state.md`,
`strings-evidence.tsv`; extracted lists are `static/evidence/*.tsv`.

Confidence vocabulary: **Observed** = literal/metadata present in the shipped files (or a live
read-only sample); **Inferred** = reasoned from those facts + documented Windows behaviour;
**Unknown** = not established. No secret values are reproduced; see §6.

---

## 0. Executive summary

1. **Proxy failure — leading cause: UWP AppContainer loopback isolation blocking the local proxy.**
   The app is a UWP package whose HTTP stack is WinINet-backed (`Windows.Web.Http.HttpClient` /
   `HttpBaseProtocolFilter`, plus `System.Net.Http` layered over it in UWP). Both read the per-user
   IE/Edge (WinINET) proxy by default; `UseProxy` defaults to true. The observed system proxy is
   `127.0.0.1:10808` (WinINET), no WPAD/auto-config; WinHTTP is direct and irrelevant to these APIs.
   The manifest declares `internetClient` + `privateNetworkClientServer` but has no
   `uap4:LoopbackAccessRules`, and a local proxy is normally an unpackaged desktop process, so
   connecting to it requires `CheckNetIsolation.exe LoopbackExempt`. No exemption state could be read
   (admin-only); the proxy's owning process could not be identified in the sandbox.
   Direct TCP to Yandex hosts worked at sample time and Python (not AppContainer) works through the
   proxy, which fits "proxy reachable by ordinary processes, blocked for this app". Confidence:
   **medium-high (most probable)**, not fully proven.
2. **Telemetry is substantial.** AppMetrica UWP 3.6.0 + AppMetrica Push 0.3.1 are statically linked.
   AppMetrica startup/report endpoints, persisted `Yandex.Metrica.*` state, 25+ analytics fields,
   advertising ID + limited-ad-tracking access, device/application profile, event families (library
   statistics, purchase funnel, login, cookie reception, network byte counters, push), plus backend
   `account/app-metrica-events` polling and `X-Yandex-Music-Client` / `X-Yandex-Music-Device` headers
   whose adjacent literals carry os_version/manufacturer/model/device_id/uuid (exact assignment inferred).
   User feedback (`account/feedback`, logs.zip,
   device info) and manual log upload to Yandex.Disk WebDAV (with a hardcoded Basic credential) exist.
   VK and Facebook login SDKs are bundled; no Google SDK is present. No `location` capability; a
   `Geolocator` type and AppMetrica location models exist but geolocation cannot be obtained.
3. **Feature surface is broad and well-evidenced:** landing/feed, search, radio/My Wave, podcast and
   non-music catalogues, collection (Fonoteca/likes), playlists, artists/albums, local files, HLS
   streaming/offline, background audio, 17-preset AudioGraph equalizer, auth (password/phone/WebView/
   OAuth device code/social), payments/Plus, and a diagnostics dialog that downloads five 5 MB test
   files. Endpoint literals and UI pages are listed in §3 and `feature-api-evidence.md`.

---

## 1. Proxy / "Connection problems" analysis

### 1.1 What is observed

**Binary facts (all offsets are file offsets in Y.Music.dll; full table in `static/evidence/strings-evidence.tsv`, area `proxy`):**

- `Windows.Web.Http.Filters.HttpBaseProtocolFilter` app 0x0132888c; `Windows.Web.Http.HttpClient`
  0x013353c4; `System.Net.Http.HttpRequestMessage` 0x013282cc; `HttpClientHandler` asc 0x00c52195;
  `HttpClient`/`HttpMessageInvoker`/`HttpMessageHandler` asc 0x00c52158; `IWebProxy` asc 0x00b0ef44.
- UWP System.Net.Http → WinRT bridge: `set_UseProxy`, `set_AllowAutoRedirect`,
  `set_MaxAutomaticRedirections`, `set_ServerCertificateCustomValidationCallback` asc 0x00a68e42;
  `CreateFilter` 0x00a68ebc; `SetFilterProxyCredential` 0x00a68f86. `UseProxy` property metadata
  asc 0x00c32e55. **No app-level proxy host/port, `WebProxy`, `BypassProxyOnLocal`, or
  `CheckNetIsolation` string exists in the app string pools.**
- Connectivity/diagnostics: `NetworkInformation` app 0x013509ec; `Errors_NoInternetConnection` /
  `Errors_NoInternetConnectionTitle` 0x01359c34/0x01359c84; `NetworkDiagnosticsDialog.xaml`
  0x013de12c; `NetworkDiagnostics` 0x013ac8ac; `ExecuteNetworkDiagnostics` asc 0x00d09f5e;
  dialog fields `urls` asc 0x00d22e28, `DiagnosticsTextBox` 0x00d22e4e, `SendRequest` 0x00d22d71;
  output strings `Downloaded {0} in {1} ({2} kbps)` 0x013e003c, `Response timeout to ` 0x013e0094,
  `Error during request to '` 0x013e00d4; five URLs `https://s09{man,sas,vla,myt,iva}.storage.yandex.net/mds-test/5mb.dump`
  at 0x013ddeac–0x013de0ac. **Inferred:** diagnostics downloads those 5 MB objects and reports
  per-URL success/timeout/kbps. This is the in-app way to see which requests fail.
- Error resources: `resources.pri` has keys `Errors_NoInternetConnection` (0x08a6b) and
  `Errors_NoInternetConnectionTitle` (0x08a87); English values `Check your internet connection.`
  (0x14824) and **`Connection problems`** (0x14844, the exact text observed by the UI probe).
  The key↔value pairing is inferred from naming/adjacency; `Errors_GenericError_*` also exists.
- Manifest `Capabilities`: `internetClient`, `privateNetworkClientServer`, `musicLibrary`,
  `backgroundMediaPlayback`. No `location`, `runFullTrust`, `enterpriseAuthentication`, no
  `uap4:LoopbackAccessRules`. UWP AppContainer; package family name
  `A025C540.Yandex.Music_vfvw9svesycw6` (0x013f9664); app package SID `S-1-15-2-854309635-…`
  embedded as `ms-app://…` at 0x013bf144.

**Live state at sample time (2026-12-27; see `static/evidence/live-state.md`):**

- WinINET (HKCU Internet Settings): `ProxyEnable=1`, `ProxyServer=127.0.0.1:10808`,
  `ProxyOverride=<local>;localhost;127.*;10.*;…;192.168.*`, no AutoConfigURL, no AutoDetect.
- WinHTTP (`netsh winhttp show proxy`): **Direct access (no proxy server)**.
- 127.0.0.1:10808 listener PID 5784; loopback clients were present but **could not be attributed**
  to Y.Music (process queries for transient PIDs returned nothing; Y.Music not observed running).
- Direct TCP 443 (no proxy, handshake only) to api.music.yandex.net, music.yandex.ru,
  startup.mobile.yandex.net, report.appmetrica.yandex.net and google.com all succeeded (~0.05–0.11 s).
- `CheckNetIsolation.exe LoopbackExempt -s` and `Get-AppxPackage` → **access denied** (admin
  required). Loopback-exemption state is therefore **unknown**.

### 1.2 Why this points to loopback isolation

- **Observed from Microsoft documentation:** both UWP `HttpClient` APIs use WinINet and read
  IE/Edge proxy settings by default; neither offers a custom proxy, only `UseProxy` on/off.
  `HttpBaseProtocolFilter.UseProxy` defaults to true. ([Windows Developer Blog, "Demystifying
  HttpClient APIs in the UWP"](https://blogs.windows.com/windowsdeveloper/2015/11/23/demystifying-httpclient-apis-in-the-universal-windows-platform/);
  [UseProxy docs](https://learn.microsoft.com/en-us/uwp/api/windows.web.http.filters.httpbaseprotocolfilter.useproxy?view=winrt-26100))
  → the WinINET setting `127.0.0.1:10808` should be selected; WinHTTP's "direct" is not what these
  APIs use.
- **Observed from Microsoft documentation:** loopback connections are blocked by default for
  packaged apps; `privateNetworkClientServer` is required; `uap4:LoopbackAccessRules` only enables
  packaged↔packaged loopback; connecting to an **unpackaged** local service (the proxy) requires
  `CheckNetIsolation.exe LoopbackExempt -a -n=<PFN>` (admin). ([UWP IPC — Loopback](https://learn.microsoft.com/en-us/windows/uwp/communication/interprocess-communication);
  [UWP firewall troubleshooting](https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/windows-firewall/troubleshooting-uwp-firewall);
  [old loopback guide](https://learn.microsoft.com/en-us/previous-versions/windows/apps/hh780593(v=win.10)))
- **Inference:** `ProxyOverride`'s `<local>`/`127.*` entries bypass the proxy for local *targets*,
  not for a proxy *listening* on localhost; the target `api.music.yandex.net` is external, so the
  proxy is still used. The app has no custom proxy and no direct fallback while `UseProxy=true`
  (only an explicit `UseProxy=false` would bypass it — not found in app strings).
- The generic "Connection problems" dialog is consistent with a connection failure mapped to
  `Errors_NoInternetConnection`, not evidence of an actual internet outage; direct TCP worked and
  Python works via the proxy.
- **How confident?** Medium-high. Missing proof: exemption state (admin), an app-attributed TCP
  attempt or WFP drop, and whether app code ever sets `UseProxy=false` (strings alone cannot prove
  a setter call). Ranked alternatives are low: custom proxy/UseProxy=false, TLS interception/cert
  failure after a successful proxy connect, or a genuine network/API problem. Confirmations are in
  §1.3.

### 1.3 How to confirm / falsify (not performed; changes settings if done)

1. **Admin read:** `CheckNetIsolation.exe LoopbackExempt -s` → is
   `A025C540.Yandex.Music_vfvw9svesycw6` listed? Use `-a -n=A025C540.Yandex.Music_vfvw9svesycw6`
   (or `-p=S-1-15-2-854309635-…`), fully restart the app, retry. **If it then works, cause is
   confirmed.** Undo with `-d -n=…` / `-d -p=…`.
2. **WFP drops:** admin `Netsh wfp capture start keywords=19`, reproduce, stop; look for
   `FWPM_NET_EVENT_TYPE_CLASSIFY_DROP` to `127.0.0.1:10808` with the Yandex.Music package SID/app.
3. **Proxy-side observation:** watch Clash/proxy logs and `Get-NetTCPConnection -RemotePort 10808`
   while launching. Zero SYNs from Y.Music → blocked before connect (loopback/WFP); SYNs/ESTABLISHED
   but app error → TLS/HTTP/proxy-rule cause.
4. **Non-loopback proxy test:** temporarily point WinINET at a LAN/non-loopback proxy listener; if
   the app works, the loopback address is the differentiator. (Also distinguishes default-proxy vs
   bypass.)
5. **In-app diagnostics:** About → Network diagnostics → Run/Copy; the `urls`/kbps flow should show
   timeouts vs successful downloads.
6. Look for `UseProxy`/stack override only if the above excludes loopback; static evidence does not
   show the app setting it false.

### 1.4 What this means for a WPF client

WPF is a full-trust Win32 process (not AppContainer): it can connect to `127.0.0.1:10808` without
any loopback exemption. **Do not copy the UWP proxy failure.** Use `HttpClient` with:
- an explicit, user-visible proxy setting (`WebProxy("http://127.0.0.1:10808")`) or system default
  (WinINET), plus a "direct" option; WinHTTP's `netsh winhttp` setting is not the right knob;
- proper timeouts and error classification (proxy connect/DNS/TLS/HTTP/rate-limit), not a blanket
  "Connection problems";
- no assumption that a system proxy is absent just because WinHTTP is direct.

---

## 2. Privacy / telemetry inventory (ranked; details + offsets in `static/evidence/privacy-evidence.md`)

| Rank | Item | Certainty | Key evidence (offsets) |
|---|---|---|---|
| 1 | **AppMetrica UWP 3.6.0 + AppMetrica Push 0.3.1 statically linked** | High | 0x0133d994/0x0133d9cc/0x0133d9ec; asc 0x016a79e1, 0x016a79a2; activator 0x00c1c9b8 |
| 2 | **AppMetrica startup/report** with UUID/deviceid, user-agent, `protocol_version` | High for strings; report host not literal | `https://startup.mobile.yandex.net/` 0x013e9f94; `analytics/startup?query_hosts=1&` 0x013e9ff4; `&uuid=` 0x013ea04c; `&deviceid=` 0x013ea074; `/report?` 0x013e9e1c |
| 3 | **Advertising ID + limited-ad-tracking access** | High capability; Medium actual collection | `windows_aid` 0x013669b4; `limit_ad_tracking` 0x01366a0c; `AdvertisingManager` 0x0133d8fc; `GetAdvertisingId`/`GetLimitedAdTracking` asc 0x00d77f48 |
| 4 | **Device/app analytics fields** (model, manufacturer, os_version, screen, locale, app_version, device_type, app_id, app_framework=native, sdk build type=uwp10) | High | 0x01366954–0x01366e2c; generic model asc 0x00d73862–0x00d73fd4 |
| 5 | **Persisted AppMetrica state** (`Yandex.Metrica.{0}.json`, `.b.json`, `.Config`, `.Sessions`, `NetworkMetricaEvents.txt`, `appmetrica_push_version`) | High | 0x01322bdc, 0x01322c44, 0x01322d24, 0x01322d64, 0x013982e4, 0x01322b94 |
| 6 | **Device headers** `X-Yandex-Music-Client` / `X-Yandex-Music-Device` / `X-Yandex-Music-Client-Now`; adjacent `; os_version=`, `; manufacturer=`, `; model=`, `; clid=`, `; device_id=`, `; uuid=` fragments | High names/fields; Medium exact header assignment & per-request use | 0x01336bbc–0x01336dd4; DeviceInfo getters asc 0x00f46be4–0x00f46c78; `HardwareIdentification` 0x0136a0e4; `Get hardware ID Error` 0x013cd134 |
| 7 | **Backend metrica polling**: `account/app-metrica-events`, `account/mark-received-app-metrica-events` (`eventIds`) | High endpoints; Medium semantics | 0x013b400c, 0x013b3fa4, 0x013b3f7c; methods asc 0x00d949f6/0x00d94a13; `CheckForBackendMetricaInfo` asc 0x00db0c6e |
| 8 | **Library stats to AppMetrica**: `LocalMusicLibrary_Statistics_Collected` payload `total_size_mb` + counts by file type | High strings; Medium trigger | 0x013bed8c, 0x013bed04, 0x013bf00c, 0x013bee5c |
| 9 | **Event families**: `ApplicationStart`, purchase funnel (`Funnel_PurchaseAlert_*`), login/experiments, cookie reception, network byte counters (`Network_WiFi/WWAN_Counter_1MB_*`), `Playlist_Click`, `PlayRadioFromTile` | High literals; Medium active set | 0x013b3564, 0x01362494–0x0136258c, 0x013bed8c, 0x0139832c–0x01398454, asc 0x00d91109/0x00d91144, 0x00db0ff3, 0x00dbdc0a |
| 10 | **Push**: WNS channel, token + notification events, deeplink params (`yamp_l`, `yamp_i`), `notification_id`/`action.type` | High | 0x0136986c, 0x013bf2e4, 0x013b7334, 0x013b7294/0x013b72d4, 0x013b7244/0x013b726c, 0x013e0e94/0x013e0ee4; SDK asc 0x00d704ad/0x00d704d1/0x00d70517 |
| 11 | **Feedback**: multipart `account/feedback` with `feedbackType`, message, optional `logs.zip`/`logFile`; body includes app version/OS/manufacturer/model | High | 0x013cb634, 0x013cb544, 0x013cb5bc/0x013cb5e4, 0x013b0474; `BuildMessageWithDeviceInfo` asc 0x00d234b7 |
| 12 | **Log upload to Yandex.Disk WebDAV**, public `yadi.sk` link; hardcoded Basic credential (REDACTED) | High | 0x013c23e4, 0x013c2044, 0x013c214e, 0x013c2334, 0x013c246c; asc 0x00dbdfa3/0x00dbdfc0/0x00dbdfe7 |
| 13 | **Crash/exception reporting**: app handler (`HandleException`→`SubmitError`) + AppMetrica `ReportUnhandledException`/`ReportCrashesEnabled`; no third-party crash SDK found | Medium; destination of SubmitError unresolved | asc 0x00a870b3, 0x00d17465, 0x00d1763b, 0x00d17673, 0x00cab59c, 0x00d77a60 |
| 14 | **VK + Facebook login SDKs** bundled; FB permissions include birthday, likes, email; FBSDKAppEvents capability in SDK | High bundling; Medium analytics use | manifest; 0x013351ac, 0x0132219c/0x013222ac; 0x013e077c, 0x013e0684–0x013e071c; no Google SDK (labels only) |
| 15 | **Location**: AppMetrica location model/flags; `Geolocator` type; **manifest lacks `location`** | High model; collection blocked/unavailable | 0x01369034; asc 0x00d70c9c/0x00d70cac; 0x01434afe, 0x0143508e; manifest capabilities |
| 16 | **Serilog Seq shipper** (`api/events/raw`, `X-Seq-ApiKey`, `serverUrl`) and verbose `log.txt` | Medium (activation unknown) | 0x013b84ec, 0x013b84bc, 0x013b844c, 0x013b7474 |
| 17 | **Device fingerprint (`dfid`)** with boot time + installed-app names; `EasDeviceInfo`, `GetNetworkAdapterId` | Medium capability | 0x013cd95c–0x013cdb24; asc 0x00d77f48, 0x00d77f92 |
| 18 | **AppMetrica profile attributes** `appmetrica_name`, `appmetrica_notifications_enabled`, `appmetrica_birth_date`, `appmetrica_gender`; `ReportUserProfile` | Medium | 0x013cd84c–0x013cd91c; asc 0x00cab613 |

**Notable gaps / unknowns:** AppMetrica config values (`CrashTracking`, `LocationTracking`, ad-ID,
offline mode) are not recovered; exact event payloads/values not observed; whether DFID/Seq/profile
attributes are active is unknown; report host (`report.appmetrica.yandex.net` is AppMetrica's public
default, inferred) is not a literal in the file; backend metrica event semantics inferred; push
registration endpoint not literal; `SubmitError` destination unknown. Literal evidence = capability
+ instrumentation, not proof every event fires.

**Privacy-minimised WPF defaults (summary; full list in `privacy-evidence.md` §10):** do not include
AppMetrica/push or any analytics; no ad-ID/hardware/fingerprint reads; no location; no Seq/log
upload; no feedback device-info or logs auto-attach; no VK/FB SDKs unless Opt-In OAuth; no embedded
secrets; use a generic `X-Yandex-Music-Client` and a random per-install UUID if the API requires a
device id; don't send `X-Yandex-Music-Device`/`Client-Now` unless required; keep search history
local/clearable; store tokens in Credential Manager/DPAPI; no auto crash upload.

---

## 3. Feature / API inventory (details in `static/evidence/feature-api-evidence.md`)

**Production hosts:** `api.music.yandex.net` 0x0132287c, `loader.music.yandex.net:8443`
0x013228cc, `match.music.yandex.net` 0x0132292c, `storage.music.yandex.ru` 0x01322824,
`music.yandex.ru` 0x013229bc, `oauth.yandex.ru` 0x013684b4, `passport.yandex.ru` 0x0136838c,
`registrator.mobile.yandex.net` 0x013b4e2c, `avatars.mds.yandex.net/get-yapic/` 0x013ab454,
`trust.yandex.ru/api/*` 0x013c3884–0x013c3c5c, `plus.yandex.ru/bookmate` 0x01397b6c,
`webdav.yandex.ru` 0x013c23e4, `startup.mobile.yandex.net` 0x013e9f94, VK OAuth/API
(0x0132219c/0x013222ac), five s09 diagnostics URLs. Test/QA/Sandbox/PR hosts are compiled in and
switchable from Develop settings — do not use for production.

**Key endpoints (literals; offsets in `feature-api-evidence.md` / `paths-app-region.tsv`):**

| Area | Representative paths |
|---|---|
| Account/auth | `account/status`, `account/experiments`, `account/feedback`, `account/consume-promo-code`, `account/start-trial`, `account/app-metrica-events`, `account/mark-received-app-metrica-events`, `/account/{billing/order-info,submit-native-order,submit-windows-phone-store-receipt,user-payment-methods,stop-native-subscriptions,social/profiles/add}`, `device/code`, registrator `/1/oauth/token/`, phone confirm endpoints |
| Tracks/playback | `/tracks?settings2=true`, `/tracks`, `tracks/{0}/download-info?{1}`, `/get-mp3/`, `queues/{0}/update-position?currentIndex={1}&isInteractive={2}` |
| Likes/dislikes | `/likes/tracks`, `/likes/tracks/add-multiple`, `/likes/tracks/remove`, `/dislikes/tracks{,/add-multiple,/remove}`, `/likes/albums?rich=true`, `/likes/albums/add`, `/likes/artists?with-timestamps=true`, `/likes/artists/add`, `/likes/playlists`, `/likes/playlists/add`, `/track-ids-by-rating` |
| Radio/My Wave | `rotor/stations/dashboard`, `rotor/stations/list`, `rotor/account/status`, `rotor/station/` + `user:` + `/feedback` (assembled), `/feedback` |
| Landing/feed | `landing3/{chart,metatags,podcasts,new-playlists,new-releases}`, `feed/wizard/{is-passed,finish,get-artists,get-genres}`, `feed/promotions/`, `/feed/playlists/seen`, `editorial/categories`, `editorial/promotions/`, `chart/podcasts`, `/non-music/catalogue`, `/non-music/category/` |
| Search/playlists | `search/suggest`, `search/examples`, `/playlists/create`, `/playlists/list`, `playlists/list`, `playlists/personal/`, `/playlists`, `/playlists/`, `/likes/albums/…`, `/likes/playlists/…`, `/playlist-ids`, `/tags/` |
| Auth/user | `/account/status`, `/account/experiments`, `/account/social/profiles/add`, `/auth?origin=`, `/auth?retpath=`, `registration/music?retpath=`, `passport?mode=restore&retpath=` |

**Auth methods:** (1) Yandex username/password + captcha against registrator `/1/oauth/token/`
(`x-token`/`xtoken`/`sessionid` variants, `AuthenticateUser by sessionId/xtoken`);
(2) phone registration/confirmation; (3) WebView sign-in with session cookies `Session_id`,
`yandexuid`, `yandex_login`; (4) OAuth device-code (`device/code`, `device_code`, authorize URL);
(5) VK/Facebook/social via `auth/social/*` + `account/social/profiles/add`; (6) Xbox auth page;
tokens/cookies stored via `YXAccountManager`/PasswordVault/application-data (`com.yandex.cookie`
app service). No client secret should be reused; values in the binary are REDACTED.

**Pages/areas (108 XAML paths in `xaml-assets-app-region.tsv`):** Home/landing, Search, Radio/Wave,
Collection (Fonoteca: liked tracks/albums/artists/playlists), Artist/Album/Playlist details, Podcasts,
Non-music catalogue (likely books/other non-music; exact taxonomy not confirmed) + Metatags,
Player/OverlayPlayer/MiniPlayer, My Files (local library),
Auth/Registration/Phone/WebView, Payments/Plus/Gift, Settings/Account/HotKeys, Wizard/FirstLoad,
diagnostics/feedback/tutorials/dialogs. Deep links `yandexmusic://…` and AppUriHandler for
`music.yandex.ru`/`radio.yandex.ru`; protocol + audio file associations; startup task; background
audio/timer agent.

**Local data / offline/cache:** `MusicAppSettings.txt`(+`.bak`), `BackgroundAgentSettings.txt`,
`ScheduledAgentSettings.txt`, `InAppSettings.txt`, `musicdb_{0}.sqlite` (SQLite/EF Core; T_Track/
T_Album/T_Artist/T_PlaylistTrack/… tables), `log.txt`, `NetworkMetricaEvents.txt`,
`Yandex.Metrica.*`, `CachedCovers`/`ms-appdata:///local/`, `MusicCache`, `Temp`, `.cached`,
HLS `index.m3u8` + `#EXT-X-KEY:`/`METHOD=`/`URI=`, `/get-mp3/`, `downloadInfo`. Offline mode
(`NetworkMode` Any/WiFi-only/Offline), sync queue, and Fonoteca sync pipeline are present.

**Player/equalizer:** Windows MediaPlayer + AudioGraph; high quality toggle, shuffle/repeat, seek,
volume/mute, podcast playback-rate (`ClockRateForPodcast`), endless music, queue sync, radio skips.
Equalizer: `Y.Music.AudioCustomEffects.EqualizerEffect`, `EqualizerFlyout.xaml`, AudioGraph
`EqualizerEffectDefinition`, `frequencyCenters`/`gains`/`isOn`/`BandsCount`, persisted
`IsEqualizerOn`/`EqualizerPreset`/`EqualizerGains`; 17 presets (Custom, Default, Classical, Club,
Dance, Full Bass, Full Bass and Treble, Full Treble, Laptop Speakers, Large Hall, Live, Party,
Reggae, Rock, Soft, Soft Rock, Techno). Exact band frequencies/gain curves are in the native
`AudioCustomEffects.winmd`, not strings.

**Recommended WPF scope:** Phase 1 = auth, home/landing, search, catalogues (tracks/albums/artists/
playlists), collection/likes, radio/My Wave, podcasts, player + queue, local files, settings,
SQLite/cover cache, explicit proxy, error diagnostics. Phase 2 = offline/HLS downloads, equalizer,
playback speed, lyrics, themes/hotkeys/deep links. Omit/deprioritise payments/Plus, phone/Xbox/social
login, AppMetrica/push, log upload, developer environment switching. Do not embed any original
client secret; use OAuth public/device flow or the user's own token.

---

## 4. Security notes and redaction

- **Embedded secrets exist and must not be reused or reproduced:** a JSON secret bundle at
  **0x0133ea9c** (key names include `PassportProductionClientSecret`, `MetricaApiKey`,
  `HlsOfflineTrackSecret`, `PasportTestClientSecret`, `MusicSTRMSecret`, `MusicDownloadSecret`),
  a standalone client-secret literal at **0x013e03dc** (next to the `provider_token=…` template at
  0x013e0434), a hardcoded WebDAV Basic Authorization at
  **0x013c246c**, an AppMetrica API key value, and app/client IDs (e.g. Facebook app ID at
  0x013e064c). Values are REDACTED in this report and in the evidence files; do not copy them into
  the WPF client or logs.
- Other sensitive literals/behaviours: `VKSDK_ACCESS_TOKEN_DONTTOUCH` (token storage key), session
  cookie names, password/captcha fields, verbose `log.txt`, feedback device info, public log links.
- The WPF client should use its own OAuth application/public client credentials, never the original
  embedded secrets; treat any plan to mimic `X-Yandex-Music-Device`/`Client-Now` as privacy-risky.

## 5. Limitations and evidence quality

- `.NET Native` native image: no IL/metadata; strings + method-name metadata + RTTI-ish tables are
  the evidence. No assertion here is based on decompiled control flow. `UseProxy` setter call path,
  exact header composition, and actual runtime event firing are **not** proven.
- Offsets are file offsets in `Y.Music.dll`; the master table was built by matching every expected
  literal to its exact offset in the extracted text (277 rows, validated). PRI offsets are raw
  offsets in `resources.pri` (UTF-8; verified by direct search).
- Live state is a point-in-time sample. Loopback exemption state and app-attributed network traffic
  could not be observed from the sandbox (admin needed / app not running in the sample).
- External platform claims are cited in `proxy-network-evidence.md`; they describe Windows 10/11 UWP
  behaviour and should be re-verified on the target build if a legal/business decision depends on them.
- Sibling workstreams (`../api/`, `../ui/`) cover the live API contract and UI reference; this report
  covers shipped-binary evidence only. If they disagree, prefer the observed contract for API shapes
  and this file for binary headers/telemetry.

## 6. Artifact index

| File | Contents |
|---|---|
| `static-analysis.md` | this report |
| `static/evidence/proxy-network-evidence.md` | proxy/network evidence, platform citations, confirmation plan, WPF guidance |
| `static/evidence/privacy-evidence.md` | full telemetry/privacy dossier, fields, events, persistence, minimisation checklist |
| `static/evidence/feature-api-evidence.md` | hosts, endpoints, auth, pages, files, equalizer, WPF scope |
| `static/evidence/live-state.md` | read-only observations: WinINET/WinHTTP, TCP, direct probes, admin denials |
| `static/evidence/strings-evidence.tsv` | 277 validated rows: area, source, offset, literal, meaning, confidence |
| `static/evidence/urls-app-region.tsv`, `paths-app-region.tsv`, `slash-strings-app-region.tsv`, `headers-app-region.tsv` | extracted URL/path/header literals with offsets |
| `static/evidence/xaml-assets-app-region.tsv`, `files-app-region.tsv`, `folders-app-region.tsv` | views/assets, local file and folder names |
| `static/scripts/*.py` | reproducible extractors (PE section map, strings/paths/URLs/files/views, evidence builder/validator) |
| `static/extracts/*.utf8.txt` | UTF-8 conversions of the English PRI values for grep/read |
