# Privacy / telemetry evidence dossier

Target: `Y.Music.dll`, Yandex.Music 4.54.8517.0 (UWP, .NET Native). Offsets are file offsets in
`Y.Music.dll`; `PRI:` values are raw UTF-8 offsets in `resources.pri`; `asc:` = ASCII metadata in
`strings-ascii.txt`; `u16:` = UTF-16 strings in `strings-utf16.txt` (including the extended app
range 0x013f0000–0x0143xxxx). Machine-readable rows: `strings-evidence.tsv`.
**No secret values are reproduced in this dossier; secret-bearing locations are marked REDACTED.**

## 0. Ranking (certainty × sensitivity)

| # | Item | Evidence (offsets) | Certainty | Notes |
|---|---|---|---|---|
| 1 | **AppMetrica UWP SDK 3.6.0 + AppMetrica Push 0.3.1 are statically linked** | 0x0133d994/0x0133d9cc/0x0133d9ec; asc 0x016a79e1, 0x016a79a2; SDK types at 0x00c1c9b8, 0x00ca93fd | High | No separate SDK DLL in package; code + data contracts in Y.Music.dll |
| 2 | **AppMetrica is the main analytics pipeline**: startup + report calls, several app event families | startup URL/path 0x013e9f94/0x013e9ff4; `/report?` 0x013e9e1c; events below | High (capability/instrumentation); Medium (exact active set/payloads) | "You should activate Yandex.Metrica before." 0x013bf274; activator 0x00c1c9b8 |
| 3 | **Device/telemetry fields include advertising ID and limited-ad-tracking flag** | `windows_aid` 0x013669b4; `limit_ad_tracking` 0x01366a0c; `AdvertisingManager` 0x0133d8fc; `GetAdvertisingId`/`GetLimitedAdTracking` asc 0x00d77f48 | High for capability; Medium for actual collection | Windows ad ID is user-controllable in Settings |
| 4 | **Analytics device profile**: model, manufacturer, os_version, screen metrics, locale, app version/build, device_type, app_id | 0x01366a44–0x01366e2c; 0x00d73a… 0x00d741ff | High | Sent in startup/report payloads (field list) |
| 5 | **Persistent AppMetrica state in app local data** | `Yandex.Metrica.{0}.json` 0x01322bdc; `.b.json` 0x01322c44; `.Config` 0x01322d24; `.Sessions` 0x01322d64; `NetworkMetricaEvents.txt` 0x013982e4; `appmetrica_push_version` 0x01322b94; `YXAccountManager_MetricaEvents` 0x013c6b9c | High | Exact folder not statically proven; `{0}` unknown |
| 6 | **Device headers** `X-Yandex-Music-Client`, `X-Yandex-Music-Device`, `X-Yandex-Music-Client-Now` with os/ manufacturer/model/clid/device_id/uuid fragments | 0x01336bbc–0x01336dd4; DeviceInfo methods asc 0x00f46be4–0x00f46c78 | High for header construction; Medium that every request carries them | No traffic capture performed |
| 7 | **Backend metrica events channel**: fetch `account/app-metrica-events`, ack `account/mark-received-app-metrica-events` | 0x013b400c, 0x013b3fa4, `eventIds` 0x013b3f7c, methods asc 0x00d949f6 / 0x00d94a13 | High for endpoints; Medium for semantics | Uses `CheckForBackendMetricaInfo`, `ReportDailyMetricaUserEvent` |
| 8 | **Local library statistics sent to AppMetrica** | event 0x013bed8c, payload 0x013bed04, `fonotecaSize` 0x013bf00c, send failure log 0x013bee5c | High for string/payload; Medium that it runs | Sends total size MB + counts by file type, not filenames |
| 9 | **Purchase funnel, login, cookie-reception and network-counter analytics events** | e.g. 0x01362494, 0x013b0c94, 0x013b3564, 0x00d91109, 0x0139832c; login/cookie groups | High for literals; Medium for active trigger | See §4 |
| 10 | **AppMetrica Push + Windows push channel**: token and notification/open events, deeplink processing | 0x0136986c, 0x013bf2e4, 0x013b7334, 0x013b7294, 0x013b72d4, 0x013b7244/0x013b726c, 0x013e0e94/0x013e0ee4 | High | Push SDK types asc 0x00d704ad/0x00d70517/0x00d704d1 |
| 11 | **Feedback upload** via `account/feedback` multipart; optional logs.zip; device info in message | 0x013cb634, 0x013cb544, 0x013cb5bc, 0x013cb5e4, 0x013cb60c, 0x013b0474, 0x00d234b7 | High | Explicit user action dialogs: SendFeedbackDialog, SendErrorDialog |
| 12 | **Manual log upload to Yandex.Disk WebDAV**, public yadi.sk link; hardcoded WebDAV Basic credential | 0x013c23e4, 0x013c2044, 0x013c214e, 0x013c2334, 0x013c246c (credential REDACTED), methods asc 0x00dbdfa3 etc. | High | Logs may contain user/account data; `Upload logs` in About |
| 13 | **Crash/exception reporting**: app-level handler + AppMetrica crash APIs; no third-party crash SDK found | `ReportUnhandledException` asc 0x00cab59c; `ReportCrashesEnabled` asc 0x00d77a60; app `HandleException`/`ProcessExceptionAsync`/`SubmitError` asc 0x00a870b3/0x00d17465/0x00d1763b | Medium | Destination of app `SubmitError` not statically resolved; AppMetrica crash likely |
| 14 | **VK + Facebook SDKs bundled for social login**; Google only as labels/Google Play subscription text | manifest `VK.WindowsPhone.SDK-XAML`, `winsdkfb`; 0x01336bbc area VK; 0x013e077c FB; permissions 0x013e0684–0x013e071c; Google 0x013ab51c/0x013c3ff4 | High for bundling; Medium for use/telemetry | Facebook `FBSDKAppEvents` capability exists in winsdkfb; app strings show login/profile use |
| 15 | **Location**: AppMetrica has location model/flags; `Geolocator` type present; manifest lacks `location` capability | 0x01369034; asc 0x00d70c9c/0x00d70cac; u16 0x01434afe, 0x0143508e; manifest | High for model; **location collection unavailable/blocked** | No `location` capability => Windows geolocation cannot be used by the app |
| 16 | **Serilog Seq log shipper** compiled in (`api/events/raw`, `X-Seq-ApiKey`, `serverUrl`) | 0x013b84ec, 0x013b84bc, 0x013b844c; ring-buffer/shipping strings 0x013b7f84–0x013b8184 | Medium (unclear if configured/active) | If active, verbose logs could be shipped to a Seq server; no Seq host literal found |
| 17 | **AppMetrica device fingerprint (`dfid`)** with boot time and installed app names | 0x013cd95c, 0x013cda06, 0x013cda6c, 0x013cdb24 | Medium (capability) | Whether DFID is collected/enabled is unknown; high sensitivity if active |
| 18 | **User-profile attributes** keyed `appmetrica_name`, `appmetrica_notifications_enabled`, `appmetrica_birth_date`, `appmetrica_gender` | 0x013cd84c–0x013cd91c; SDK `ReportUserProfile` asc 0x00cab613 | Medium | Likely AppMetrica profile attributes; exact flow not proven |

## 1. Bundled analytics / SDK inventory

- **AppMetrica UWP SDK 3.6.0** — statically linked (runtime module strings `Yandex.Metrica.UWP10.dll : 3.6.0`
  asc 0x016a79e1; `com.yandex.mobile.metrica.sdk` 0x0133d9ec; `Yandex.Metrica` 0x0133d994).
  `YandexMetricaActivator` (asc 0x00c1c9b8), `YandexMetricaFolder` (0x00c1ca13),
  `LiteMetricaCore`/`LiteMetricaService` (asc 0x00c1bc2f/0x00c1c042), `ReportMessage`,
  `ReportPackage`, `YandexMetricaConfig` (asc 0x00cab18c), `IStorage`, `IMemoryBox`.
- **AppMetrica Push UWP 0.3.1** — `Yandex.Metrica.Push.UWP10.dll : 0.3.1` (asc 0x016a79a2);
  `YandexMetricaPush`/`YandexMetricaPushActivator` (asc 0x00ca93fd/0x00ca9594); `AppMetrica.Push` 0x00bb26c6.
- **Facebook SDK** — `winsdkfb.dll` + `.winmd` + `FacebookDialog.xbf` etc. in package, declared in
  manifest as in-process server; app strings `winsdkfb.FBSession` 0x013e077c, `winsdkfb.FBPermissions`
  0x013e07bc; permission set 0x013e0684–0x013e071c (`public_profile`, `user_birthday`, `user_likes`,
  `public_profile,user_birthday,email`); app ID literal at 0x013e064c (value not repeated here).
  `FBSDKAppEvents`/`FBSDKAppEvents` present in the SDK (asc 0x00bc13e5) — app-event capability exists,
  app-level use not proven.
- **VK WindowsPhone SDK** — package folder `VK.WindowsPhone.SDK-XAML`; `VKHttpRequestHelper`
  0x013351ac (uses `Windows.Web.Http.HttpClient` 0x013353c4); OAuth 0x0132219c; API base
  0x013222ac; version literals 1.2.5 / API 5.21 (asc 0x00d5d5a7/0x00d5d5b9); token storage key
  `VKSDK_ACCESS_TOKEN_DONTTOUCH` 0x013b9b44. Only OAuth/method calls observed; no VK analytics audit.
- **No third-party crash/analytics SDK strings found** for Sentry, AppCenter, HockeyApp, Bugsnag,
  Raygun, Crashlytics, Instabug, AppsFlyer, Adjust, Firebase, Google Analytics. Google
  strings are labels only: `Google` 0x013ab51c, `Google Play` 0x013c3ff4, subscription page text
  0x013c434c. (Bounded search over extracted strings; not a proof of absence in obfuscated code.)
- **Serilog** (file sink `log.txt` 0x013674ec; Seq sink as above) is compiled in. `Serilog.Sinks.Seq`
  strings: `api/events/raw` 0x013b84ec, `X-Seq-ApiKey` 0x013b84bc, `serverUrl` 0x013b844c,
  "Received failed result {0} when posting events to Seq." 0x013b7474. Host/activation unknown.

## 2. AppMetrica network protocol and persistence

**Startup and report:**

- `https://startup.mobile.yandex.net/` 0x013e9f94 + `analytics/startup?query_hosts=1&` 0x013e9ff4
  + `&uuid=` 0x013ea04c + `&deviceid=` 0x013ea074; also `protocol_version` 0x013e9f0c,
  `analytics_sdk_version_name` 0x013e9f44, `user-agent` 0x013e9e44, `Incorrect uuid` 0x013e9e74.
- `/report?` 0x013e9e1c and `deviceid` 0x013e9df4; `user-agent` 0x013e9e44. The report host is not a
  literal in the scanned strings. AppMetrica's public default is `https://report.appmetrica.yandex.net/report`
  (industry-standard SDK endpoint) — **inference**, verify by capture.
- `SdkName:com.yandex.mobile.metrica.sdk` asc 0x00caadde; `StartupUrlDhttps://startup.mobile.yandex.net/`
  asc 0x00caadb0; config fields `CustomHostUrl`, `CustomStartupUrl`, `ReportUrl`, `QueryHosts`
  asc 0x00d70f75–0x00d74668.
- SDK payload crypto/config names: `RSA_AES_CBC`, `GZIP` asc 0x00eaacc1/0x00eaaccd; event type
  constants `EVENT_INIT`, `EVENT_CRASH`, `EVENT_CLIENT`, `EVENT_ERROR`, `EVENT_PROTOBUF_CRASH`,
  `EVENT_PROTOBUF_ANR`, `EVENT_OPEN`, `EVENT_PUSH_TOKEN`, `EVENT_NOTIFICATION`, `EVENT_PROFILE`,
  `EVENT_REVENUE` etc. asc 0x00eaaa82–0x00eaac5e. These are SDK-internal capabilities.

**Persisted state** (app local data; exact folder not proven):

| Name | Offset | Notes |
|---|---|---|
| `Yandex.Metrica.{0}.json` | 0x01322bdc | analytics state; `{0}` likely key/id, unknown |
| `Yandex.Metrica.{0}.b.json` | 0x01322c44 | second/batch state |
| `Yandex.Metrica.Config` | 0x01322d24; asc 0x00d77daa (legacy config name) | SDK config incl. UUID, session IDs, counters, flags |
| `Yandex.Metrica.Sessions` | 0x01322d64 | session state |
| `appmetrica_push_version` | 0x01322b94 | push SDK version marker |
| `NetworkMetricaEvents.txt` | 0x013982e4 | network counters (app-level), see §4 |
| `YXAccountManager_MetricaEvents` | 0x013c6b9c | account-manager app-data container for saved metrica events |
| `YandexMetricaFolder.Current` | 0x01322c8c | folder API literal in error |

SDK config/session fields (asc): `UUID`, `LastStartupTime`, `LastStopTime`, `CurrentSessionId`,
`CurrentSessionEventCounter`, `DispatchPeriodMilliseconds`, `MaxReportsCount`, `TrackLocationEnabled`,
`ReportCrashesEnabled`, `SessionInactivityTimeoutMilliseconds`, `LastIdentityEventMilliseconds`,
`BackgroundSessionEventCounter`, `LegacyConfigFileName` (0x00d77a43–0x00d77b07, 0x00d77daa).
`LegacyConfigFileName` + `Yandex.Metrica.Config` suggests migration from an older store.

## 3. Analytics fields and identifiers

**App-level UWP field list (literal pool 0x01366954–0x01366e2c; see `strings-evidence.tsv`):**
`api_key_128`, `app_framework`=`native`, `windows_aid`, `limit_ad_tracking`, `device_type`,
`analytics_sdk_build_number`, `analytics_sdk_build_type`=`uwp10`, `app_build_number`,
`app_version_name`, `app_platform`, `WindowsPhone`/`Windows.Universal`,
`Windows.Devices.Input.TouchCapabilities`, `app_id`, `model`, `locale`, `os_version`, `manufacturer`,
`screen_dpi`, `scalefactor`, `screen_width`, `screen_height`, `analytics_sdk_version`;
`MetricaApiKey` 0x01366924 is the secret-store key name (value REDACTED).

**Generic SDK device model (asc field names; superset; UWP may fill fewer):**
`kit_version`, `api_key`, `app_id`, `manufacturer`, `model`, `os_version`, `screen_width`,
`screen_height`, `screen_dpi`, `scale_factor`, `locale`, `device_type`, `is_rooted`,
`app_build_number`, `android_id`, `adv_id`, `client_kit_version`, `clids`, `api_key_128`,
`app_framework`, `windows_aid`, `storage_type`, `os_api_level`, `kit_build_type`,
`kit_build_number`, `app_debuggable`, `uuid`, `device_id`, `app_platform`, `app_version_name`,
`ifv`, `ifa` (asc 0x00d73862–0x00d73fd4). Android-specific fields (`imei`, `sim_info`, `android_id`,
`is_rooted`, `clids`) are present in the shared model but UWP support is not established.

**Identifiers of special note:**

- **Windows advertising ID** `windows_aid`: field 0x013669b4; `Windows.System.UserProfile.AdvertisingManager`
  0x0133d8fc; SDK calls `GetAdvertisingId` and `GetLimitedAdTracking` (asc 0x00d77f48);
  `limit_ad_tracking` 0x01366a0c. `EasDeviceInfo` asc 0x00d77f92; `EasClientDeviceInformation`
  asc 0x00c30b29. → the SDK can read the per-user advertising ID and its limit flag.
- **`uuid` / `device_id`**: persisted config fields; startup query uses both `&uuid=` and
  `&deviceid=`; AppMetrica APIs `SetUuid`, `SetDeviceId` (asc 0x00d755aa/0x00d755b2).
- **`DeviceId` in app `DeviceInfo`**: asc 0x00f46c50; app logs `Get hardware ID Error`
  0x013cd134 and references `Windows.System.Profile.HardwareIdentification` 0x0136a0e4 → app-level
  device_id is likely hardware-derived (ASID/hardware token) rather than random. Not proven.
- **Package SID**: `ms-app://S-1-15-2-854309635-…` 0x013bf144; `ASID` 0x013bf214. This is an
  application identifier used by push/reporting, not a user secret.
- **`GeneralClientId`, `PartnerId`** in app wrappers asc 0x00d95df9/0x00d95e0e and 0x00f46be4.

**Generic AppMetrica ReportMessage model (high-sensitivity fields; capability only):**
`wifi_networks` (asc 0x00eab00d), `connection_type` (0x00eab025), `wifi_access_point` (0x00eab065),
`cellular_network_info` (0x00eab48d), `cellular_network_type` (0x00eab045), `ssid` (0x00d7307d),
`mac`/`signal_strength`/`is_connected` (0x00d72e9e–0x00d7309e), `cell_id`/`lac`/`country_code`/
`operator_id`/`operator_name`/LTE metrics (0x00d7315e–0x00d7347e), `imei` (0x00d72c2c),
`sim_info` (0x00d72c39), `time_zone` (0x00d72e43), `certificates_sha1_fingerprints` (0x00d72c50),
`network_interfaces` (0x00d72c09). These come from the SDK's shared model; on UWP the app is not
expected to populate SIM/cell/IMEI (no such capabilities), but Wi‑Fi/connection info may be
available via `NetworkInformation`. Mark as **potential**, not observed.

**DFID / fingerprint block** (0x013cd95c–0x013cdb24):
`{"dfid": {"tds": {0}, "fds": {1}, "boot_time": {2}, "apps": {"version": 0, "names": [{3}]}}}`
plus literals `winrt` 0x013cdb04, `WindowsStore` 0x013cdb24, `unknown` 0x013cdb54. This is a
device-fingerprint payload containing boot time and installed-app names. Whether the app sends it
is unknown; capability + format are present.

**User profile attributes / profile reporting:** `appmetrica` 0x013cd76c, `key starts with appmetrica`
0x013cd79c, `key length more then {0} characters` 0x013cd7ec, `appmetrica_name` 0x013cd84c,
`appmetrica_notifications_enabled` 0x013cd884, `appmetrica_birth_date` 0x013cd8dc,
`appmetrica_gender` 0x013cd91c; SDK `ReportUserProfile` asc 0x00cab613, `SetUserProfileID`
asc 0x00cab5fb, `ReportUserProfileInternal` asc 0x00cab66c, `UserProfile`/`WithBirthDate`/
`WithYearMonthAndDay` (asc 0x00d76e12–0x00d77035). → likely profile attributes (name, birth date,
gender, notifications enabled) sent to AppMetrica; trigger/flow not statically proven.

## 4. App-level AppMetrica events and backend metrica channel

**Backend metrica channel (App ↔ Yandex account backend):**

- `account/app-metrica-events` 0x013b400c (fetch); `account/mark-received-app-metrica-events`
  0x013b3fa4 (ack); `eventIds` 0x013b3f7c; log `CheckForBackendMetricaInfo error` 0x013b3f24.
- Methods: `GetAppMetricaEvents` asc 0x00d949f6, `ReportAppMetricaEventsRecived` asc 0x00d94a13,
  `CheckForBackendMetricaInfo` asc 0x00db0c6e, `ReportDailyMetricaUserEvent` asc 0x00db0c93;
  models `MetricaEvents` asc 0x00ccdf32, `MetricaEventsResponse` asc 0x00cd0e2d.
- Interpretation (medium): app polls backend for pending "app-metrica events", forwards/reports them
  to AppMetrica or its own reporting, then marks them received by `eventIds`. Event names/fields not
  fully recoverable. `ReportDailyMetricaUserEvent` likely sends a periodic user event.
- AccountManager has a dedicated stored-events container `YXAccountManager_MetricaEvents`
  0x013c6b9c, cookie-reception savers/reporters `CookieReceptionMetricaEventsSaver`/
  `CookieReceptionMetricaEventsReporter` (asc 0x00cd1b1e/0x00cd1b87), and
  `LoadAndReportSavedCookieReceptionMetricaEvents` asc 0x00d911dc; events
  `SaveCookieReceivedSuccessfully`/`SaveCookieReceiveFailure` asc 0x00d91109/0x00d91144.

**App-level event literals (selected; many more in `strings-evidence.tsv`):**

| Event/param | Offset |
|---|---|
| `ApplicationStart` | 0x013b3564 |
| `LocalMusicLibrary_Statistics_Collected` (+ `{"total_size_mb":…,"number_of_files_by_type":[…]}`, `fonotecaSize`) | 0x013bed8c, 0x013bed04, 0x013bf00c |
| `Funnel_PurchaseAlert_Shown` / `_ButtonClicked` / `_Closed` | 0x01362494 / 0x0136252c / 0x0136258c |
| `Funnel_PurchaseAlert_ProductSelected` / `_PurchaseCompleted` / `_MSStorePurchaseError` / `_MSStorePurchaseCancelled` | 0x013c353c / 0x013b0c94 / 0x013b4624 / 0x013c3634 |
| `Network_WiFi_Counter_1MB_Subscribed` / `_Not_Subscribed`; `Network_WWAN_Counter_1MB_Subscribed` / `_Not_Subscribed` | 0x0139832c / 0x0139838c / 0x013983f4 / 0x01398454 |
| `ReportInternalEvent` (app calls AppMetrica internal event API) | 0x013bf234 |
| `push_token`, `push_notification`, `yamp_l=`, `yamp_i=` | 0x013bf2e4, 0x013b7334, 0x013b7244, 0x013b726c |
| `LoginMetricaParams`, `Login_LoginWall_Shown`, `ExperimentsMetricaKey`, `ReportRate` | asc 0x00db0ff3, 0x00db10b6 region, 0x00dbdc0a |
| `Playlist_Click`, `PlayRadioFromTile` (likely analytics events) | 0x013e13c4, 0x013e1364 |
| `CollectStatAndSendToMetricaAsync fail.` | 0x013bee5c |

**Network-counter tracking (app-level):** `NetworkMetricaEvents.txt` 0x013982e4; file model fields
`NetworkWiFiSubscribedEventsCount`, `NetworkWiFiNotSubscribedEventsCount`,
`Network3GSubscribedEventsCount`, `Network3GNotSubscribedEventsCount` asc 0x00d91b69; helper
`NetworkMetricaHelper` asc 0x00cd2212; `CountDownloadData`/`SaveDownloadEvent`/`_bytesDownload`
asc 0x00d91974/0x00d91a04/0x00d91a27; `NetworkMetricaEvents` asc 0x00cd22d2. It accumulates bytes
downloaded per network type (WiFi / WWAN) and subscription status, then reports at 1 MB boundaries.
This is app-level analytics, not just the SDK.

**Other persisted analytics markers:** settings model `LastMetricaUserEventReportDate`,
`LastCollectedMusicLibraryStatisticDate`, `StartsCount`, `GeneratedInstalationUid`,
`WindowsInstallSourceReported` (asc 0x00d96c1c–0x00d971fc). `GeneratedInstalationUid` is persisted
and likely a per-install identifier; `WindowsInstallSourceReported` suggests install-source tracking.

## 5. Device headers and identifiers

- `X-Yandex-Music-Client` 0x01336bbc. Fragments in the same literal pool, in order:
  `; os_version=` 0x01336c1c, `; manufacturer=` 0x01336c4c, `; model=` 0x01336c84,
  `; clid=` 0x01336cac, `; device_id=` 0x01336cd4, `; uuid=` 0x01336d04.
  → **Inference (medium-high):** the value is a client/version prefix followed by these
  `; key=value` components. The prefix literal was not found; exact order/punctuation and whether it
  is on every API call were not captured.
- `X-Yandex-Music-Device` 0x01336d44; app `DeviceInfo` fields (manufacturer, model, device id,
  screen dimensions, OS version/build/family/architecture, app name/version) at asc 0x00d91fe0–
  0x00d923bf; log formatter `Device: {DeviceModel} ({DeviceManufacturer});` 0x013f988c.
  Reference API docs describe `X-Yandex-Music-Device` as the description of the device owning the
  queue; treat as a device identifier header (medium confidence on exact value, high on header
  name/fields).
- `X-Yandex-Music-Client-Now` 0x01336dd4, format `yyyy-MM-ddTHH:mm:ss.fffzzz` 0x01336d84 — client
  clock/request timestamp, likely anti-replay/telemetry.
- App package family name 0x013f9664; package SID 0x013bf144; `ASID` 0x013bf214.
- Account/session identifiers: `yandexuid` 0x013c25ac, `yandex_login` 0x013c25d4, `Session_id`
  0x013c2604; `x_token` 0x013e164c; `x-token` 0x013b4edc, `xtoken` 0x013b4f04, `sessionid`
  0x013b4f2c, `sessionId` 0x013b4f7c; `SetStoredCookies error` 0x013c6714. These are auth/session
  data, not device IDs, but are sensitive.

## 6. Push notifications

- Windows push channel: `Windows.Networking.PushNotifications.PushNotificationChannelManager`
  0x0136986c; SDK method `CreatePushNotificationChannelForApplicationAsync` asc 0x00aa500f;
  AppMetrica Push 0.3.1 types at asc 0x00ca93fd/0x00ca9594.
- App handling: `Procassing push from metrica` 0x013e0e94; `decoded link from metrica push {link}`
  0x013e0ee4; payload keys `{"notification_id":"` 0x013b7294, `","action":{"type":"` 0x013b72d4,
  `yamp_l=` 0x013b7244, `yamp_i=` 0x013b726c; deeplinks `yandexmusic://subscription_push` 0x013c1704.
- Analytics: `push_token` 0x013bf2e4, `push_notification` 0x013b7334; SDK methods
  `ProcessPushNotification` asc 0x00d704ad, `TryActivatePushChannel` 0x00d704d1,
  `ReportPushNotification` asc 0x00d70517; `ApplicationSid` asc 0x00d705a1; event types
  `PushOpen`=open, `PushReceive`=receive asc 0x00e16530/0x00e1653e.
- `appmetrica_push_version` persisted 0x01322b94. `Subscription_ExpireNotificationMessage`
  0x013e900c and toast template 0x013e8dcc suggest remote subscription notifications too.
  → Push token registration is to AppMetrica Push / Yandex push infrastructure; the exact server
  registration endpoint is not a literal in strings. This is a persistent device token + remote
  notification channel.

## 7. Feedback, error reporting and log upload

- **Feedback form:** `account/feedback` 0x013cb634; multipart (`multipart/form-data` 0x013cb24c);
  fields `feedbackType` 0x013cb544, `text/plain;charset=utf-8` 0x013cb574, `logFile` 0x013cb5e4,
  `isContent` 0x013cb60c, `logs.zip` 0x013cb5bc; `upload-url` 0x013cb2dc.
  Dialogs: `ms-appx:///Views/SendFeedbackDialog.xaml` 0x013ddddc, `SendErrorDialog.xaml` 0x01337324.
  Message body includes device info: template 0x013b0474 (`Application Version: …; OS: …;
  Manufacturer: …; Model: …;`) built by `BuildMessageWithDeviceInfo` asc 0x00d234b7.
- **Log upload to Yandex.Disk WebDAV:** `https://webdav.yandex.ru/` 0x013c23e4; `PROPPATCH`
  0x013c2044; `public_url` property 0x013c214e; public link `https://yadi.sk/…` regex 0x013c2334;
  success message `Uploaded logs to {url}` 0x013c1f34; failure `Upload logs failed.` 0x013c1f7c;
  `{0}.zip` 0x013c1f0c; `logs.zip` 0x013cb5bc; methods `UploadLogsToYaDisk` asc 0x00dbdfa3,
  `GetZippedLogsAsync` asc 0x00dbdfc0, `ZipAllLogsAsync` asc 0x00dbdfe7, `LogPath` asc 0x00dbe057.
  There is a **hardcoded WebDAV Basic Authorization credential at 0x013c246c — value REDACTED; do not
  reuse**. This upload is user-triggered (`SendLogsCommand`, `UploadLogs_ButtonTitle`, etc.).
- **Crash / error reporting:** app-level `OnUnhandledException`/`HandleException` asc 0x00a870b3,
  `ProcessExceptionAsync` asc 0x00d17465, `SubmitError` asc 0x00d1763b / 0x00a87164,
  `OnBeforeSubmitError` asc 0x00d17673 / 0x00a87183, `ReportError` asc 0x00c55a07,
  `SupportEmail` asc 0x00d1769d. AppMetrica: `ReportUnhandledException` asc 0x00cab59c,
  `ReportCrashesEnabled` asc 0x00d77a60, `CrashTracking` 0x01434910, `EVENT_CRASH`/
  `EVENT_PROTOBUF_CRASH`/`EVENT_PROTOBUF_ANR` asc 0x00eaaa9e/0x00eaaa… . The app's `SubmitError`
  destination is not resolved statically (could be an email to SupportEmail, an API, or AppMetrica).
  No Sentry/AppCenter/HockeyApp/etc. strings found. **Crash upload path: not proven; AppMetrica is
  the candidate automatic crash reporter.**
- **Serilog file log:** `log.txt` 0x013674ec; `Logs` 0x01367514; `log.txt` + `{0}.zip`;
  file paths under app local data. Timeout/error strings (`Response timeout to`, `Error during
  request to`) show HTTP details may be logged. Whether logs contain tokens/cookies/PII is not
  determined.

## 8. Social SDKs and auth-related telemetry

- VK: `VK.WindowsPhone.SDK-XAML` in package; `VKHttpRequestHelper` 0x013351ac logs baseUri and
  parameters (`>>> VKHttpRequestHelper starting http request. baseUri = {0}; parameters = {1}`);
  OAuth `https://oauth.vk.com/authorize?...response_type=token` 0x0132219c; API
  `https://api.vk.com/method/{0}` 0x013222ac; token key `VKSDK_ACCESS_TOKEN_DONTTOUCH`
  0x013b9b44; `VKCaptchaRequestUserControl.xaml` 0x013ba084; `VKConfig.xml` 0x013da5d4.
- Facebook: `winsdkfb` in package (manifest in-process server list); `winsdkfb.FBSession` 0x013e077c,
  `winsdkfb.FBPermissions` 0x013e07bc; requested permissions `public_profile` 0x013e0684,
  `user_birthday` 0x013e06bc, `user_likes` 0x013e06ec, `public_profile,user_birthday,email`
  0x013e071c; app ID literal 0x013e064c (value omitted). `FBSDKAppEvents` in SDK; no app-level
  `FBSDKAppEvents` call string found (only `winsdkfb.FBSDKAppEvents` type metadata).
- **Google**: no Google SDK, OAuth or analytics host in Y.Music.dll; `Google`/`Google Play`
  literals relate to subscription labels (0x013ab51c, 0x013c3ff4, 0x013c434c).
- Yandex OAuth/social: `auth/social/start?provider=` 0x013e05fc, `auth/social/native_start/?application=`
  0x013e0374, `provider_token=…` template 0x013e0434 (client secret REDACTED), `vkontakte-music`
  0x013e04f4, `social:vk` 0x013b4484, `social:fb` 0x013b44ac, `auth/social/profiles/add`
  0x013b4d34; `https://social.yandex.ru/broker/redirect` (URL list).
- Auth telemetry: `LoginMetricaParams` asc 0x00db0ff3; `Login_LoginWall_Shown` asc 0x00db10b6 region;
  `SocialAuthorizationOnComplete` 0x013c798c; `FinishAuthentification AddSocialProfile facebook
  Exception` 0x013b3794; `AuthenticateUser by sessionId` 0x013b2aac / `by xtoken` 0x013b2afc.
  → login method/social provider is sent to AppMetrica; passwords are not in these strings (but
  password fields exist 0x013b4fa4 and `PasswordVault` type 0x01369c7c in the type table).

## 9. Location

- Manifest has **no** `location` capability. `Windows.Devices.Geolocation.Geolocator` type at
  app 0x01369034 is referenced, but a UWP app without the capability cannot obtain location.
- AppMetrica carries a full location model (`Lat`/`Lon`/`Precision`/`Speed`/`Altitude` asc
  0x00d70c9c–0x00d70d07; `LocationProvider`, `LocationDataProvider`; `LocationTracking` 0x01434afe;
  `location` 0x0143507c; `location_tracking_enabled` 0x0143508e; `CustomLocation` 0x01434966;
  `TrackLocationEnabled` asc 0x00d77a43) and `LocationTracking` config flag. `Geolocator` may be
  present in the shared/.NET type table or SDK. **Conclusion:** location collection is at most
  latent/disabled on this package; no `location` permission is declared, so treat the app as not
  location-capable. Do not add location to the WPF client.

## 10. What a privacy-minimized WPF client should disable / avoid by default

**Do not implement / leave off by default**

1. **AppMetrica entirely** (SDK, startup, report, push). No analytics framework; if the project
   insists on telemetry, make it opt-in, local-first, with an explicit endpoint and a privacy notice.
2. **All app-level analytical events**: library statistics, network byte counters, purchase funnel,
   login-wall/experiment events, cookie-reception events, `ApplicationStart`, `ReportRate`,
   `ReportDailyMetricaUserEvent`, backend metrica polling (`account/app-metrica-events`,
   `account/mark-received-app-metrica-events`).
3. **Advertising ID / limited-ad-tracking reads** (`AdvertisingManager`, `windows_aid`,
   `limit_ad_tracking`, `GetAdvertisingId`, `GetNetworkAdapterId`); never read
   `HardwareIdentification`/`EasClientDeviceInformation`/`EasDeviceInfo` for identifiers.
4. **Device fingerprint (`dfid`), installed-app enumeration, boot-time telemetry, Wi-Fi SSID/BSSID/
   cell/SIM/IMEI, location**; no `location` capability or geolocation API use.
5. **`X-Yandex-Music-Client` device payload**: do not send manufacturer/model/os_version/device_id/
   uuid/clid in a header. If the API needs an `X-Yandex-Music-Client` value (some endpoints do),
   send only a generic client name/version; generate a random local device id (UUID) if a
   `device_id` is technically required, never a hardware id. Do not add `X-Yandex-Music-Client-Now`
   or `X-Yandex-Music-Device` unless an endpoint requires it; if it does, use a random per-install
   value and disclose it.
6. **Push**: no AppMetrica Push / remote push registration by default; no `push_token` reporting.
   Use local notifications or an opt-in push service with its own disclosure.
7. **Feedback/log uploads**: if feedback is offered, send only the user-written message, no device
   info, no automatic logs.zip, no Yandex.Disk WebDAV upload; do not embed the original's hardcoded
   WebDAV credential or support email flow. Link to a support page instead.
8. **Facebook/VK SDKs**: do not bundle them for ordinary use. If social sign-in is needed, use
   OAuth in the system browser (PKCE/public client) without Facebook `user_birthday`/`user_likes`/
   `email` scopes; avoid `FBSDKAppEvents`. Do not send `provider_token` through an embedded secret.
9. **Crash auto-upload**: keep crash logs local; if opt-in reporting is added, redact tokens,
   cookies, URLs and user content; do not use `ReportUnhandledException`.
10. **Seq/Serilog remote shipping**: skip `api/events/raw` + `X-Seq-ApiKey` and any log-upload sink.
11. **Persistent analytics/search history**: keep only functional settings; don't persist search
    history or `GeneratedInstalationUid` by default.
12. **Cookies/session**: store tokens in Windows Credential Manager/DPAPI, not plaintext files;
    never log `x-token`, `sessionid`, `Session_id`, `yandexuid`, `yandex_login`; use minimal cookies.

**Keep (functional, not telemetry)**

- OAuth device-flow / token auth (no embedded client secret) and minimal user profile.
- Required `X-Yandex-Music-Client` generic value if the API rejects requests without it.
- Search/history only locally and clearable; like/favorite state; play queue and settings.
- Local SQLite/cache + cover cache for offline; no analytics tables.
- Envelope encryption/DPAPI for tokens; user-controlled log folder with no auto-upload.

## 11. Unknowns / redactions

- Secrets: embedded JSON secret bundle at **0x0133ea9c** (Passport client secrets, Metrica API key,
  HLS/offline/download secrets; values REDACTED), a standalone client-secret literal at
  **0x013e03dc** (adjacent to the `provider_token=…` template at 0x013e0434; REDACTED), the hardcoded WebDAV Basic Authorization at **0x013c246c** (REDACTED),
  and client/app IDs (e.g. Facebook app ID at 0x013e064c; not repeated). A `MetricaApiKey` value was
  observed inside the blob but is not reproduced.
- Not proven: exact AppMetrica activation config (crash/location/ad-ID flags), whether all event
  literals are actually emitted on this build, how `appmetrica_*` attributes are used, whether DFID
  is enabled, report host, push registration endpoint, Seq activation/host, and the destination of
  the custom `SubmitError` path. Confirm with network capture / runtime instrumentation; this is a
  static string/metadata analysis, not observed execution.
