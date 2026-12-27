# Yandex Music API — live contract for the WPF client

**Probe date:** 2026-12-27, ~10:44–10:58 MSK (UTC+3) · **Mode:** anonymous only; no login completed; no user account touched
**Network:** Python 3.14 `urllib` via local HTTP proxy `http://127.0.0.1:10808` (direct network and curl TLS fail in this workspace)
**Reference:** [MarshalX/yandex-music-api v3.3.1](https://github.com/MarshalX/yandex-music-api) (released 2026-12-25), checkout at `.tools/ref/yandex-music-api-main`
**Probe tool:** [`tools/api/probe.py`](../../tools/api/probe.py) · usage in [`tools/api/README.md`](../../tools/api/README.md)
**Raw evidence (sanitized):** [`samples/`](samples/) — start with [`endpoint_matrix.json`](samples/endpoint_matrix.json)

> **Secrets:** OAuth client credentials are the public Android Music client pair documented in the reference and present in the original app; values are **omitted from this report**. `access_token`, `refresh_token`, `device_code`, `user_code`, and signed stream URLs are not stored or printed anywhere in this report or the samples. No token was obtained.
>
> **Legend:** **[V]** = verified live on 2026-12-27. **[R]** = inferred from the reference client models/tests, **not** verified live (we deliberately did not log in). Anything not marked is unverified.

---

## 1. Executive verdict

**A privacy-minimized WPF client is realistic today, and better than expected without login.**

- **Anonymous (no token) works for almost all discovery and metadata:** account/status, search (all types), generic `/feed`, chart, genres, albums, artists, tracks, public playlists, public likes, radio station catalogue, images. **50 of 63** recorded probe calls returned HTTP 200 anonymously; most remaining ones were the expected auth-only calls.
- **Anonymous playback works, but only ~30-second previews.** In our sample, `/tracks/{id}/download-info` returned one `preview:true` mp3 128 kbps item for every anonymous request; resolving it yields a valid `audio/mpeg` stream (`206`, `481115` bytes = ~30 s at 128 kbps, matching `previewDurationMs: 30000`). **14/14 distinct tracks checked were previews** ([`preview_survey.json`](samples/preview_survey.json), [`stream_direct_info.json`](samples/stream_direct_info.json)). Full tracks / lossless need a token (and for lossless, subscription).
- **OAuth Device Flow works up to the pending-poll step and is the right login route.** `POST https://oauth.yandex.ru/device/code` returns `{device_code, user_code, verification_url, expires_in, interval}`; a single `POST https://oauth.yandex.ru/token` poll returned `400 {"error":"authorization_pending",...}`. The original UWP app already contains Device Flow code paths (`TryAuthenticateByDeviceCode`, `DeviceCode`/`UserCode`/`VerificationUrl`), so this matches the app's own design ([strings-utf16.txt:14866–14868](../../reverse-engineering/strings-utf16.txt), [strings-ascii.txt:23026–23065](../../reverse-engineering/strings-ascii.txt)).
- **What still needs login (not verified live, by design):** own profile/status fields, own likes & library, own playlists, personalized feed/radio, lyrics, full/lossless streams, like/playlist mutations.
- **Blockers:** none for an anonymous discovery + preview client. The only real product limitation is that **full playback and lyrics require the user to complete Device Flow login**; the token-success response, token lifetime/refresh, and authenticated endpoint responses could not be verified without completing login.

**Recommended shape:** ship **anonymous-first** — Home (generic `/feed` + chart), Search, Album/Artist/Public Playlist pages, 30 s previews — plus an optional **"Sign in with Yandex" Device Flow** that unlocks own likes/playlists, personalized feed, lyrics and full streams. Use bundled sanitized samples as **offline demo mode**. Do **not** implement telemetry, ads, AppMetrica, experiments, or playback reporting (section 10).

---

## 2. Test setup and evidence

| Item | Value |
|---|---|
| Base URL | `https://api.music.yandex.net` (all paths below are relative to it; no `/v1` prefix) |
| OAuth base | `https://oauth.yandex.ru` |
| Proxy | `http://127.0.0.1:10808` for all traffic (HTTP & HTTPS CONNECT); Python `urllib.request.ProxyHandler` |
| Client | `tools/api/probe.py` — stdlib only, no cookie jar, follows redirects |
| Headers used unless stated | `User-Agent: Yandex-Music-API`, `X-Yandex-Music-Client: YandexMusicAndroid/24023621`, `Accept: application/json` |
| Token | none. No `Authorization` header except three deliberately invalid OAuth tokens and one malformed `Bearer` control |
| Endpoint matrix | 63 recorded calls: **50×200**, 10×401, 2×400, 1×405; 200-latency min 156 / median 217 / max 3942 ms ([`endpoint_matrix.json`](samples/endpoint_matrix.json)) |
| Reference version | `yandex-music` 3.3.1, 2026-12-25 |
| Example IDs | track `18743864`, track `10994738`, album `9282967`, artist `640570`, public uid `103372440`, public playlist `103372440:2533` / uuid `ed.fa77498c-4011-0aa6-b953-966cd63a42d4`, station `genre:allrock` |

The probe runs in real time; small latency differences between sample files are normal. The catalogue IDs above were alive during the window; if they drift, pick new ones from `/search` (constants at the top of `probe.py`).

---

## 3. Transport, headers, envelopes

### 3.1 Headers — none are required

[`samples/headers_matrix.json`](samples/headers_matrix.json) is the evidence. On `/account/status` and `/search`:

| Sent headers | `/account/status` | `/search` | download-info |
|---|---|---|---|
| none at all | 200, only `{account, permissions}` | 200 | 200, same preview |
| `User-Agent` only | 200, no `advertisement` | 200 | 200, same preview |
| `X-Yandex-Music-Client: YandexMusicAndroid/24023621` only | 200 **+ `advertisement`** | 200 | 200, same preview |
| UA + Android client header | 200 + `advertisement` | 200 | 200, same preview |
| UA + `X-Yandex-Music-Client: YandexMusicDesktopAppWindows/5.95.0` | 200, **no** `advertisement` | — | — |
| browser UA (`Mozilla/5.0 …`) | 200 | — | — |

So:

- **No custom UA, no client header, no cookies, no CSRF token and no `Accept-Language` are needed** for the tested endpoints.
- Sending an Android `X-Yandex-Music-Client` value makes `/account/status` include an `advertisement` string (and may enable other client-specific payloads). A desktop value does not. This is harmless; a privacy-focused client can simply **ignore `advertisement`**, or omit the header.
- **Recommendation:** send `User-Agent: YandexMusicWPF/<version>` and optionally `X-Yandex-Music-Client: YandexMusicAndroid/24023621` for compatibility with the reference client; send **no** device-fingerprint or user-id headers. The desktop header is only needed for the signed `/get-file-info` call (its HMAC key is bound to that exact value).
- The server sets a `_yasc` cookie on `/account/status`; the probe used no cookie jar and everything worked. **Do not persist or replay Yandex cookies.**
- POST bodies are **`application/x-www-form-urlencoded`**. JSON bodies are rejected: `POST /tracks` with `Content-Type: application/json` → 400 validation. (Verified.)
- No gzip test was performed (urllib did not request compression). Streaming/downloads used `Accept-Encoding: identity`.

### 3.2 Base URL, latency, timeouts

Median latency via the local proxy is ~0.2 s for small calls and ~0.3–0.6 s for search/feed/detail. Measured from [`endpoint_matrix.json`](samples/endpoint_matrix.json):

| Call | Observed |
|---|---|
| `/account/status` | 156–220 ms, 528 B |
| `/search?type=all` | ~540 ms, 162 KB |
| `/search?type=track` | ~460 ms, 70 KB |
| `/feed` | ~465 ms, 234 KB |
| album / artist / playlist detail | ~175–400 ms, 13–57 KB |
| `/rotor/stations/list` | ~0.54–0.62 s, **2.37 MB**, 681 stations |
| `/users/{uid}/playlists/list` | **3.7–4.9 s**, **1.98 MB**, 1063 playlists, no paging |
| download-info chain → first audio bytes | ~0.19 s + 0.16 s XML + 0.36 s ranged GET ≈ **0.75 s** |

Use a per-call timeout of **20–45 s** (reference default 5 s is too tight for the heavy endpoints) and always allow cancellation. Cache the two heavy responses; never fetch `/users/{uid}/playlists/list` on startup.

### 3.3 Authorization header

- Format: **`Authorization: OAuth <access_token>`** (scheme is literally `OAuth`).
- A malformed `Authorization: Bearer invalid` is **ignored** — `/account/status` returned 200 anonymous-style. Always use the `OAuth` scheme.
- A syntactically valid but bad token (`Authorization: OAuth invalid-token-for-probe`) returns **401** on every endpoint tried (`/account/status`, `/feed`, `/account/settings`), with a different Spring-style body:
  ```json
  {"timestamp":"…","path":"/account/status","status":401,"error":"Unauthorized","message":null,"requestId":"…"}
  ```
  ([`error_shapes.json`](samples/error_shapes.json))
- **Never send an invalid/expired token "just in case":** `/feed` is 200 anonymous but 401 with a bad token. Only attach `Authorization` when a token exists; on 401 from a token-bearing request, clear/invalidate the token and drop to the anonymous path.

### 3.4 Response envelopes (inconsistent — account for both)

1. **Standard:** `{"invocationInfo": {"req-id": "...", "hostname": "...", "exec-duration-millis": ...}, "result": ...}`
2. **Error (standard):** `{"invocationInfo": {...}, "error": {"name": "...", "message": "..."}}` or `{"result": {"name": "...", "message": "...", "requestId": "...", "details": {}}, "invocationInfo": {...}}`
3. **Bare object, no envelope** (verified): `GET /artists/{id}/info` and `/artists/{id}/about-artist` → `{artist, likesCount, stats, trailer, covers, artistType}`; `GET /tracks/v2/tracks/{id}` → bare track object; some OAuth endpoints of course use their own JSON.
4. **Spring 401** on invalid OAuth token (above). `GET /collection/sync` (wrong method) → `{"invocationInfo":...,"error":{"name":"method-not-allowed","message":"GET is not allowed ([POST])"}}`.

Recommend a C# response wrapper that first tries `result`, and typed calls for the known bare endpoints; never assume `invocationInfo` exists.

### 3.5 IDs are inconsistent JSON types — normalize to string

Observed in samples:

| Field | JSON type |
|---|---|
| `search` track `id` | **number** (`18743864`) |
| `GET /tracks/{id}` track `id` | **string** (`"18743864"`) |
| track/album/artist refs in search/album | **number** (`album.id: 9282967`, `artist.id: 2385856`) |
| like refs `library.tracks[].id`, `.albumId` | **string** |
| playlist `uid`, `kind` | **number** |
| playlist `tracks[].track.id` | **string** |
| station id | object `{type, tag}` |

Use `System.Text.Json` with `JsonNumberHandling.AllowReadingFromString` plus tolerant converters (or map every id to `string` manually). IDs are also sometimes composite: `track id = "<trackId>:<albumId>"` exists in the reference; strip the album suffix for API paths when needed.

---

## 4. OAuth

### 4.1 Device Flow — [V] up to pending, [R] for token success

**Step 1 — request a device code** ([`oauth_device_code.json`](samples/oauth_device_code.json)):

```http
POST https://oauth.yandex.ru/device/code
Content-Type: application/x-www-form-urlencoded
Accept: application/json

client_id=<PUBLIC_ANDROID_CLIENT_ID>&device_id=<10 random alphanumeric>&device_name=YandexMusicWPF
```

- Public client id/secret pair: **same as the reference's Android Music client** (`23cabbbdc6cd418abb4b39c32c41195d`; secret redacted here — read both at runtime from `.tools/ref/yandex-music-api-main/yandex_music/_client/device_auth.py`; the same pair also appears in the original app strings at [strings-ascii.txt:53054](../../reverse-engineering/strings-ascii.txt)).
- `device_id`: reference generates 10 random `[A-Za-z0-9]` chars per request. **Do not use a hardware id / machine GUID.** A random per-install value is fine; it is sent only to OAuth, not to the Music API.
- `device_name`: human-readable, e.g. `YandexMusicWPF`.

Observed response (HTTP 200, ~300 ms, 145 bytes, `application/json`):

```json
{
  "device_code": "<32 chars — SECRET; never log>",
  "expires_in": 300,
  "interval": 5,
  "user_code": "<8 chars — show to the user>",
  "verification_url": "https://ya.ru/device"
}
```

- **`verification_url` is `https://ya.ru/device` today** (the old reference test fixture says `https://oauth.yandex.ru/authorize/device` — do not hardcode; use the response value). It redirects to Yandex Passport login with `retpath=https://oauth.yandex.ru/device`.
- UX: open `verification_url` in the default browser, show `user_code` (e.g. grouped) with a copy button, and say "waiting for confirmation…". Do not log either code.
- No `scope` parameter was sent; none is needed for this client.

**Step 2 — poll once per `interval` seconds** (POST only; the reference uses `POST /token`):

```http
POST https://oauth.yandex.ru/token
Content-Type: application/x-www-form-urlencoded

grant_type=device_code&code=<device_code>&client_id=<...>&client_secret=<...>
```

Observed while the user had not approved, after sleeping `interval=5` s:

```http
HTTP/1.1 400 Bad Request
Content-Type: application/json

{"error": "authorization_pending", "error_description": "User has not yet authorized your application"}
```

That is the **only** success-path state we reached. Continue polling until `expires_in` (300 s) elapses, honouring the server `interval` (5 s) and cancellation. Other error bodies observed with deliberately bad inputs:

| Input | Status | Body |
|---|---|---|
| missing `client_id` on `/device/code` | 400 | `{"error":"invalid_request","error_description":"client_id not in POST"}` |
| unknown client id | 400 | `{"error":"invalid_client","error_description":"Client not found"}` |
| bogus/expired code on `/token` | 400 | `{"error":"invalid_grant","error_description":"Code has expired"}` |

Standard OAuth device-flow values (`slow_down`, `expired_token`, `access_denied`) are likely; treat any non-`authorization_pending` error as terminal (reference does exactly this). We did not observe them.

**Step 3 — token success — [R], not verified.** Reference `OAuthToken` model/tests ([`yandex_music/device_auth/token.py`](../../.tools/ref/yandex-music-api-main/yandex_music/device_auth/token.py), `tests/test_oauth_token.py`) expect:

```json
{"access_token": "…", "refresh_token": "…optional…", "expires_in": 31536000, "token_type": "bearer"}
```

Only `access_token` is required by the model. The reference sets `Authorization: OAuth <access_token>` afterwards. **Token lifetime, scopes, refresh behaviour and whether the refresh token is returned were not verified.** No refresh implementation was found in the reference; plan to re-run Device Flow if the token expires/rejects. Do not assume refresh works.

**C# sequence (skeleton; credentials placeholders):**

```csharp
// HttpClient once: BaseAddress = new("https://api.music.yandex.net/");
// DefaultRequestHeaders: User-Agent, optional X-Yandex-Music-Client.
// In this workspace set handler.Proxy = new WebProxy("http://127.0.0.1:10808") (or rely on system proxy);
// direct network fails here. Do not disable TLS validation in production.

static async Task<DeviceCode> RequestCodeAsync(HttpClient http, string clientId, CancellationToken ct)
{
    using var form = new FormUrlEncodedContent(new Dictionary<string, string> {
        ["client_id"] = clientId,
        ["device_id"] = RandomAlnum(10),                 // random, not a hardware id
        ["device_name"] = "YandexMusicWPF"
    });
    using var r = await http.PostAsync("https://oauth.yandex.ru/device/code", form, ct);
    r.EnsureSuccessStatusCode();
    return (await r.Content.ReadFromJsonAsync<DeviceCode>(cancellationToken: ct))!;
}

// UI: open code.VerificationUrl in browser; show code.UserCode; then loop:
var deadline = DateTime.UtcNow.AddSeconds(code.ExpiresIn);
while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
{
    await Task.Delay(TimeSpan.FromSeconds(code.Interval), ct);
    using var form = new FormUrlEncodedContent(new Dictionary<string, string> {
        ["grant_type"] = "device_code", ["code"] = code.DeviceCode,
        ["client_id"] = clientId, ["client_secret"] = clientSecret
    });
    using var r = await http.PostAsync("https://oauth.yandex.ru/token", form, ct);
    var body = await r.Content.ReadAsStringAsync(ct);
    if (r.IsSuccessStatusCode)
    {
        var tok = JsonSerializer.Deserialize<OAuthToken>(body)!;  // access_token required
        SaveTokenDpapi(tok.AccessToken);                           // never log it
        return;
    }
    // 400 {"error":"authorization_pending"} -> keep waiting.
    // invalid_grant / expired_token / access_denied -> abort and show a friendly error.
    if (!body.Contains("\"authorization_pending\"")) throw new AuthFailedException(ParseOAuthError(body));
}
throw new TimeoutException("Device code expired");
```

**Original app overlap [V from strings]:** UTF-16 strings contain `device/code`, `device_code`, `user_code`, `verification_url`, `interval`, `expires_in`, and ASCII strings contain `TryAuthenticateByDeviceCode`, `AuthenticateAsyncWithDeviceCode`, `GetDeviceCodeForAuth`, `DeviceCodeResponse` with `DeviceCode/UserCode/VerificationUrl/IntervalSeconds/ExpiresInSeconds` ([strings-ascii.txt:23026–23065](../../reverse-engineering/strings-ascii.txt), [strings-ascii.txt:42836–42843](../../reverse-engineering/strings-ascii.txt)). The existing app already supports this flow; the replacement should use it.

### 4.2 Browser implicit token flow — fallback only, not verified end-to-end

Original app template (recovered from strings, [strings-utf16.txt:14842–14855](../../reverse-engineering/strings-utf16.txt), [strings-ascii.txt:36762](../../reverse-engineering/strings-ascii.txt)):

```
{oauth}/authorize?response_type=token&client_id={clientId}&redirect_uri={redirectUri}&force_confirm={forceConfirm}&language={language}
```

Probe of the bare URL `https://oauth.yandex.ru/authorize?response_type=token&client_id=<public client id>`:

- HTTP 200, redirected to `https://passport.yandex.ru/auth?retpath=…authorize…`, title `Log in`, 228 KB HTML, no `invalid_client` text.
- **Not verified beyond the login page.** The token would arrive in the URL **fragment** (`#access_token=…`) after a successful login; the exact registered `redirect_uri` used by the original app was not recovered. A WPF WebView2 fallback would need to intercept navigation and parse the fragment, and must not log the URL. This is more fragile and less privacy-transparent than Device Flow; **use Device Flow**. [`oauth_web_probe.json`](samples/oauth_web_probe.json)

### 4.3 Token paste — simplest emergency fallback

Let the user paste an OAuth token obtained elsewhere (e.g. the Python reference's Device Flow). Validate with `GET /account/status` using `Authorization: OAuth <token>` and require `result.account.uid` to exist; on 401 clear it. Same storage rules as above. Only `access_token` is needed. (Header format verified by invalid-token behaviour; valid-token acceptance not verified.)

### 4.4 Token storage / error handling (requirements)

- Store in **Windows DPAPI** (`ProtectedData`, CurrentUser) or Credential Manager; never in plaintext config, logs, crash dumps, analytics or sample files. Provide "Sign out" that deletes it.
- Never include the token in URLs; only the `Authorization` header. Don't forward it to stream hosts (`api.music.yandex.net`/`strm-*` URLs are fetched without auth).
- On 401 from a token-bearing call: clear token, retry that call anonymously **only if the endpoint supports anonymous**; otherwise show the sign-in prompt. (Both `/feed` and `/account/status` have different anonymous vs token behaviour; `/feed` with a bad token 401s, anonymous works.)
- Do not retry a bad token in a loop. Back off on 5xx.

---

## 5. Anonymous vs authenticated capability matrix

Everything in "Anonymous" was live-verified 200 unless marked otherwise. "Token" rows are auth-gated (401/400 observed anonymously) or private-by-design; success shapes are **[R]** unless noted.

| Area | Anonymous | With token |
|---|---|---|
| Account status / geo / subscription flags | ✅ `/account/status`, `/account/about` | ✅ adds `account.uid/login/…`, `plus` etc. **[R]** |
| Search / suggest / instant mixed | ✅ all | ✅ same |
| Home | ✅ **generic** `/feed`, chart, chart albums, genres, metatags | ✅ personalized `/feed`; `/feed/wizard/is-passed` |
| Album / artist / track metadata | ✅ | ✅ same |
| Public playlist (`uid:kind` or UUID) | ✅ | ✅ |
| Own playlists list/detail | ❌ (needs uid; public ones only) | ✅ via `/users/{uid}/playlists/list` + `/users/{uid}/playlists/{kind}`; mutations **[R]** |
| Likes read | ✅ public users' likes by uid | ✅ own likes (same endpoints with own uid) |
| Likes write / pins / queues / library sync | ❌ 401 | ✅ **[R]**, not probed |
| Radio catalogue: stations list/dashboard/station info | ✅ | ✅ same |
| Radio track generation | ❌ `/rotor/station/{id}/tracks` 400 "Cannot build either user id"; `/rotor/session/new` 401 | ✅ **[R]** (session flow) |
| Track stream | ⚠️ **30 s preview only** (mp3 128, `preview:true`) | ✅ full quality per entitlement; lossless via `/get-file-info` (subscription) **[R]** |
| Lyrics (`/tracks/{id}/lyrics`, signed) | ❌ 401 even with valid HMAC sign | ✅ **[R]** (returns a signed `downloadUrl`; fetch text separately) |
| `/get-file-info` (signed desktop) | ⚠️ 200 but only `quality:"preview"` mp3 128 | ✅ real quality **[R]** (lossless needs subscription) |
| Images / CDN | ✅ | ✅ |
| Telemetry / ads / experiments | (public endpoints exist — **never call**, §10) | same |

**"Authenticated" means here: the client has a valid token.** We did not observe any authenticated success response; do not treat the `[R]` rows as verified for implementation acceptance without a follow-up run (`YM_TOKEN=… python tools/api/probe.py scan`).

---

## 6. Endpoint reference

Paths relative to `https://api.music.yandex.net`. Query params are URL-encoded. "A" = anonymous, "T" = token. All numbers are from the scan in [`endpoint_matrix.json`](samples/endpoint_matrix.json); bytes/ms vary per call. Samples are linked.

### 6.1 Account & public config

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /account/status` | A / T | — | 200, ~528 B, ~170–190 ms | Anonymous: `result.account = {now, region:225, regionCode:"ru", serviceAvailable:true}`, `permissions = {until, values:["landing-play","feed-play","mix-play"], default:[…]}`, optional `advertisement`. **No `uid` => not logged in.** With token: account gains `uid/login/full_name/display_name/…`; `subscription`, `plus`, `default_email`, etc. **[R]** — see `Account`/`Status` models. Use `account.uid` to detect login & to build `/users/{uid}/…` paths. |
| `GET /account/about` | A | — | 200, 300 B | `{geoRegionIso:"ru", hasPlus:false, hasMusicSubscription:false, isChild:false, options:[], userSessionRegionIso:"ru", serviceAvailable:true}`. `account_status_variants.json`, `account_about_anon.json` |
| `GET /account/settings` | T | — | **401** `not-authenticated` | Own settings; skip unless needed. |
| `GET /account/experiments` | A | — | 200, ~31 KB | A/B experiment map. **Do not call** in the privacy-minimized client. |
| `GET /settings` | A | — | 200, 4.5 KB | Billing/product settings (`inAppProducts`, `webPaymentUrl`, …). Not needed. |
| `GET /permission-alerts` | A | — | 200, 139 B | `{"alerts":[]}`. Not needed. |
| `GET /rotor/account/status` | A | — | 200, 427 B | Radio-side status (`skipsPerHour`, `subscription`, `plus`). Optional; account/status covers login state. |

Examples: [`account_status_variants.json`](samples/account_status_variants.json), [`account_about_anon.json`](samples/account_about_anon.json).

### 6.2 Search

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /search` | A | `text`, `type` = `all`/`track`/`album`/`artist`/`playlist`/`podcast`/`user`, `page` (0-based); optional `nocorrect`, `playlist-in-best` | 200 | `type=all`: ~540 ms, 162 KB, keys `{misspellCorrected, nocorrect, searchRequestId, text, best, tracks, albums, artists, playlists, podcasts, podcast_episodes}`. `type=track`: ~70 KB, no `best`; top keys `{type,page,perPage,text,searchRequestId,tracks}`. `type=user` returned only meta (no user block) in the probe. |
| `GET /search/suggest` | A | `part` | 200, 1.5 KB | `{best, suggestions[]}`. Good for instant search box; debounce. |
| `GET /search/instant/mixed` | A | `text`, **repeatable `type`** (e.g. `type=track&type=album`), `page-size`; optional `page`, `filter`, `nocorrect`, `with-best-results`, `with-likes-count` | 200 | Note: **`type`**, not `types` (`types` → 400 missing required request parameter 'type'). Results are tagged unions `{type, track|album|artist|playlist|…}`; response `{searchRequestId,text,misspellCorrected,lastPage,perPage,results,filters,responseType}`. |

Shapes: blocks are `{total, perPage, order, results[]}` (except `best` = `{type, result}` and `podcast_episodes` same block). Search item examples (full objects) are in [`search_all_summary.json`](samples/search_all_summary.json); per-type top keys in [`search_by_type_summary.json`](samples/search_by_type_summary.json); mixed in [`search_instant_mixed_summary.json`](samples/search_instant_mixed_summary.json); suggest in [`search_suggest_summary.json`](samples/search_suggest_summary.json).

### 6.3 Home: feed, chart, genres

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /feed` | A / T | none | 200, ~465 ms, 233 KB | **Works anonymously** (generic content). `result = {canGetMoreEvents:false, pumpkin, isWizardPassed:false, generatedPlaylists:[], headlines:[{type:"notification", id:"notification-not-logged-in-pretty", message:"not-logged-in-pretty"}], today:"YYYY-MM-DD", days:[{day, events[], tracksToPlayWithAds[], tracksToPlay[]}]}`. In the probe there was one day, 4 events (`tracks` genre-top ×10 tracks, `albums` new-albums-of-favorite-genre ×8 albums, 2 `notification`s) and 27 `tracksToPlay` (full Track objects) + 27 `{type:"track", track}`. With token: personalized; `isWizardPassed` relevant. [`feed_summary.json`](samples/feed_summary.json) |
| `GET /landing3` | T | `blocks=…` (`personalplaylists, promotions, new-releases, new-playlists, mixes, chart, artists, albums, playlists, play_contexts`) | **400** anon: `validate: … [eitherUserId: Parameter with custom binder is not bound]` | Effectively auth-bound; do not depend on it anonymously. (Tried `user_id`/`userId`/`uid`/`eitherUserId`/header — all 400.) |
| `GET /landing3/chart` | A | none (optionally `/landing3/chart/{russia|world}`) | 200, ~455 ms, 307 KB | `result = {id,type,typeForFrom,title,chartDescription,menu,chart}`; `chart` is a full playlist: `tracks[100]` are chart entries `{id, track, timestamp, playCount, chart, recent}`; `menu.items[].url` = `russia`/`world`. Good anonymous "Charts" screen. [`landing3_chart_summary.json`](samples/landing3_chart_summary.json) |
| `GET /chart/albums` | A | — | 200, ~340 ms, 102 KB | `result = {chartType, typeForFrom, title, description, chartPositions:[{album, chartPosition}×88], backgroundImageUrl, …}`. [`chart_albums_summary.json`](samples/chart_albums_summary.json) |
| `GET /landing3/metatags` | A | — | 200, 13.6 KB | `{trees:[…]}`; genre/metatag tree. Optional; skip for MVP. |
| `GET /genres` | A | — | 200, ~336 ms, 214 KB | 36 genre objects `{id, weight, composerTop, title, fullTitle, titles, images, showInMenu}`; heavy — fetch lazily/cache. [`genres_summary.json`](samples/genres_summary.json) |
| `GET /feed/wizard/is-passed` | T | — | **401** `unauthorized: No blackbox user was found` | Wizard/onboarding; skip. |

**Home recommendation:** use `/feed` (generic or personalized) + `/landing3/chart` + `/chart/albums`; they are small enough and anonymous. Avoid `/landing3` and `/genres` full fetch on startup.

### 6.4 Tracks

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `POST /tracks` | A | form: `track-ids` (repeatable or comma-separated), `with-positions=true` | 200, ~175 ms | **Batch fetch** — the main way to turn likes refs / album/artist lists into full tracks. Returns a bare array. JSON body rejected (400); form-urlencoded required. [`tracks_batch_summary.json`](samples/tracks_batch_summary.json), [`likes_tracks_batch_fetch.json`](samples/likes_tracks_batch_fetch.json) |
| `GET /tracks?track-ids=a,b&with-positions=true` | A | same query | 200 | Also works; use URL-safe comma list. Useful when a GET is more convenient. |
| `GET /tracks/{id}` | A | — | 200, 2.7 KB | Returns **a list with one Track**. Track refs inside search are full tracks; no extra call needed for search/feed charts. [`track_get_summary.json`](samples/track_get_summary.json) |
| `GET /tracks/{id}/full-info` | A | — | 200, 22 KB | `{track, similarTracks, otherVersions, aliases, artists}`. Optional. |
| `GET /tracks/{id}/similar` | A | — | 200, 43 KB | `{track, similarTracks}`. Optional "related". |
| `GET /tracks/{id}/supplement` | A | — | 200, 1.9 KB | `{id, lyrics}`; legacy lyrics metadata. Not needed if using `/lyrics` with token. |
| `GET /tracks/{id}/download-info` | A (preview) / T (full) | — | 200, ~200 ms, 1.3 KB | See §6.10. Anonymous: one item `{codec:"mp3", gain:false, preview:true, downloadInfoUrl (signed, redacted), direct:false, bitrateInKbps:128}`. |
| `GET /availability/tracks?track-ids=…` | A | `track-ids` | 200, 185 B | `{availabilities:[{trackId, available}]}`. Optional gate before playback. |
| `GET /tracks/v2/tracks/{id}` | A | — | 200, 1.1 KB | Newer bare "playable" track model `{id, realId, title, playable, availableForOptions, …, album, cover, type, lyricsAvailability, …}`; not needed for MVP. |

Track fields (typical): `id, realId, title, version, major{id,name}, available, availableForPremiumUsers, availableFullWithoutPermission, availableForOptions[], disclaimers[], storageDir, durationMs, fileSize, r128{i,tp}, fade{…}, previewDurationMs, artists[], albums[], coverUri, ogImage, derivedColors, lyricsInfo{hasAvailableSyncLyrics, hasAvailableTextLyrics}, lyricsAvailable, type, rememberPosition, trackSharingFlag, trackSource, specialAudioResources[], regions[]` (variants omit some). **`previewDurationMs: 30000`** on the probe track. Always respect `available`/`availableForPremiumUsers` for UI state.

### 6.5 Albums

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /albums/{id}/with-tracks` | A | — | 200, ~175 ms, 13.6 KB | `result` = Album with `volumes: [[Track, …]]` (2D!), `pager {page, perPage, total}`, `artists[]`, `trackCount`, `coverUri`/`cover`. Embed `artists[]` so no extra artist call needed. [`album_with_tracks_summary.json`](samples/album_with_tracks_summary.json) |
| `POST /albums` | A | form: `album-ids` repeatable/comma | 200, 2.5 KB for 2 | Batch album fetch (e.g. from search/likes). |
| `GET /albums/{id}/related-content` | A | — | 200, 128 B (`result: []` in probe) | Optional; shape empty here. |
| `GET /albums/{id}/similar-entities` | ? | — | **400** anon validate `eitherUserId` | Needs auth binding; skip. |

### 6.6 Artists

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /artists/{id}/brief-info` | A | — | 200, ~390 ms, 57 KB | **Best artist-page call**: `{artist, albums[], alsoAlbums[], lastReleaseIds[], popularTracks[], similarArtists[], allCovers[], videos[], playlists[], …}`. `artist` includes `id,name,various,composer,cover,ogImage,genres,counts,links,ratings,likesCount,disclaimer…`. [`artist_brief_info_summary.json`](samples/artist_brief_info_summary.json) |
| `GET /artists/{id}/info` | A | — | 200, 587 B | **Bare object** `{artist:{id,name,cover}, likesCount, stats, trailer, covers, artistType}` (no result envelope). [`artist_info.json`](samples/artist_info.json) |
| `GET /artists/{id}/tracks` | A | `page`, `page-size` | 200, ~245 ms, 28 KB | `{pager:{page,perPage,total:120}, tracks[]}`; paginate. [`artist_tracks_summary.json`](samples/artist_tracks_summary.json) |
| `GET /artists/{id}/direct-albums` | A | `page`, `page-size` | 200, 12.9 KB | `{pager, albums[]}`. |
| `GET /artists/{id}/similar` | A | — | 200, 14 KB | `{artist, similarArtists}`. |
| `GET /artists/{id}/about-artist` | A | — | 200, 542 B | Bare `{artist, stats, covers, artistType}`. |
| `POST /artists` | A | form: `artist-ids` | 200 | Batch artist fetch. |
| `GET /artists/{id}/discography-albums` | A | `page`,`page-size` | 200, 179 B in probe | `{pager, albums}`; empty for this example artist. |

### 6.7 Playlists

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /users/{uid}/playlists/{kind}` | A for public, T for own/private | — | 200, 52–55 KB | Full playlist with `tracks[]`; entries `{id, originalIndex, timestamp, track, recent, originalShuffleIndex}`. `owner {uid,login,name,sex,verified}`, `playlistUuid`, `revision`, `snapshot`, `trackCount`, `cover`, `ogImage`, `tags`, `likesCount`, `pager`, `derivedColors`, … [`playlist_detail_summary.json`](samples/playlist_detail_summary.json) |
| `GET /playlist/{playlistUuid}` | A for public | — | 200, ~55 KB | Same shape as above by UUID (`ed.fa77498c-…` → "Test Drive 6", 9 tracks). Good for links/deep-links. |
| `GET /users/{uid}/playlists/list` | A for public / T own | — | 200, **1.98 MB / 1063 items / 3.7–4.9 s** | All playlists for a user, **no paging**. Works for public uid. Heavy: fetch lazily, cache; trim. First two entries in [`user_playlists_list_summary.json`](samples/user_playlists_list_summary.json). |
| `GET /users/{uid}/playlists?kinds=k1&kinds=k2` | A for public | `kinds` | 200, 2.5 KB for one | Batch playlist detail by kind; result list. |
| `POST /users/{uid}/playlists` | A for public? | form: `kinds` | 200 | Reference uses POST for a list of kinds; for own user with token. (Creating/renaming uses other paths, not probed.) |
| `GET /playlists?playlistIds=uid:kind` | A for public | `playlistIds` (comma-joined `uid:kind`) | 200, 1.7 KB | Shape **`result = {playlists:[…]}`**. |
| `POST /playlists/list` | A | form: `playlist-ids=uid:kind` (repeatable) | 200 | Shape **`result = [PlaylistShort,…]`** (list, not object). Reference `playlists_list`. |
| `GET /users/{uid}/playlists` (no kinds) | A | — | 400 validate `kinds` | Requires `kinds`. |

Playlist mutations (create/rename/change/visibility/delete/reorder, cover upload) exist in the reference (`/users/{uid}/playlists/create`, `/{kind}/name`, `/{kind}/change`, …) but we did not call them; only implement if required, all auth-gated.

### 6.8 Likes & library

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /users/{uid}/likes/tracks` | A public / T own | optional `if-modified-since-revision` | 200, ~220–460 ms | `result.library = {uid, revision, playlistUuid, tracks:[{id, albumId, timestamp}]}` — **only refs**; batch `/tracks` to get metadata. Public uid works anonymously; own needs token. [`likes_tracks_summary.json`](samples/likes_tracks_summary.json) |
| `GET /users/{uid}/likes/albums` | A public / T own | — | 200, ~1.2 s in probe, 2.2 KB | `[{id, timestamp}]` only; batch `/albums`. |
| `GET /users/{uid}/likes/artists` | A public / T own | — | 200, 16 KB | Full `Artist[]`. |
| `GET /users/{uid}/likes/playlists` | A public / T own | — | 200, 110 KB | `[{playlist, timestamp}]`; `playlist` is full-ish. |
| `POST /users/{uid}/likes/{tracks\|albums\|artists\|playlists}/add-multiple` | T | form: `{type}-ids` repeatable; for tracks returns `{revision}` | not probed (mutation) | **[R]**; remove via `/remove`. Do not auto-like anything. |
| `GET /library/all-ids` | T | — | **401** `ownerOtherwiseUserBindingError: User should be authenticated or ownerUid defined` | Own library; skip for MVP. |
| `GET /collection/sync` | T | — | **405** `GET is not allowed ([POST])` | POST-only sync; not probed. |
| `GET /pins` | T | — | 401 `passport uid is empty or zero` | Pinned items; skip. |
| `GET /queues` | T | — | 401 `unauthorized: authorization is required` | Playback queue sync; skip (privacy). |

**Own likes flow (recommended when signed in):** `GET /account/status` → `uid` → `GET /users/{uid}/likes/tracks` → collect ids → `POST /tracks` (form, repeated `track-ids`, `with-positions=true`) → render. Liked albums/artists/playlists via their endpoints.

### 6.9 Radio / Rotor

| Endpoint | Auth | Params | Observed | Notes |
|---|---|---|---|---|
| `GET /rotor/stations/list` | A | `language` (`ru`, `en`, `uz`, `uk`, `us`, `kk`, `hy`) | 200, **2.37 MB / 681 stations / ~0.6 s** | `StationResult[]`: `{station, settings, settings2, adParams, rupTitle, rupDescription}`. `station.id = {type, tag}`; route id = **`type:tag`** (e.g. `genre:pop`); `station.idForFrom` uses dashes (`genre-pop`) — do not use it as a route id. Cache + trim; optional UI list. [`rotor_stations_list_summary.json`](samples/rotor_stations_list_summary.json) |
| `GET /rotor/stations/dashboard` | A | — | 200, 13–14 KB | `{dashboardId, stations:[StationResult×4], pumpkin}`; recommended stations for anon (varied: micro-genre, query-2-vibe, genre…). [`rotor_dashboard_summary.json`](samples/rotor_dashboard_summary.json) |
| `GET /rotor/station/{type:tag}/info` | A | — | 200, 4.2 KB | List with `{station, settings, settings2, adParams, …}`. [`rotor_station_info_summary.json`](samples/rotor_station_info_summary.json) |
| `GET /rotor/station/{type:tag}/tracks` | T | — | **400** `validate: Cannot build either user id` | Track generation needs auth. |
| `GET /rotor/session/new?includeWaveModel=false` | T | `includeWaveModel` required | **401** `unauthorized: EitherUserId is null` (with param); missing param → 400 missing-query-parameter | Session-based radio is auth-only; not implemented for MVP. |
| Rotor feedback endpoints | T | — | not probed | **Never call** in privacy-minimized client (§10). |

**Radio verdict:** station *catalogue* is anonymous, but **playable radio tracks need a token and a session protocol** not verified here. Treat "Radio" as post-MVP (stretch) after token-based testing.

### 6.10 Streams, download-info, file-info, lyrics

#### Anonymous preview chain — [V] fully verified

1. `GET /tracks/{id}/download-info` → 200:
   ```json
   {"result":[{"codec":"mp3","gain":false,"preview":true,
     "downloadInfoUrl":"https://api.music.yandex.net/get-mp3/<signed…>",
     "direct":false,"bitrateInKbps":128}]}
   ```
   In every anonymous request we made (14 distinct tracks) it returned **one** item, `preview:true`, mp3 128 kbps ([`download_info.json`](samples/download_info.json), survey 12/12 in [`preview_survey.json`](samples/preview_survey.json)).
2. `GET <downloadInfoUrl>` (absolute, **no auth needed**, ~0.16 s) → 200, `application/xml`, 1193 B:
   ```xml
   <download-info><host>api.music.yandex.net</host><path>…redacted…</path><ts>…</ts><s>…</s></download-info>
   ```
3. Derive the direct URL (reference algorithm):
   ```text
   md5  = MD5("XGRlBW9FXlekgbPrRHuSiA" + path[1:] + s)      // hex, 32 chars
   url  = "https://" + host + "/get-mp3/" + md5 + "/" + ts + path
   ```
4. `GET url` with `Range: bytes=0-2047` (follow redirect) → **206 Partial Content**, `content-type: audio/mpeg`, `content-range: bytes 0-2047/481115`, 2048 body bytes, starts with `ID3` (`494433…`); redirects to `strm-mar-237.strm.yandex.net` / `strm-m9-168.strm.yandex.net` path `/music-v2/raw/…`. Total 481115 B at 128 kbps ≈ **30.07 s**, matching `previewDurationMs: 30000` (track duration 304070 ms). [`stream_direct_info.json`](samples/stream_direct_info.json) (signed URLs never saved).
5. Direct links are **tokenized and short-lived**; the reference docstring says they are valid for about one minute (not re-tested). **Do not log/persist them**; resolve at play time. Fetch them without the OAuth header (our probe does; the stream host never sees the token).

For WPF playback: `MediaElement`/LibVLC/NAudio can play the derived URL directly, or you can download with Range; handle redirects; the derived URL may be resolved at most ~1 min before use. Server returns `Content-Range`; for full playback use ranged GET or streaming. Duration for anon preview = 30 s (from `previewDurationMs`).

#### Signed desktop `/get-file-info` — anon = preview only [V]

```http
GET /get-file-info?ts=<unix>&trackId=18743864&quality=nq&codecs=flac,flac-mp4,aac-mp4,he-aac-mp4,aac,he-aac,mp3&transports=raw&sign=<hmac>
X-Yandex-Music-Client: YandexMusicDesktopAppWindows/5.95.0
```

- Signature (keys are public client constants defined in `yandex_music/utils/sign_request.py`; values omitted from this report): `HMAC-SHA256(key=DESKTOP_SIGN_KEY, f"{ts}{trackId}{quality}{''.join(codecs)}{transport}")`, base64 then drop the last char (`[:-1]`); see reference `utils/sign_request.py`.
- Anonymous 200 → `result.downloadInfo = {trackId, quality:"preview", codec:"mp3", bitrate:128, transport:"raw", gain:false, urls:[4 signed URLs], url:<signed>, realId}` ([`file_info_signed_anon_preview.json`](samples/file_info_signed_anon_preview.json)). With an invalid sign: 403 `track-download-info-error: not-allowed` (observed in an early probe).
- **[R]** With a token (and subscription for lossless) this returns the real requested quality; the desktop header must match the signing key. Not verified. For MVP full playback, `download-info` may be enough for non-lossless; test `get-file-info` only after token testing.

#### Lyrics — auth required [V auth requirement, R shape]

```http
GET /tracks/{id}/lyrics?format=TEXT&timeStamp=<unix>&sign=<hmac>
Authorization: OAuth <token>
```

- `sign = base64(HMAC-SHA256(DEFAULT_SIGN_KEY, f"{numericTrackId}{timestamp}"))`; `format` = `TEXT` or `LRC` (`DEFAULT_SIGN_KEY` is the public client constant in reference `utils/sign_request.py`; value omitted from this report).
- With a valid signature but **no token**: 401 `not-authenticated` ([`lyrics_anon_401.json`](samples/lyrics_anon_401.json)). Auth is mandatory.
- **[R]** 200 `result = {downloadUrl, lyricId, externalLyricId, writers[], major}`; fetch `downloadUrl` to get the text (per reference `TrackLyrics.fetch_lyrics`). `LRC` gives timestamps. Not verified.
- Simpler fallback: `GET /tracks/{id}/supplement` works anonymously and returns lyric metadata/legacy text, but it is marked deprecated in the reference; lyrics as a feature should be login-gated.

### 6.11 Images

`coverUri` and `cover.uri` are host-relative templates with `%%` placeholder:

```text
https://{coverUri.replace("%%", "200x200")}     // e.g. avatars.yandex.net/get-music-content/1880735/731fdff3.a.9282967-1/200x200
```

- Verified for track/album covers (`avatars.yandex.net/get-music-content/…/%%`), playlist covers (`get-music-user-playlist/…/%%?<version>`), artist covers (`get-music-content/…/%%`). `200x200`, `400x400`, `orig` all returned 200; `Content-Type` was `image/png` or `image/jpeg`; sizes roughly 8–62 KB (200), 19–261 KB (400), 0.27–2.28 MB (`orig`). 
- Artist objects carry `cover.uri`, `ogImage`; albums/tracks `coverUri` + `ogImage`; playlists `cover.uri` + `ogImage`. Use `200x200` for lists, `400x400` for detail/now-playing; cache on disk. `orig` is too large for lists.
- Playlist cover may include a `?version` query — replace only `%%` and keep the query.
- Note: `avatars.mds.yandex.net/get-yapic/...` appears in the app for user avatars (not probed; our sample had no user avatar URL).

---

## 7. Shape quick reference (trimmed; full objects in samples)

**Search all** ([`search_all_summary.json`](samples/search_all_summary.json)):

```json
{"result":{
  "misspellCorrected":false,"nocorrect":false,"text":"test","searchRequestId":"…",
  "best":{"type":"track","result":{ "id":18743864,"title":"Test & Recognise","artists":[…],"albums":[…],"coverUri":"avatars.yandex.net/…/%%","durationMs":304070,"previewDurationMs":30000, "available":true, "availableForPremiumUsers":true, "lyricsInfo":{"hasAvailableSyncLyrics":true,"hasAvailableTextLyrics":true}, "trackSource":"OWN", "regions":[…] }},
  "tracks":{"total":189021,"perPage":20,"order":0,"results":[…20…]},
  "albums":{"total":3377,"perPage":10,"order":3,"results":[…10…]},
  "artists":{"total":237,"perPage":10,"order":2,"results":[…10…]},
  "playlists":{"total":94,"perPage":4,"order":1,"results":[…4…]},
  "podcasts":{…},"podcast_episodes":{…}
}}
```

**Track** (key fields): `id, realId, title, version, major{id,name}, available, availableForPremiumUsers, availableFullWithoutPermission, availableForOptions[], disclaimers[], storageDir, durationMs, fileSize, r128{i,tp}, fade{…}, previewDurationMs, artists[{id,name,…,cover,genres,disclaimers}], albums[{id,title,type,metaType,version,year,releaseDate,coverUri,ogImage,genre,trackCount,…,artists,labels,available,…}], coverUri, ogImage, derivedColors, lyricsInfo{hasAvailableSyncLyrics,hasAvailableTextLyrics}, lyricsAvailable, type, rememberPosition, trackSharingFlag, trackSource, specialAudioResources[], regions[]`. `id` may be string or number (§3.5). See [`track_get_summary.json`](samples/track_get_summary.json).

**Album** (`/albums/{id}/with-tracks`): `{id,title,type,metaType,version,year,releaseDate,coverUri,cover{uri,color},ogImage,genre,metaTagId,trackCount,likesCount,recent,veryImportant,artists[],labels[],available,availableForPremiumUsers,availableForOptions[],…,volumes:[[Track,…]],pager:{page,perPage,total}}`. Note `volumes` is a **2-D array**; one or more volumes. [`album_with_tracks_summary.json`](samples/album_with_tracks_summary.json)

**Artist** (`brief-info`): `{artist:{id,name,various,composer,cover,ogImage,genres,counts,available,disclaimers,ratings,links,ticketsAvailable,likesCount,…}, albums[], alsoAlbums[], popularTracks[], similarArtists[], allCovers[], videos[], playlists[], lastReleaseIds[], …}`. [`artist_brief_info_summary.json`](samples/artist_brief_info_summary.json)

**Playlist** (`/users/{uid}/playlists/{kind}`): `{owner{uid,login,name,sex,verified}, playlistUuid, available, uid, kind, title, description, descriptionFormatted, revision, snapshot, trackCount, visibility, collective, created, modified, backgroundColor, textColor, image, isBanner, isPremiere, durationMs, cover{…}, ogImage, tracks:[{id,originalIndex,timestamp,track,recent,originalShuffleIndex}], tags[], likesCount, similarPlaylists[], lastOwnerPlaylists[], customWave, pager, hasTrailer, trailer, derivedColors}`. [`playlist_detail_summary.json`](samples/playlist_detail_summary.json)

**Likes tracks**: `result.library = {uid, revision, playlistUuid, tracks:[{id, albumId, timestamp}]}`; `likes/albums` → `[{id,timestamp}]`; `likes/artists` → `Artist[]`; `likes/playlists` → `[{playlist,timestamp}]`. [`likes_tracks_summary.json`](samples/likes_tracks_summary.json), [`likes_other_summary.json`](samples/likes_other_summary.json)

**Feed** ([`feed_summary.json`](samples/feed_summary.json)): see §6.3. Events are heterogeneous:
- `{id, type:"tracks", typeForFrom:"genre-top", title, tracks:[Track×10]}`
- `{id, type:"albums", typeForFrom:"new-albums-of-favorite-genre", title, albums:[Album×8], genre}`
- `{type:"notification", id:"notification-not-logged-in-pretty", message:"not-logged-in-pretty"}` (anon)
- `tracksToPlay`: `Track[]` (27 in probe); `tracksToPlayWithAds`: `[{type:"track", track}]`; `tracksToPlay` items omit some optional Track fields (e.g. `type`, `regions`); treat Track deserialization as optional-field tolerant.

**Rotor dashboard** ([`rotor_dashboard_summary.json`](samples/rotor_dashboard_summary.json)): `{dashboardId, stations:[{station:{id:{type,tag}, name, icon, mtsIcon, idForFrom, restrictions, restrictions2, fullImageUrl?}, settings{language,mood,energy,diversity}, settings2, adParams, explanation, rupTitle, rupDescription}], pumpkin}`. Station route id = `id.type + ":" + id.tag`.

**DownloadInfo** ([`download_info.json`](samples/download_info.json)): `{codec, gain, preview, downloadInfoUrl, direct, bitrateInKbps}`. Order in live JSON: `codec, gain, preview, downloadInfoUrl, direct, bitrateInKbps`.

**OAuth**: see §4. **Errors**: see §8 and [`error_shapes.json`](samples/error_shapes.json).

---

## 8. Errors, rate limiting, captcha, region

### 8.1 Observed error cases

| Case | Status | Body / name |
|---|---|---|
| Missing auth on auth-only endpoint | 401 | `{"invocationInfo":…,"error":{"name":"not-authenticated","message":""}}` |
| `/library/all-ids` anon | 401 | `{"error":{"name":"ownerOtherwiseUserBindingError","message":"User should be authenticated or ownerUid defined"}}` |
| `/pins` anon | 401 | `{"error":{"name":"passport uid is empty or zero","message":""}}` |
| `/queues` anon | 401 | `{"result":{"name":"unauthorized","message":"authorization is required",…}}` |
| `/rotor/station/{id}/tracks` anon | 400 | `{"error":{"name":"validate","message":"Cannot build either user id"}}` |
| `/rotor/session/new` anon | 401 | `{"result":{"name":"unauthorized","message":"EitherUserId is null"}}` |
| `/landing3` anon | 400 | `validate: … [eitherUserId: Parameter with custom binder is not bound]` |
| `/search/instant/mixed` without `type` | 400 | `{"result":{"name":"missing-query-parameter","message":"Required request parameter 'type' for method parameter type List is not present",…}}` |
| `/collection/sync` GET | 405 | `{"error":{"name":"method-not-allowed","message":"GET is not allowed ([POST])"}}` |
| Invalid `Authorization: OAuth …` | 401 | Spring shape: `{timestamp,path,status:401,error:"Unauthorized",message:null,requestId}` |
| `Authorization: Bearer …` | 200 | ignored → anonymous behaviour |
| `/get-file-info` bad signature (early probe) | 403 | `{"result":{"name":"track-download-info-error","message":"not-allowed",…}}` |
| OAuth missing/invalid client | 400 | `invalid_request` / `invalid_client` (plain OAuth JSON `{error,error_description}`) |
| OAuth pending | 400 | `{"error":"authorization_pending","error_description":"User has not yet authorized your application"}` |
| OAuth bogus/expired code | 400 | `{"error":"invalid_grant","error_description":"Code has expired"}` |

Handle `result.name` **and** `error.name` (both appear); don't assume an error is always in one place. 401 from a token-bearing call → token invalid; 401 on an auth-only endpoint → sign-in required; 400 with "Cannot build either user id"/`eitherUserId` → needs login (not malformed client).

### 8.2 Rate limiting / 429 / captcha — none observed

Recorded burst ([`rate_limit.json`](samples/rate_limit.json)):

| Burst | Result | Latency min/median/max |
|---|---|---|
| 20 × `/account/status` sequential, no sleep | **20/20 = 200** | 155 / 177 / 204 ms |
| 10 × `/search?type=track` sequential | **10/10 = 200** | 268 / 311.5 / 507 ms |
| 6 × `/tracks/18743864/download-info` sequential | **6/6 = 200** | 164 / 175.5 / 189 ms |

- **No HTTP 429, no CAPTCHA, no `Retry-After`/rate-limit headers** were seen in this modest burst (and none in the 63-call scan or the 12-track survey). Response headers observed are ordinary: `x-request-id`, `x-yandex-music-execution-duration`, `x-envoy-*`, `traceid`, `Report-To`, `Set-Cookie: _yasc=…`.
- This is **not a guarantee**. There may be limits at higher volume; original app strings mention `CAPTCHA_REQUIRED`, `captcha_sid`, `captcha_img`, `redirect_uri` in the Passport/social auth area (not encountered on the Music API here). Design: single-flight serial requests, small concurrency (≤2–3), exponential backoff on 429/5xx, honor `Retry-After` if present, and a manual "slow down" UX. Do not build a captcha solver.
- OAuth endpoints were called only a handful of times (4 `/device/code` requests including 2 invalid-client error checks, 2 pending `/token` polls, 1 bogus-code `/token` poll) and did not 429; do not poll faster than `interval` (5 s).

### 8.3 Region / country

- Proxy exit as seen by `https://ipinfo.io/json`: **FI / Helsinki** (`AS203003 Magna Capax Finland Oy`).
- Yandex reports **`region: 225`, `regionCode: "ru"`, `serviceAvailable: true`**; `/account/about`: `geoRegionIso: "ru"`, `userSessionRegionIso: "ru"`, `serviceAvailable: true`. No geo block was encountered on any endpoint.
- Catalogue items carry their own availability: track `available`, `availableForPremiumUsers`, `availableFullWithoutPermission`, `regions`; album `available`, `availableRegions`. **Respect these fields** in UI rather than hardcoding a region. `GET /availability/tracks?track-ids=…` can be used to re-check a batch before playback.
- Don't rely on region 225 being stable for all users; `account/about` and `account/status` give a cheap way to show "service unavailable in your region".

---

## 9. Images (summary)

See §6.11. `https://{coverUri.Replace("%%", "200x200")}` (HTTP 200 verified for 200, 400 and orig). Use 200×200 for grids, 400×400 for detail; disk-cache; don't fetch `orig`.

---

## 10. Privacy: endpoints that must NEVER be called

The original app embeds Yandex AppMetrica (`Yandex.Metrica`, `com.yandex.mobile.metrica.sdk`) and calls backend metrica/event endpoints; the replacement must not. **Do not embed AppMetrica or any analytics SDK.** The original app strings explicitly contain `account/app-metrica-events` and `account/mark-received-app-metrica-events` ([strings-utf16.txt:13941–13942](../../reverse-engineering/strings-utf16.txt)), `CheckForBackendMetricaInfo`, `YXAccountManager_MetricaEvents`, `MetricaApiKey` — none of this belongs in the new client.

### Never call (telemetry / ads / engagement / state tracking)

| Endpoint (from reference unless noted) | What it does | Rule |
|---|---|---|
| `POST /account/app-metrica-events`, `/account/mark-received-app-metrica-events` (app strings) | AppMetrica event upload / ack | **Never.** Not even on first run. |
| AppMetrica SDK endpoints (`Yandex.Metrica`) | Device/session/event telemetry | **Never embed/call.** |
| `POST /play-audio` | Reports each playback: track, album, playlist, seconds played, uid, timestamps | **Never.** Streaming does not require it. |
| `POST /plays` | Play-count event | **Never.** |
| `GET /after-track`, `POST /ads/save-ads` | Ad decision after track / ad events | **Never.** Skip ads entirely. |
| `POST /lyric-views` | Lyrics view telemetry | **Never.** |
| `POST /rotor/station/{station}/feedback` (radioStarted / trackStarted / trackFinished / skip) and `POST /rotor/station/{station}/stream` | Radio engagement feedback | **Never** for a non-radio client; if radio is ever added, keep feedback user-visible/opt-in. |
| `POST /rotor/session/{id}/feedback(s)`, `POST /rotor/sessions/feedbacks` | Session feedback upload | **Never** by default. |
| `POST /search/feedback`, `POST /search/suggestions/q2v/feedback` | Search result click/feedback telemetry | **Never.** |
| `POST /streams/progress/*` (sync, save-current, mark-finished, mark-unfinished, mark-album-finished, mark-album-unfinished) | Listening progress sync | **Never** unless the user explicitly enables cross-device resume; keep local progress local. |
| `GET/POST /music-history*` | Listening history (read/write) | **Avoid**; not needed for local playback; privacy-sensitive. |
| `POST /dynamic-pages/v*/trigger/polling\|shown\|action` | Dynamic-page engagement triggers/impressions | **Never.** |
| `POST /promo/feedback`, `POST /wheel/feedbacks`, `POST /words/cards/feedback` | Promo/gamification feedback | **Never.** |
| `POST /queues`, `/queues/{id}/update-position`, queue sync | Playback state sync | **Avoid**; local queue only. |
| `GET /account/experiments`, `/account/experiments/details` | A/B experiments (large; assigns/reads test buckets) | **Never** in the privacy-minimized client. |
| `GET /settings`, `/account/settings`, `/permission-alerts` | Billing/product settings and alerts | **Not needed**; skip unless a feature requires it. |
| `POST /users/{uid}/presaves*`, `/pins/*`, `promo/*`, `ugc/*`, `loader/upload-url` | Social/engagement/upload features | Not in scope; never auto-call. |

(Original app strings also show app-store purchase/phone registration/social endpoints under `passport.*`, `registrator.mobile.yandex.net`, `trust.yandex.ru`, etc. — out of scope; do not call.)

### Privacy-minimization rules for everything else

- Send the smallest header set: `Authorization` (only when signed in), `User-Agent`, `Accept`, optional `X-Yandex-Music-Client`. No cookies, no `X-Real-IP`, no hardware IDs, no fingerprinting. `device_id` is used only for OAuth Device Flow and should be random per install/attempt.
- Don't persist `req-id`, `searchRequestId`, `dashboardId`; treat as logs if needed.
- Don't report playback; don't sync progress; don't pre-fetch unrelated sections.
- Cache catalog details & images; keep local history local; make personalization opt-in via login.
- Redact tokens/codes/signed URLs from any diagnostics/logging you add. Do not enable HTTP body logging by default.
- Respect `available`/`availableForPremiumUsers`; never claim premium access.

---

## 11. Recommended WPF scope (realistic today)

### Tier A — ship first, works anonymously (no login, no token)

1. **Home / "Popular"**: generic `GET /feed` (events + tracksToPlay) + `GET /landing3/chart` (chart playlist) + `GET /chart/albums` (album chart) + `GET /genres` lazily. Fallback to bundled demo JSON when offline. Show "Sign in for personalized feed".
2. **Search**: `GET /search?text=…&type=…&page=…` (tabs: all/tracks/albums/artists/playlists), optional `GET /search/suggest` with debounce; use `/search/instant/mixed` only if a mixed view is wanted.
3. **Album page**: `GET /albums/{id}/with-tracks` → volumes/tracks; play via preview.
4. **Artist page**: `GET /artists/{id}/brief-info` (top tracks, albums, similar); "all tracks" via `/artists/{id}/tracks` paging; direct albums.
5. **Playlist page** (public): `/playlist/{uuid}` or `/users/{uid}/playlists/{kind}`; from search/feed/chart; render tracks & play previews.
6. **Now playing**: `GET /tracks/{id}/download-info` → direct URL; stream 30 s preview; show duration `previewDurationMs` and a clear "Preview · 0:30 — sign in for full tracks" badge. Cover `https://{coverUri 400x400}`. Queue built locally from current list (no `/queues`).
7. **Sign-in CTA** (no token): opens Device Flow dialog (Tier B). If the user declines, everything above still works.
8. **Demo/offline mode**: no public demo token exists or is needed — anonymous access itself is the demo tier. Bundle sanitized sample JSON (search/feed/chart/album/artist/playlist) as a fallback dataset; if the API is unreachable or blocked, render demo content with a "Demo" watermark; no audio (or a local silent/synthesized tone). Do not bundle copyrighted audio. (The sample JSON under `reverse-engineering/api/samples/` is suitable as seed data, though it contains a few public Russian titles; trim/replace if needed.)
9. **NO** call to any endpoint in §10. No analytics SDK.

### Tier B — optional "Sign in with Yandex" (Device Flow) unlocks:

1. **Account bar**: `GET /account/status` with token → `account.uid`, `login`, `display_name`, subscription/plus flags **[R]**. `uid` drives all `users/{uid}` paths.
2. **My likes**: `GET /users/{uid}/likes/tracks` → refs → `POST /tracks` batch. Add/remove likes via reference endpoints if desired (mutation, not probed); never auto-like.
3. **My playlists**: `GET /users/{uid}/playlists/list` (lazy; heavy) → `/users/{uid}/playlists/{kind}`; optional create/rename (not probed). For public playlists, anonymous route already works.
4. **Personalized feed**: same `GET /feed` with token → `generatedPlaylists`, events, recommendations; `isWizardPassed`; optional wizard screen.
5. **Full playback**: `GET /tracks/{id}/download-info` with token (full/entitled quality; verify) and/or signed `/get-file-info` (desktop header) for lossless/hq when subscribed **[R]**. Always fall back to 30 s preview when the token is missing/expired or track is not entitled.
6. **Lyrics**: signed `GET /tracks/{id}/lyrics` + fetch `downloadUrl` **[R]**; gate on token; `lyricsInfo.hasAvailableTextLyrics`/`hasAvailableSyncLyrics` from track metadata.
7. **Radio (stretch)**: `/rotor/stations/dashboard` + station info are anonymous, but generation needs `/rotor/session/new` and session feedback; this is a separate protocol and **not verified**; defer until token testing. A simple "station list not playable yet" is acceptable for v1.

### Tier C — out of scope / never

- Playback reporting, analytics, ads, A/B experiments, dynamic pages/promos, stream-progress sync, queue sync, social features, app-store/phone registration, Yandex Passport login-in-WebView, VK OAuth. Do not ship any of §10.

### Fallback ladder

1. **Valid token** → Tier B.
2. **No token / user declined** → Tier A anonymous; preview badge; sign-in CTA.
3. **Token invalid/expired (401 OAuth header)** → clear token, drop to Tier A; show "Session expired — sign in again." Do not retry with bad token.
4. **API unreachable / blocked** → bundled demo samples (clearly marked); cache last successful public content; show retry.
5. **Optional token paste** (Settings → "Use an existing token") → validate via `/account/status` (must contain `account.uid`); DPAPI-store; same Tier B.
6. **WebView implicit** — last-resort only; unverified redirect URI; avoid shipping first.

### Minimal request set (to minimize data sent & latency)

- Startup signed-out: `GET /account/status` (login/geo) → `GET /feed` → (if home chart shown) `GET /landing3/chart`; images only for visible covers; nothing else.
- On search: `GET /search` (per tab, on submit; suggest only if typing).
- On detail: exactly one primary call (`album/with-tracks` | `artist/brief-info` + `/tracks` page | `playlist`).
- On play: `GET /tracks/{id}/download-info` → XML → direct URL → ranged GET; optional `/availability/tracks` if availability uncertain.
- On login: `GET /account/status` → likes/playlists endpoints only when those views open.
- Never prefetch: station list, genres, user playlists list, experiments, settings, full feed on every navigation. Cache and paginate.

---

## 12. C# implementation notes (beyond auth)

- **Proxy:** In this environment only `http://127.0.0.1:10808` works (urllib verified; direct connections fail here). Configure `HttpClientHandler.Proxy`/`UseProxy` or rely on the system proxy, and verify C# `HttpClient` TLS/proxy behaviour in the actual WPF app before shipping. Do **not** disable certificate validation in production.
- **Deserialization:** `System.Text.Json` + `JsonNumberHandling.AllowReadingFromString`; map ids to string; optional fields (`version`, `regions`, `type`, `regions`, nested `lyricsInfo`, etc.) tolerant; `result` may be missing on bare endpoints; error shape varies; use `JsonSerializerOptions.PropertyNameCaseInsensitive = true`.
- **Batch request encoding:** form-urlencoded, not JSON:
  ```csharp
  var form = new List<KeyValuePair<string,string>>();
  foreach (var id in ids) form.Add(new("track-ids", id));   // repeated is accepted
  form.Add(new("with-positions", "true"));
  var req = new HttpRequestMessage(HttpMethod.Post, "tracks") { Content = new FormUrlEncodedContent(form) };
  ```
  Comma-joined single field also works; JSON body → 400.
- **Date/time:** `releaseDate` appears as `"YYYY-MM-DD"`; timestamps are ISO strings with offsets; `account.now` is ISO with `+03:00`. Parse with `DateTimeOffset`.
- **Paging:** `pager {page, perPage, total}` for artist tracks (and album); search uses `page`/`perPage`/`total`. `/users/{uid}/playlists/list` is unpaged; don't page it.
- **Image caching:** download 200×200/400×400 to `%LocalAppData%`; but consider privacy (cached covers reveal listening); offer "clear cache".
- **Preview vs full:** derive playable URL from the chosen download-info item; anon has only preview. If you see `preview:true`, label the UI accordingly. If you need full quality, expect `download-info` items with multiple bitrates/token; verify with a real account.
- **No token in stream requests; no token in logs.** Set `Authorization` on API calls only.
- **Cancellation/backoff:** 20–45 s timeout, cancel on navigation; on 429/5xx exponential backoff with jitter; cap retries.
- **Threading:** `HttpClient` singleton; never block UI thread; device-flow polling off the UI thread with cancellation; use `Task.Delay`.
- **Storage:** DPAPI (`ProtectedData.Protect(..., CurrentUser)`) for token; store non-sensitive UI state separately; never persist `downloadInfoUrl`/direct URLs.

---

## 13. Verification ledger & limits

**Verified live (anonymous):**
- Transport, headers matrix, envelope shapes, id-type inconsistencies.
- All 48 anonymous endpoint 200 rows in [`endpoint_matrix.json`](samples/endpoint_matrix.json) (plus signed `/get-file-info` and the malformed-Bearer control = 50 HTTP-200 rows total): account/status, about, experiments, settings, permission-alerts, rotor account status; search all/suggest/instant mixed and all types; feed; landing3/chart, metatags, chart/albums, genres; album with-tracks; artist brief-info/info/tracks/direct-albums; track get/full-info/similar/supplement; track download-info; availability; batch tracks/albums/artists; public playlist detail/list/by-UUID/batch; public likes all four; rotor stations list/dashboard/station info.
- Auth-gated behaviour (401/400/405) for settings, wizard, landing3, library/all-ids, pins, queues, collection.sync GET, rotor station tracks/session, lyrics.
- Stream chain end-to-end (download-info → XML → md5 → direct → 206 audio) and 14/14 anonymous previews.
- Signed `/get-file-info` anon returns preview; invalid sign 403.
- OAuth device/code (fields, values), pending poll exact error, error cases (missing/invalid client, bad code), implicit authorize URL redirect to Passport login, device verification URL redirect.
- Rate burst (36 requests) no 429/captcha; geo comparison.
- Image template at 200/400/orig.

**From reference only [R] (not verified live):** OAuth success response fields & token lifetime/refresh; authenticated `account/status` fields; personalized feed; own likes/playlists/library responses; lyrics shape & fetch; lossless/hq `/get-file-info`; like/playlist mutations; radio session generation; `collection/sync` POST; library. Treat these as design assumptions until verified with a *test* account (`YM_TOKEN=… python tools/api/probe.py scan`, then targeted `get` calls).

**Not verified at all:** valid token acceptance (we never obtained one); OAuth scopes; token refresh; API behaviour at high volume / sustained rate; CAPTCHA; HTTP/2 or gzip; user avatar (`get-yapic`) URLs; app-store/Passport/social flows; Windows-specific TLS/proxy in C# (separate test); long-term ID stability; behaviour in non-RU regions; whether `download-info` direct links really expire after ~1 minute (reference claim).

**Limits of this report:** single IP/proxy (FI exit, Yandex region RU), single probe window (~14 minutes), anonymous only; Russian locale default for content; example IDs are public catalogue items. The API is unofficial/reverse-engineered from the reference client; it can change without notice.

---

## 14. Artifacts index

| File | Contents |
|---|---|
| [`tools/api/probe.py`](../../tools/api/probe.py) | Reusable read-only probe: `status`, `headers`, `scan`, `samples`, `stream`, `preview-survey`, `rate`, `device-code`, `poll`, `oauth-url`, `get` |
| [`tools/api/README.md`](../../tools/api/README.md) | Usage, safety rules, proxy setup, sample regeneration |
| [`samples/endpoint_matrix.json`](samples/endpoint_matrix.json) | 63 calls: method, path, status, ms, bytes, params (sanitized), error, note |
| [`samples/headers_matrix.json`](samples/headers_matrix.json) | Header sensitivity for account/search/download-info + conclusion |
| [`samples/account_status_variants.json`](samples/account_status_variants.json), [`account_about_anon.json`](samples/account_about_anon.json) | Anonymous account/status (with/without Android header) & about |
| [`samples/search_all_summary.json`](samples/search_all_summary.json), [`search_by_type_summary.json`](samples/search_by_type_summary.json), [`search_suggest_summary.json`](samples/search_suggest_summary.json), [`search_instant_mixed_summary.json`](samples/search_instant_mixed_summary.json) | Search shapes |
| [`samples/feed_summary.json`](samples/feed_summary.json), [`landing3_chart_summary.json`](samples/landing3_chart_summary.json), [`chart_albums_summary.json`](samples/chart_albums_summary.json), [`genres_summary.json`](samples/genres_summary.json) | Home/category shapes |
| [`samples/track_get_summary.json`](samples/track_get_summary.json), [`tracks_batch_summary.json`](samples/tracks_batch_summary.json), [`album_with_tracks_summary.json`](samples/album_with_tracks_summary.json), [`artist_brief_info_summary.json`](samples/artist_brief_info_summary.json), [`artist_info.json`](samples/artist_info.json), [`artist_tracks_summary.json`](samples/artist_tracks_summary.json) | Catalogue entity shapes |
| [`samples/playlist_detail_summary.json`](samples/playlist_detail_summary.json), [`user_playlists_list_summary.json`](samples/user_playlists_list_summary.json), [`playlists_batch_summary.json`](samples/playlists_batch_summary.json), [`likes_tracks_summary.json`](samples/likes_tracks_summary.json), [`likes_tracks_batch_fetch.json`](samples/likes_tracks_batch_fetch.json), [`likes_other_summary.json`](samples/likes_other_summary.json) | Playlists & likes shapes |
| [`samples/rotor_dashboard_summary.json`](samples/rotor_dashboard_summary.json), [`rotor_stations_list_summary.json`](samples/rotor_stations_list_summary.json), [`rotor_station_info_summary.json`](samples/rotor_station_info_summary.json) | Radio catalogue shapes |
| [`samples/download_info.json`](samples/download_info.json), [`stream_direct_info.json`](samples/stream_direct_info.json), [`preview_survey.json`](samples/preview_survey.json), [`file_info_signed_anon_preview.json`](samples/file_info_signed_anon_preview.json), [`lyrics_anon_401.json`](samples/lyrics_anon_401.json) | Stream/preview/lyrics evidence |
| [`samples/oauth_device_code.json`](samples/oauth_device_code.json), [`oauth_web_probe.json`](samples/oauth_web_probe.json) | Device-flow metadata (codes redacted) & implicit URL probe |
| [`samples/error_shapes.json`](samples/error_shapes.json), [`rate_limit.json`](samples/rate_limit.json) | Error envelopes; burst/geo evidence |

**Evidence from the original app (read-only, not produced by this probe):**
- Device Flow symbols: [strings-ascii.txt:23026–23065](../../reverse-engineering/strings-ascii.txt), [strings-ascii.txt:42836–42843](../../reverse-engineering/strings-ascii.txt), [strings-utf16.txt:14866–14868](../../reverse-engineering/strings-utf16.txt)
- Implicit OAuth template + WebView flow: [strings-utf16.txt:14842–14855](../../reverse-engineering/strings-utf16.txt), [strings-utf16.txt:18838](../../reverse-engineering/strings-utf16.txt) (`authorize?response_type=token&client_id=`), [strings-ascii.txt:36762](../../reverse-engineering/strings-ascii.txt)
- AppMetrica backend events: [strings-utf16.txt:13941–13942](../../reverse-engineering/strings-utf16.txt); AppMetrica SDK: [strings-utf16.txt:6152–6157](../../reverse-engineering/strings-utf16.txt), [strings-utf16.txt:7489–7491](../../reverse-engineering/strings-utf16.txt)
- Playback/feedback symbols: `play-audio` [strings-utf16.txt:9549](../../reverse-engineering/strings-utf16.txt), `/feedback` [strings-utf16.txt:9533](../../reverse-engineering/strings-utf16.txt); OAuth client id/secret [strings-ascii.txt:53054](../../reverse-engineering/strings-ascii.txt)

---

## 15. Reference mapping (where the paths came from)

The reference checkout `.tools/ref/yandex-music-api-main/yandex_music/` was used to accelerate path/parameter discovery; live status and shapes above are from our probes.

| Area | Reference file(s) |
|---|---|
| Base URL, headers, error mapping | `client.py`, `utils/request_base.py` |
| OAuth Device Flow (client id/secret, endpoints, polling) | `_client/device_auth.py`, `device_auth/device_code.py`, `device_auth/token.py`, `tests/test_device_auth.py` |
| Account/status models | `_client/account.py`, `account/status.py`, `account/account.py`, `account/permissions.py` |
| Search | `_client/search.py`, `search.py` |
| Feed/landing/chart/genres | `_client/landing.py`, `feed/`, `landing/`, `chart*` |
| Tracks / batches / lyrics / file-info | `_client/tracks.py`, `_client/_batch.py`, `utils/sign_request.py`, `track/track_lyrics.py`, `file_info.py` |
| Albums / artists | `_client/albums.py`, `_client/artists.py` |
| Playlists / likes | `_client/playlists.py`, `_client/likes.py`, `playlist/`, `like.py` |
| Rotor | `_client/radio.py`, `_client/rotor_sessions.py`, `rotor/` |
| Download info & direct link | `download_info.py` (`SIGN_SALT`, `__build_direct_link`) |
| Images | `cover.py` (`get_url`: `https://{uri.replace("%%", size)}`) |
| Telemetry / endpoints to avoid | `_client/tracks.py` (`play_audio`, `after_track`, `plays`, `lyric_views`), `_client/ads.py`, `_client/radio.py` (feedback), `_client/rotor_sessions.py` (feedbacks), `_client/search.py` (feedback), `_client/streams_progress.py`, `_client/dynamic_pages.py`, `_client/music_history.py`, `_client/promo.py`, `_client/wheel.py`, `_client/words.py` |

---

*Prepared by api-probe for the Yandex Music WPF reconstruction team. All live evidence is anonymous and sanitized; no user account, token, or secret is included.*
