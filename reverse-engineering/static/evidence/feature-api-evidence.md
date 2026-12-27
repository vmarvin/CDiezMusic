# Feature / API / local-storage evidence dossier

Target: Yandex.Music 4.54.8517.0 UWP. Offsets are file offsets in `Y.Music.dll` (UTF-16 literals
unless marked `asc:`). Endpoint strings are **literals from the binary**; where paths are assembled
from fragments this is stated. A separate behavioural contract (responses, auth, live probes) is
being produced under `../../api/`; this file covers what the shipped client itself contains.

## 1. Base hosts (production; test/QA/Sandbox/PR also compiled in and selectable in Dev settings)

| Purpose | Host | Offset |
|---|---|---|
| Music API (primary) | `https://api.music.yandex.net/` | 0x0132287c |
| Track download loader | `https://loader.music.yandex.net:8443/` | 0x013228cc |
| Match service | `https://match.music.yandex.net/` | 0x0132292c |
| Storage | `https://storage.music.yandex.ru/` | 0x01322824 |
| Web / deep links / OAuth web | `https://music.yandex.ru` | 0x013229bc |
| OAuth / Passport | `https://oauth.yandex.ru/` 0x013684b4, `https://passport.yandex.ru/` 0x0136838c | — |
| Registrator / phone auth | `https://registrator.mobile.yandex.net/…` | 0x013b4e2c etc. |
| Avatars | `https://avatars.mds.yandex.net/get-yapic/` 0x013ab454, `https://avatars.yandex.net/get-yapic/` 0x013c8214 | — |
| Payments (Yandex Trust) | `https://trust.yandex.ru/api/bind_card` 0x013c3c5c, `/supply_payment_data` 0x013c3a94, `/unbind_card` 0x013c3884 | — |
| Yandex Plus | `https://plus.yandex.ru/bookmate?widgetServiceName=musicuwp&clientSource=music` | 0x01397b6c |
| WebDAV (log upload) | `https://webdav.yandex.ru/` | 0x013c23e4 |
| Support / legal | `https://yandex.ru/support/music-app-windows/` 0x013e1d64; `https://legal.yandex.ru/music_mobile_agreement/components` 0x013e1dd4 | — |
| VK | `https://oauth.vk.com/authorize?...response_type=token` 0x0132219c; `https://api.vk.com/method/{0}` 0x013222ac | — |
| AppMetrica | `https://startup.mobile.yandex.net/` 0x013e9f94 | — |
| Diagnostics | `https://s09{man,sas,vla,myt,iva}.storage.yandex.net/mds-test/5mb.dump` 0x013ddeac–0x013de0ac | — |
| Facebook | graph endpoints inside `winsdkfb.dll` (app ID/perms in Y.Music.dll; no graph host literal in Y.Music.dll) | — |

Test environments compiled in (not for production): `https://api.mt.yandex.net/` 0x013cc79c,
`https://api-pr-{0}.mt.yandex.net/` 0x013cc7ec, `https://api.music.qa.yandex.net/` 0x013ccb54,
`https://api-pr-{0}.music.qa.yandex.net/` 0x013ccbac, `https://api.sandbox.music.yandex.net/`
0x013ccc3c, `https://music-api-qa.crowdtest.yandex.ru/` 0x013cc9fc, plus QA/Sandbox variants of
loader/match/storage; `oauth-test.yandex.ru` 0x013683dc, `passport-test.yandex.ru` 0x0136842c.
Full URL list: `urls-app-region.tsv` (109 URLs) and `../../urls-and-hosts.txt`.

## 2. API endpoint literals (from `paths-app-region.tsv`; plus fragments)

### Account / auth / sessions

- `account/status` 0x013b4544; `account/experiments` 0x013b4cf4; `account/feedback` 0x013cb634;
  `account/consume-promo-code` 0x013cb9dc; `account/start-trial` 0x013c7ddc;
  `account/app-metrica-events` 0x013b400c; `account/mark-received-app-metrica-events` 0x013b3fa4.
- `/account/billing/order-info` 0x013b0d24; `/account/submit-native-order` 0x013b0ddc;
  `/account/submit-windows-phone-store-receipt` 0x013b48bc;
  `/account/social/profiles/add` 0x013b4d34;
  `/account/user-payment-methods` 0x013c3734;
  `/account/stop-native-subscriptions` 0x013c3f6c.
- `/auth?origin=` 0x013c68dc, `/auth?retpath=` 0x013c6934; `/auth?retpath=` + `https://music.yandex.ru/`;
  `{0}authorize?response_type=token&client_id={1}&redirect_uri={2}&force_confirm={3}&language={4}`
  0x013c6804.
- `device/code` 0x013c6e1c; `device_code`/`deviceCode` 0x013c6dbc/0x013c6dec; `code.empty`,
  `code.invalid`, `confirmations_limit.exceeded`, `number.empty`, `number.invalid`,
  `sms_limit.exceeded` 0x013c6e4c–0x013c6f64.
- Yandex registrator: `/1/oauth/token/` 0x013b4e2c with `client_id`, `client_secret`, `consumer`,
  `grant_type`, `x-token`, `xtoken`, `sessionid`, `sessionId`, `username`, `password`,
  `x_captcha_key`, `x_captcha_answer` (0x013b4dac–0x013b5024); phone confirm submit/commit and
  phonish registration (urls in `urls-app-region.tsv`: 0x013c71c4/0x013c740c/0x013c74e4).
- `registration/music?retpath=` 0x01322a04; `passport?mode=restore&retpath=` 0x01322a54.
- Social: `auth/social/start?provider=` 0x013e05fc; `auth/social/native_start/?application=`
  0x013e0374; `provider_token={0}&client_id={1}&client_secret={2}&scope={3}` 0x013e0434
  (client_secret value REDACTED); `vkontakte-music` 0x013e04f4; `social:vk`/`social:fb`
  0x013b4484/0x013b44ac.

### Tracks / playback / queues

- `/tracks?settings2=true` 0x0135a8a4; `/tracks` 0x013c0d84 (likely track detail);
  `/tracks/{0}/download-info?{1}` 0x0136035c; `/get-mp3/` 0x013afbdc; `downloadInfo` 0x013afbac;
  `audio/mpeg` 0x013afebc.
- `queues/{0}/update-position?currentIndex={1}&isInteractive={2}` 0x0135ffbc; `queues/` 0x01366214.
- `/likes/tracks` 0x013b265c; `/likes/tracks/add-multiple` 0x013c62c4; `/likes/tracks/remove`
  0x013cb99c; `/dislikes/tracks` 0x013b208c; `/dislikes/tracks/add-multiple` 0x013cb94c;
  `/dislikes/tracks/remove` 0x013cb904; `/track-ids-by-rating` 0x013c464c.
- `/likes/albums?rich=true` 0x013b2614; `/likes/albums/add` 0x013c54d4; `/likes/albums/` 0x013c5534
  (+ `/remove` 0x013c556c); `/likes/artists?with-timestamps=true` 0x013b25b4;
  `/likes/artists/add` 0x013c61ec; `/likes/artists/` 0x013c622c; `/likes/playlists` 0x013b257c;
  `/likes/playlists/add` 0x013c578c; `/likes/playlists/` 0x013c57f4.
- `/similar` 0x013c0dac; `/supplement` 0x013b284c; `/brief-info` 0x013bc0ac; `/with-tracks`
  0x013c5404; `/playlist-ids` 0x013cbb54; `/tags/` 0x013cbb84; `/change` 0x013cba54; `/delete`
  0x013c5a9c; `/name` 0x013c5d14; `/all_accounts` 0x013c4fa4. Likely fragments appended to
  playlist/album/artist paths; full assembly not proven.
- `/likes/artists?with-timestamps=true`, `/likes/albums?rich=true`.
- `artists/` 0x013b0e2c; `albums/` 0x013c5434; `tracks/` 0x013b287c; `users/` 0x013b1f4c;
  `playlist/` 0x013cbbec; `playlists/personal/` 0x013cbbac; `/playlists/` 0x0139850c;
  `/playlists` 0x013b2714; `/playlists/list` 0x013b27c4; `/playlists/create` 0x013b1f14;
  `playlists/list` 0x013c8dbc.
- `/metatags/` 0x013bd2f4; `/composers` 0x013bd3ec; `/artists` 0x013bd43c; `/albums` 0x013bd464;
  `/direct-albums` 0x013bd48c; `/also-albums` 0x013bd5cc; `metatags` and `metatags/{id}` deep links.

### Radio (Rotor) / stations / My Wave

- `rotor/stations/dashboard` 0x01364bbc; `rotor/stations/list` 0x01364c04; `rotor/account/status`
  0x013b396c; `rotor/station/` 0x0135a8ec; `rotor/station/user:` 0x013cbadc; `/feedback` 0x013614dc.
  (Likely `rotor/station/{station}/feedback`, e.g. `user:…`; full assembly inferred.)
- `/rotor/station/user:…`; `feedbackType`-less radio feedback strings: "TrackFinished radio
  feedback", "Dislike radio feedback", "Skip radio feedback", "TrackStarted radio feedback"
  (0x0136117c–0x0136135c).
- `CanSkipRadio`, `GetLeftSkipsCount`, `radioTypeBlacklist` asc 0x00d95cca region; `RadioSkipsPerHour`
  0x0135a104.

### Home / landing / feed / editorial / charts / podcasts / non-music

- `landing3/chart` 0x013bbd74; `landing3/metatags` 0x013c28c4; `landing3/podcasts` 0x013cb81c;
  `landing3/new-playlists` 0x013cb854; `landing3/new-releases` 0x013cb89c.
- `feed/wizard/is-passed` 0x013c4704; `feed/wizard/finish` 0x013cb6dc; `feed/wizard/get-artists`
  0x013cb71c; `feed/wizard/get-genres` 0x013cb764; `feed/promotions/` 0x013cb7ac;
  `/feed/playlists/seen` 0x013c585c.
- `editorial/categories` 0x013cba9c; `editorial/promotions/` 0x013c8cd4.
- `chart/podcasts` 0x013cb7e4; `search/suggest` 0x013c8b44; `search/examples` 0x013cbb1c.
- `/non-music/catalogue` 0x013c285c; `/non-music/category/` 0x013c2774.
- `/settings2` 0x0136333c; `/info` 0x013632b4.
- `landing3/...` home feed blocks; podcast/chart pages.

### Feedback / log upload / diagnostics

- `account/feedback` 0x013cb634; `/feedback` 0x013614dc (radio feedback); `multipart/form-data`
  0x013cb24c; `logs.zip`/`logFile`.
- `https://webdav.yandex.ru/` 0x013c23e4 + `PROPPATCH` 0x013c2044 + `public_url` 0x013c214e →
  `yadi.sk` public link 0x013c2334. (Separate from `account/feedback`.)
- Diagnostics: five `mds-test/5mb.dump` URLs 0x013ddeac–0x013de0ac; UI `NetworkDiagnosticsDialog`.

## 3. App pages / feature surface

108 XAML paths extracted (`xaml-assets-app-region.tsv`). Main areas:

| Area | Views / evidence |
|---|---|
| Home/landing | `Views/MainPage.xaml`, `MainSubPages/MainSubPage.xaml`, `ChartPage.xaml`, `TagPlaylistsView.xaml`, `FeedPromoPage.xaml`, `EditorialCategoriesPage`, `EditorialCategoryPage`; `new-releases`, `new-playlists`, `album-chart`, `LoadPodcasts`, `LoadAlbumChart` |
| Search | `SearchPage.xaml`, `AllSearchResultsPage.xaml`, `SearchUserControl`, `SearchResultsUserControl`; `SearchHistory`, `PreloadedSearchExamples`, `SearchExamplesShort` |
| Radio/Wave | `RadioPage.xaml`, `RadioSubPage.xaml`; `rotor/stations/*`; `My Wave`/dashboard strings (`EditorialCategories`, `DashboardStations`, `RadioStations`, `SelectedGenre`) |
| Collection ("Fonoteca") | `Fonoteca/FonotecaTracksPage`, `FonotecaPlaylistsPage`, `FonotecaAlbumsPage`, `FonotecaArtistsPage`, `PlaylistDetailsPage`, `AlbumDetailsPage`, `ArtistCatalogPage`, `PlaylistOfflinePage`, `AlbumOfflinePage` |
| Tracks / albums / artists / playlists | `PlayerTracksPage`, `ArtistPages/ArtistTracksPage`, `ArtistAlbumsPage`, dialogs and details pages; `AllPlaylists`, `PlaylistSelectorDialog` |
| Podcasts / non-music | `landing3/podcasts`, `chart/podcasts`, `NonMusic/NonMusicCatalogPage`, `NonMusicCategoryPage`, `NonMusicCategoryItemsPage`, `Metatags/*` (non-music taxonomy not confirmed; likely audiobooks/other non-music) |
| Player | `PlayerPage`, `OverlayPlayerPage`, `Controls/MiniPlayer/MiniPlayerControl` (+ volume/radio/audio-settings/progress/equalizer flyouts), `Controls/Dialogs/PlayerTutorial`, `LikeTutorial`, `WhatsNew`, `Review`, `Subscription*`, `CustomAlert`, `CvnHelp` |
| My files / local library | `MyFilesPage.xaml`, `LocalItemContextMenu`, `ExtractMusicPropertiesFromFileAsync`, `LocalTrack`, `LocalPlaylist`, `LocalFolder`, `LocalTracksSortType`; `musicLibrary` capability; file-type association list in manifest (mp3/aac/amr/m4a/wav/wma/mka/opus/ac3/mpa/flac/adt/adts/m3u/wpl/zpl) |
| Auth | `Auth/UserAuthPage`, `SocialAuthPage`, `RegistrationPage`, `PhoneRegistrationPage`, `PhoneConfirmationPage`, `OtherAuthPage`, `WebViewAuthPage`, `XBoxAuthPage`, `AccountSuggestionsPage`; `YXAccountManager` app service `com.yandex.cookie` |
| Payments / Plus | `Payments/SuccessfulPaymentPage`, `SelectPaymentMethodPage`, `SelectCreditCardPage`, `NewCreditCardPage`, `ManageSubscriptionsPage`, `GiftPage`; `trust.yandex.ru` calls; Windows Store receipt and IAP (`InAppPurchase`); Google Play/App Store labels only for subscription management text |
| Settings / About | `SettingsPage.xaml`, `AccountPage.xaml`, `HotKeysPage.xaml`, `DevelopSettingsControl.xaml`, diagnostics dialog; settings include theme, language, network mode, audio quality, equalizer, startup task, sync queue, offline, cache clearing, logs upload, environment switching |
| Onboarding | `WizardPage.xaml`, `FirstLoadPage.xaml`, `SplashScreenPage.xaml`; wizard genres/artists; `feed/wizard/*` |
| Deep links / protocol | `yandexmusic://` scheme plus `music.yandex.ru`/`radio.yandex.ru` AppUriHandler; manifest protocol `yandexmusic`, file associations, startup task, background task |
| Background audio | `backgroundMediaPlayback` capability; `Y.Music.Background.winmd`, `ScheduledAgentTask` (timer), `BackgroundAgentSettings.txt`; Windows `MediaPlayer`, SystemMediaTransportControls |

## 4. Auth methods supported (static evidence)

1. **Yandex username/password** (`username`, `password`, `x_captcha_key`/`x_captcha_answer`) against
   registrator `/1/oauth/token/`, plus `x-token`/`xtoken`/`sessionid` variants; `AuthenticateUser by
   sessionId` 0x013b2aac and `by xtoken` 0x013b2afc; captcha fields and `CaptchaUrl`.
2. **Yandex phone registration/confirmation** (`/1/bundle/phone/confirm/submit/`, `/commit/`,
   `/1/account/register/phonish/?consumer=ru.yandex.mobile.music`).
3. **WebView sign-in** (`WebViewAuthPage`, `WebAuthViewModel`; cookies `Session_id`, `yandexuid`,
   `yandex_login`; `User has authorized in webview` 0x013c6a74; `Session cookie was found/lost`).
4. **OAuth / device code**: `device/code` 0x013c6e1c, `device_code`/`deviceCode`,
   `{0}authorize?response_type=token&client_id=…` 0x013c6804, `oauth` / `passport` base literals
   0x013c69d4/0x013c69fc.
5. **Social**: VK (`oauth.vk.com`, `api.vk.com`, token in isolated storage key
   `VKSDK_ACCESS_TOKEN_DONTTOUCH`), Facebook (`winsdkfb`), Yandex social via
   `auth/social/start`/`native_start`, `provider_token=…`, `account/social/profiles/add`.
6. **Xbox** (`XBoxAuthPage.xaml`) — likely Yandex OAuth through Xbox; no separate API strings.
7. **Tokens/session storage**: `Windows.Security.Credentials.PasswordVault` and
   `PasswordCredential` types (0x01369c7c/0x01369cec); `YXAccountManager` (own WinMD, app service
   `com.yandex.cookie`, mutex `YXAccountManager_Mutex` 0x013c6b54); `SetStoredCookies error`
   0x013c6714. `x_token` 0x013e164c; token type strings in models.

## 5. Local files, database and cache

| File/folder | Offset | Role |
|---|---|---|
| `MusicAppSettings.txt` / `MusicAppSettings.bak` | 0x01366344 / 0x013663dc | main settings + backup (settings model/asc 0x00d96c1c–0x00d971fc) |
| `BackgroundAgentSettings.txt` / `ScheduledAgentSettings.txt` | 0x0136477c / 0x013caedc | background agent state |
| `InAppSettings.txt` | 0x013b485c | IAP state |
| `musicdb_{0}.sqlite` (SQLite via EF Core, `e_sqlite3.dll`) | 0x0136670c | music DB; `T_Track`, `T_PlaylistTrack`, `T_Album`, `T_Artist`, `T_TrackAlbum`, `T_TrackArtist` SQL at 0x013cabbc–0x013cae5c; `{0}` likely account id |
| `NetworkMetricaEvents.txt` | 0x013982e4 | network analytic counters |
| `log.txt` / `Logs` / `logs.zip` / `{0}.zip` | 0x013674ec / 0x01367514 / 0x013cb5bc / 0x013c1f0c | Serilog logs and archives for upload |
| `Yandex.Metrica.*` | see privacy dossier | AppMetrica state/config/sessions |
| `CachedCovers`, `ms-appdata:///local/` | 0x01359ff4 / 0x0135a024 | cover cache in local app data |
| `MusicCache`, `Temp`, `.sqlite`, `.cached` | 0x013cbc34 / 0x013cbc14 / 0x013cbc64 / 0x013b6c1c | cache/temp folders & markers |
| HLS: `index.m3u8`, `#EXT-X-KEY:`, `METHOD=`, `URI=`, `audio/mpeg` | 0x013be744, 0x013affcc–0x013b0024, 0x013afebc | HLS playback/offline; `HlsOfflineTrackSecret` key name in secret blob (REDACTED) |
| `XmlCharType.bin` | 0x0133a574 | framework resource, not app data |

Evidence the app remains functional offline: `NetworkMode_Offline` 0x01358914, `NetworkMode` 0x013ac13c,
`ShowOnlyOfflineTracks` 0x013ac094, `NetworkMode_WifiOnly`, offline pages above, `Offline_Warning_*`
0x01359cdc–0x01359dac, `SyncQueue`, `IsNeedFonotecaSync`, `Stage1..7Sync…` sync pipeline and
`SynchronizeAudioPlays`. Offline track storage uses `.cached` files and HLS `index.m3u8` + key handling.

## 6. Playback and equalizer

- System playback: `Windows.Media.Playback.MediaPlayer` 0x0136471c; `AudioGraphPlayer` /
  `Windows.Media.Audio.AudioGraph` 0x0136949c; `Creating SystemMediaPlayer with {AudioSettings}`
  0x013641c4; `Creating AudioGraphPlayer with {AudioSettings}` 0x013cb0fc; status/error messages
  (0x013caff4–0x013cb214); `SystemMediaTransportControls` 0x0135944c; background audio capability.
- Audio settings (persisted): `HighAudioQuality`, `IsMuted`, `ClockRateForPodcast`,
  `IsEqualizerOn`, `EqualizerPreset`, `EqualizerGains` (asc 0x00d9af04–0x00d9b0ef).
- **Equalizer** (`Y.Music.AudioCustomEffects.EqualizerEffect`, `EqualizerFlyout.xaml` 0x013df484):
  `isOn` 0x01364274, `frequencyCenters` 0x0136423c, `gains` 0x01364294; `EqualizerType`,
  `BandsCount`, `FrequencyCenters`, `customPreset`, `defaultPreset` asc 0x00d9b395–0x00d9b3b2;
  `Windows.Media.Audio.EqualizerEffectDefinition` 0x013cb1a4.
  Presets: `Custom`, `Default`, `Classical`, `Club`, `Dance`, `Full Bass`, `Full Bass and Treble`,
  `Full Treble`, `Laptop Speakers`, `Large Hall`, `Live`, `Party`, `Reggae`, `Rock`, `Soft`,
  `Soft Rock`, `Techno` (0x01364364–0x0136462c); `Equalizer_Preset ` label 0x01364654.
  UI labels `Equalizer_Title`, `Equalizer_OnText`, `Equalizer_OffText`, `Equalizer_Settings`
  (0x013b5194–0x013b523c). Native AudioGraph implementation was a separate WinRT component
  (`Y.Music.AudioCustomEffects.winmd`), so the exact DSP/gain values are not in the strings.
- Playback features implied by strings: skip next/prev, seek, shuffle/repeat, volume/mute, like/
  dislike, high quality toggle, playback speed for podcasts (`ClockRateForPodcast`), endless music,
  queue sync, radio skip limits, auto-pause, background audio, local playback, cache/offline.
  `IsHLSSupportEnabled`/`windowsHLSSupport`, `IsStrmOn`/`windowsStrmProtocol`,
  `IsArrowsQuickSeekEnabled`/`winArrowsQuickSeek`, `IsAfterWizardAlert`/`windowsAfterWizardAlert`,
  `IsYaPlusOn`/`winPlus` are experiments/flags (asc 0x00dbdc0a–0x00dbdd5c).

## 7. Recommended WPF scope (faithful, privacy-minimised, achievable)

**Phase 1 (core):** auth (device flow/token or WebView-equivalent), home/landing, search,
tracks/albums/artists/playlists, collection/likes, playlists, radio/My Wave station list & feedback,
podcasts, player with queue + shuffle/repeat + volume/seek + like/dislike + background media keys,
local files import/playback, settings, caching (SQLite + covers), explicit proxy setting, error
diagnostics without telemetry.

**Phase 2:** offline downloads (HLS or plain), equalizer presets/gains, playback speed, crossfade/
gapless if desired, lyric fetch/display, themed UI, keyboard shortcuts, deep links/args
(`yandexmusic://`), update/diagnostics page, import/export settings.

**Deprioritise / omit:** payments & Plus management (Trust bind-card, Windows Store receipts),
phone registration, Xbox auth, social login (VK/FB), AppMetrica/push, log-to-Yandex.Disk upload,
"develop" environment switches, old UWP-specific assets.

**Protocol notes for WPF:** use `https://api.music.yandex.net/`; send a generic
`X-Yandex-Music-Client` (required by some endpoints per reference API), and avoid device headers
unless needed; auth via `Authorization: OAuth <token>` or session cookie (see `../../api/` report);
track download: `tracks/{id}/download-info` → signed URL + `get-mp3`/HLS; images via
`avatars.mds.yandex.net/get-yapic/…`; search suggestions `search/suggest`; landing blocks
`landing3/*`; rotor `rotor/stations/*`.
