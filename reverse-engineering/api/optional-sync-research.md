# Optional sync & recommendations — API research

**Research date:** 2026-12-27, ~16:10–16:20 YEKT (11:10–11:20 UTC) · **Mode:** anonymous probes only; no token, no account, no mutation sent
**Network:** Python 3.14 `urllib` via local proxy `http://127.0.0.1:10808` (same setup as `api-contract.md`)
**Primary reference:** MarshalX/yandex-music-api **v3.3.1** (2026-12-25) at `.tools/ref/yandex-music-api-main` — `_client/likes.py`, `_client/playlists.py`, `_client/landing.py`, `_client/radio.py`, `_client/rotor_sessions.py`, `_client/wave.py`, `_client/tracks.py`, `_client/artists.py`, `_client/albums.py`, `_client/library.py`, `utils/difference.py`; generated OpenAPI at `docs/source/_extra/api/openapi.json`
**Companion to:** [`api-contract.md`](api-contract.md) — transport, OAuth, anonymous matrix, env, and privacy rules remain as documented there.
**Scope:** read-only research. No source, tests, settings, or `%LocalAppData%\YandexMusicWpf` touched; only this file was written. No tokens/account data printed.

> **Legend**
> **[V]** = live-verified in this session, anonymous only (HTTP status + response shape observed). **[V*]** = already live-verified in [`api-contract.md`](api-contract.md), not repeated here. **[R]** = inferred from reference v3.3.1 source/OpenAPI/tests, not verified live. **[C]** = cross-source third-party evidence (BeyGram issue #1287 / official-APK analysis / yamusic-rs), not independently verified and not primary. **[U]** = unknown/unverified; must be tested with a test account before claiming success.
>
> **Read this first:** all authenticated success responses and **every mutation** are **[U]** live here (no token, no writes). The endpoints below are exact as the reference client sends them, but a valid-token test run is still required before enabling writes.

---

## 0. TL;DR — actionable findings

1. **Likes sync is inexpensive and realistic.** Read via `GET /users/{uid}/likes/tracks`; for tracks the server supports conditional polling: `?if-modified-since-revision=<last>` returns `{"result":"no-updates"}` (138 B) when the revision is current, otherwise the **full** `result.library` snapshot (`uid`, `revision`, `playlistUuid`, `tracks[{id, albumId, timestamp}]`). Live-verified on a public account for revisions above, equal to, and below the current one. **[V]**
2. **Mutations are form-encoded POSTs**, not JSON: `POST /users/{uid}/likes/{tracks|albums|artists|playlists}/{add-multiple|remove}` with form fields `track-ids` / `album-ids` / `artist-ids` / `playlist-ids`. Track likes return `result.revision`; the other three return `result:"ok"` / 2xx. **[R]** + **[V only for auth-gated status, not success]**
3. **Playlist writes are revision-sensitive.** Read fresh `GET /users/{uid}/playlists/{kind}` → `revision` + ordered `tracks[]`; then `POST .../{kind}/change` with form `kind`, `revision`, and `diff` = JSON-stringified array of `{op:"insert",at,tracks:[{id,albumId}]}` / `{op:"delete",from,to}`. **[R]** A newer official-app route is `POST .../{kind}/change-relative?revision=<rev>` with form `diff` only; stale revision returns **412** there. **[C]** Treat 412 (and any conflict status) as "re-read + recompute indices", never blind retry.
4. **Own playlists list** is `GET /users/{uid}/playlists/list` (large, unpaged: 1.98 MB / 1063 items / 3.7–4.9 s for a public sample). Cheaper discovery: `GET /users/{uid}/playlists/list/kinds` (live: 1053 numeric kinds, 5.4 KB, 0.9 s) then `GET /users/{uid}/playlists?kinds=…` or individual details. **[V/V*/R]**
5. **Personalization with a token:** same `GET /feed` with `Authorization: OAuth <token>` (primary; nothing extra needed per reference), `GET /landing3?blocks=personalplaylists` (anonymous 400 `eitherUserId`; token required), `GET /rotor/stations/dashboard` (already allowed), `GET /rotor/wave/settings` (live 200 anon), `/rotor/wave/last` (401 anon), `/personal/top/artists/month` (401 anon). Actual My Wave track generation is **not a GET**: `POST /rotor/session/new` JSON `{"seeds":["user:onyourwave"]}` → `radioSessionId`/`batchId`/`sequence`, then `POST /rotor/session/{id}/tracks` JSON `{"queue":[…]}`, plus session feedback events for skips/finishes. **[V anon gates; R shapes]**
6. **Content-based "more like this" already works anonymously:** `GET /tracks/{id}/similar` (`{track, similarTracks}`), `GET /artists/{id}/similar` (`{artist, similarArtists}`), `GET /artists/{id}/blocks/similar-artists` (`{items:[…]}`). *Similar-entities* endpoints (`/albums/{id}/similar-entities`, `/tracks/{id}/similar-entities`) are 400 `eitherUserId` anonymously → token needed. **[V]**
7. **No `/recommendations` root endpoint exists** in the 292 paths of the reference OpenAPI. The recommendation surface is `/feed`, `/landing3`, `/rotor/*`, `/personal/top/artists/month`, and `/users/{uid}/playlists/{kind}/recommendations`. **[R]**
8. **Headers/auth verdict:** `Authorization: OAuth <token>` is the only auth credential in the reference; no cookies, no CSRF token, no anti-forgery header. The reference sends `X-Yandex-Music-Client: YandexMusicAndroid/24023621` on every call; it is **recommended** for mutations/writes. Live tests show it is **not** required for anonymous GETs. Whether mutations succeed with token alone (no client header) is **unverified [U]**.
9. **WPF blockers found (not changed):** `EndpointPolicy` currently denies every mutation, `/users/{uid}/playlists/list`, `/landing3`, `/tracks/{id}/similar`, `/artists/{id}/similar`, `/artists/{id}/blocks/similar-artists`, `/rotor/wave/*`, `/collection/sync`; `PrivacyHandler` strips `X-Yandex-Music-Client` (allowlist = only UA/Accept/Authorization); `SendApiAsync` retries 401 anonymously (wrong for mutations); existing `GetLikedTracksAsync` would return an empty list on `"no-updates"` if a revision parameter is added. Details in §6.
10. **Playback reporting is NOT needed** for likes/playlists sync or for reading personalized `/feed`/`/landing3`. It only feeds future recommendations. Keep `/play-audio`, `/plays`, `/music-history`, legacy rotor feedback blocked by default; if ever added, make it an explicit separate opt-in (and `/plays` has additional unresolved header/query-name requirements **[C]**). My Wave feedback is different: the session protocol uses it to steer/skip; treat the whole My Wave session as opt-in.

**Recommended minimal safe subset:** pulls as listed above + likes add/remove (tracks) + playlist create/rename/visibility/delete/change-tracks. Defer `/collection/sync`, `/plays`, `/play-audio`, `/infinite-feed`, `/personal/top/artists/month`, legacy radio feedback, uploads, covers. Run a two-stage test-account verification before enabling writes.

---

## 1. Transport, auth, headers (specific to cloud features)

| Item | Finding | Evidence |
|---|---|---|
| Base URL | `https://api.music.yandex.net`, paths have no `/v1` | same as contract |
| Auth | `Authorization: OAuth <access_token>` (scheme literally `OAuth`). Refresh/expiry behaviour as in contract. | [V*]/[R] |
| CSRF | **None found.** Reference uses no CSRF token, no custom anti-forgery header, no cookie jar. Forms are plain `application/x-www-form-urlencoded`. | [R] |
| Cookies | Not used by reference; probes use none. Do not add a cookie container. | [R]/[V*] |
| Client header | Reference `HEADERS` = `{'X-Yandex-Music-Client': 'YandexMusicAndroid/24023621'}` sent on every request, plus `User-Agent: Yandex-Music-API` and `Authorization` when token set. | [R] `utils/request_base.py:23–26` |
| Is client header enforced? | **Anonymous GETs work without it** (earlier header matrix). Live anonymous gates in this session also behaved identically with/without it (e.g. `POST /rotor/session/new` with and without header → 401 `EitherUserId is null`). OpenAPI marks `X-Yandex-Music-Client` and `Accept-Language` as `required: true` on endpoints, but that reflects the reference client's defaults, not observed server enforcement. | [V]/[V*], [R] |
| Do mutations need it? | Reference sends only token + default client header. No other special header is added in likes/playlists methods. **Token alone is therefore expected to suffice at the auth layer**, but authenticated mutation success with/without the header is **[U]**. Send `X-Yandex-Music-Client: YandexMusicAndroid/24023621` for parity; it costs nothing and matches the client whose paths we copy. | [R]/[U] |
| Accept-Language | Optional; reference can set it, none of the anonymous probes required it. `Accept-Language: ru` is a reasonable default for stable Russian titles. | [R]/[V*] |
| JSON vs form | Likes, playlist create/name/description/visibility/delete/change/change-position/cover-clear → **form-urlencoded**. Rotor session/new+tracks, rotor feedback, collection/sync, `/plays` → **JSON** (`Content-Type: application/json`). Playlist cover upload → multipart. Sending JSON to a form endpoint is rejected (contract: `POST /tracks` JSON → 400). | [R], [V*] for `/tracks` |
| OpenAPI auth caveat | The generated OpenAPI declares global `security: [{"OAuth": []}]` on all 292 paths; public endpoints are still callable anonymously. Use live results, not OpenAPI `security`, to classify. | [R]/[V*] |
| Third-party header notes | Official Android build (24026501) sends more headers (`X-Yandex-Music-Device`, `X-Yandex-Music-Client-Now`, `X-Request-Id`, `Accept-Language`, versioned client). `landing` block composition can differ by client version; `/plays` header/param name conflicts are documented (`client-now` vs `clientNow`). Not needed for reference-style likes/playlists; do not copy device fingerprint headers into the WPF client. | [C] |

**Recommendation for this WPF client:** keep the current minimal header set for GETs; add a narrowly-scoped `X-Yandex-Music-Client` on API requests only if/when mutations or `/landing3` are implemented (the privacy handler currently strips it — see §6). Never attach an expired/invalid token to endpoints known to work anonymously (`/feed`, `/account/status`): a bad token makes `/feed` 401, whereas anonymous gets generic content [V*].

### Anonymous vs auth gates observed/known for these endpoints

| Endpoint | Anonymous | Token | Evidence |
|---|---|---|---|
| `GET /feed` | 200 generic | personalized **[R]** | [V*]/[R] |
| `GET /landing3?blocks=…` | **400** `validate: … [eitherUserId …]` (also with repeated `blocks`) | 200 **[R]** | [V] |
| `GET /landing3/chart` | 200 | 200 same | [V*] |
| `GET /tracks/{id}/similar`, `/artists/{id}/similar`, `/artists/{id}/blocks/similar-artists` | **200** | 200 same | [V] |
| `GET /albums/{id}/similar-entities`, `/tracks/{id}/similar-entities` | **400** `eitherUserId` | 200 **[R]** | [V] |
| `GET /personal/top/artists/month` | **401** | 200 **[R]** | [V] |
| `GET /rotor/wave/settings` | **200** (defaultStation + contexts + settings restrictions) | 200 (personal contexts) **[R]** | [V] |
| `GET /rotor/wave/last` | **401** `unauthorized: User id is null` | 200 **[R]** | [V] |
| `GET /rotor/stations/dashboard` | 200 (generic) | likely personalized **[R]** | [V*] |
| `GET /rotor/station/{station}/tracks` | **400** `validate: Cannot build either user id` | 200 **[R]** | [V] |
| `POST /rotor/session/new` | **401** `unauthorized: EitherUserId is null` (with JSON body accepted) | 200 **[R]** | [V] |
| `GET /users/{uid}/likes/*` | 200 for public uid | own needs token | [V*] |
| `POST /users/{uid}/likes/*/add-multiple|remove` | not sent; expected 401 | 200 **[R]** | [U] |
| `GET/POST /users/{uid}/playlists*` | public reads only | own reads/writes need token | [V*]/[U] |
| `GET /users/{uid}/playlists/{kind}/recommendations` | **401** `not-authenticated` | 200 **[R]** | [V] |
| `GET /infinite-feed` | **400** `eitherUserId` | 200 **[R]** | [V] |
| `POST /collection/sync` (read-only sync body) | **401** `not-authenticated` | 200 **[R]** | [V] |
| `GET /collection/sync` | 405 method-not-allowed | — | [V*] |
| `GET /library/all-ids` | **401** `ownerOtherwiseUserBindingError` | 200 **[R]** | [V*] |

`GET /users/{uid}/playlists/list/kinds` works anonymously for a public uid (live 200) and `GET /users/{uid}/playlists/{kind}/recommendations` is 401 even for a public playlist → recommendations are per-token, not public.

---

## 2. Own likes — list, add, remove

### 2.1 Read

| Type | Method + path | Query | Response shape |
|---|---|---|---|
| Tracks | `GET /users/{uid}/likes/tracks` | `if-modified-since-revision=<int>` (optional; reference always sends, default `0`) | `result.library = {uid, revision, playlistUuid, tracksCount?}` + `tracks[]` refs `{id, albumId, timestamp}`; **or** `result = "no-updates"` (see below) |
| Albums | `GET /users/{uid}/likes/albums` | `rich=true|false` (reference default `true`) | `result` array. Live public sample: `[{id, timestamp}]` refs; with token/other variants may be `{album, timestamp}` wrappers — parse both. Batch fetch via `POST /albums` with form `album-ids` [V*]. |
| Artists | `GET /users/{uid}/likes/artists` | `with-timestamps=true|false` (default `true`) | `result` array: full `Artist[]` in the public sample; reference `Like` model also tolerates `{artist, timestamp}` wrappers. |
| Playlists | `GET /users/{uid}/likes/playlists` | — | `result` array `[{playlist: Playlist, timestamp}]` in public sample; `Like` wrappers (`type,id,timestamp,playlist`) also possible. |
| Albums paged | `GET /users/{uid}/likes/albums/page` | `rich=true`, `page=0`, `pageSize=100`, optional `sort-by`, `sort-order`, `metaType` | `LikedAlbumsPage` (`{albums:[…], pager:{…}}`) **[R]** |
| Artists paged | `GET /users/{uid}/likes/artists/page` | `withTimestamps=true`, `page=0`, `pageSize=100`, optional `sort-by`, `sort-order` | `LikedArtistsPage` (`{artists:[…], pager:{…}}`) **[R]** |

- **Liked tracks are refs**: use `POST /tracks` form `track-ids=id1,id2` (or repeated) with `with-positions=true`, allowlist already includes this, [V*]. Do not fetch track metadata one by one.
- Sample shapes: [`samples/likes_tracks_summary.json`](samples/likes_tracks_summary.json), [`samples/likes_other_summary.json`](samples/likes_other_summary.json), [`samples/likes_tracks_batch_fetch.json`](samples/likes_tracks_batch_fetch.json).

#### Track-likes revision semantics — live-verified [V]

Probe against public uid `103372440` (data is already in the existing samples; no account data newly exposed):

| Request | HTTP | Response |
|---|---|---|
| `GET /users/103372440/likes/tracks?if-modified-since-revision=2347` | 200, 138 B | `{"invocationInfo":{…},"result":"no-updates"}` |
| `…?if-modified-since-revision=5000` | 200 | `result:"no-updates"` (a revision above current is also treated as no updates) |
| `…?if-modified-since-revision=0` | 200, 16729 B | `result.library.revision=2347`, **209** refs |
| `…?if-modified-since-revision=1000` | 200 | `result.library.revision=2347`, **209** refs |
| `…?if-modified-since-revision=2346` | 200 | `result.library.revision=2347`, **209** refs |

**Conclusion:** the parameter is a *conditional full-snapshot* fetch, **not** a delta. If unchanged → `result` is the JSON string `"no-updates"`; if changed (or unknown/0) → **entire** current `library`. Merge by replacing the local liked-track set with the returned snapshot, and persist its `revision`. Only applies to `/likes/tracks`; album/artist/playlist likes have no revision parameter (full lists each time). Own-list semantics with token are assumed identical **[R/U]**.

> **WPF trap:** `GetLikedTracksAsync` currently checks `result` as an object and otherwise returns an empty list. If a revision parameter is added, a `"no-updates"` result would look like "zero likes" and **erase local favorites**. Branch on the string before existing parsing.

### 2.2 Add / remove

All four object types use the same shape; there is no separate single-item endpoint (use the multi endpoint with one id).

```
POST https://api.music.yandex.net/users/{uid}/likes/{tracks|albums|artists|playlists}/{add-multiple|remove}
Authorization: OAuth <token>
X-Yandex-Music-Client: YandexMusicAndroid/24023621        (recommended)
Content-Type: application/x-www-form-urlencoded
Accept: application/json

track-ids=157154155:44490258
# or multiple: track-ids=...&track-ids=...
```

| Object | Form field | IDs | Response (reference) |
|---|---|---|---|
| Track | `track-ids` | track id(s). Reference examples send `track.track_id` = `"<trackId>:<albumId>"`; raw numeric track id also reported to work **[C]**; accept both, prefer composite to match reference | `result = {revision: <int>}`; reference treats "dict containing revision" as success |
| Album | `album-ids` | numeric album id(s) | `result = "ok"` (reference expects `result == "ok"`; [C] says official type is Unit / success = 2xx) |
| Artist | `artist-ids` | numeric artist id(s) | `result = "ok"` |
| Playlist | `playlist-ids` | `"<ownerUid>:<kind>"` | `result = "ok"` |

- **Encoding of lists:** reference does `_request.post(url, {f'{type}-ids': ids})`, i.e. Python `requests` form encoding → **repeated keys** for a list (`track-ids=a&track-ids=b`). A single value is the same with one key. [C] reports some clients send one comma-joined value (`ids.join(",")`), which the server also accepts. **Primary format: repeated form fields**; if implementing a fallback, comma-list is the alternative. Do not send JSON.
- **Field-name discrepancy [C]:** official Android APK (24026501) reportedly sends camelCase `albumIds` / `artistIds` / `playlistIds`; the reference and other libraries send kebab (`album-ids` etc.). Both are reportedly used by working clients. **Pick one style and verify with a test account**; reference parity → kebab. Track likes use `track-ids` in both worlds.
- **No revision on album/artist/playlist likes**; success = 2xx (and reference's `result == "ok"`). Track-likes response carries the new revision; use it or re-pull.
- **Idempotency / duplicates [U]:** retries and repeated add/remove are not proven idempotent; do not send an add for an id already in the local set. Send only the diff. Batch size is undocumented; chunk conservatively (e.g. ≤ 50–100 ids per request, sequential) rather than one giant form.
- **Cross-effect [R]/[C]:** adding a track like also removes an existing "dislike" for that track (reference docstring); dislike add removes like. Not relevant unless dislikes are added, but means local state must be reconciled from server after writes.
- **Mutations must not use the current read helper:** `SendApiAsync` invalidates + retries anonymously on 401; for writes this would hide session expiry and is the wrong semantics. New mutation path must require a valid token and surface 401 (`YandexApiException`), and should not auto-retry after a timeout without first re-reading state.

### 2.3 Track likes: alternate modern endpoint [C, not in reference v3.3.1]

Official Android build reportedly uses:
```
POST /users/{uid}/likes/tracks/actions/add
POST /users/{uid}/likes/tracks/actions/remove
Content-Type: application/json
{"tracks":[{"trackId":"12345678","clientTimestamp":"2026-12-27T11:00:00+00:00"}]}
→ result: {revision: …}
```
The old form `.../likes/tracks/add-multiple|remove` is reported still alive. **Use the reference form endpoints for now**; treat the JSON actions endpoint as a fallback/optimization only after test-account verification. There is no `/likes/{type}/add` (singular) in the reference.

### 2.4 Recommended likes sync algorithm

1. **Opt-in only.** On enable, require a valid token whose `/account/status` contains `account.uid`; take `uid` from `account.uid`, never from UI/local guess.
2. **First pull:** `GET /users/{uid}/likes/tracks` (no revision or `0`) + albums/artists/playlists as needed. Store `revision` from `library` + local set. If response is `"no-updates"` on a later conditional pull, keep state.
3. **Incremental:** send `if-modified-since-revision=<stored revision>` only for tracks. On `library`, replace the set; on `"no-updates"`, no-op. (Do not treat as delta.)
4. **User action:** toggle like → compute one add/remove; optimistic UI allowed, but single-flight per object and re-pull (or trust returned `revision` and force a full refresh) after success. On failure, revert optimistic UI.
5. **Other types:** full-list pull; no revision. For albums/artists, store the ids from refs/full objects; fetch metadata via existing batch endpoints.
6. **Conflicts:** there is no per-item conflict model for likes. Server wins on next pull; local queued intents should be applied only for ids not already in server state. Never auto-like on login/first run; import local favorites only behind a previewed explicit action.
7. **Cache:** persist the last snapshot + revision with the opt-in sync state (not with the token). No background polling loop; refresh on manual action/focus if desired. Tracks conditional GET is tiny; album/artist/playlist likes are larger.

---

## 3. Own playlists — list, create, edit, delete, tracks

All paths are under `https://api.music.yandex.net`. `{uid}` is the authenticated account's numeric uid; `{kind}` is the playlist's numeric-ish kind (string in paths) — **not** `"uid:kind"` for path segments. Playlist ids in likes are `"uid:kind"`. **[R]**

### 3.1 Read/list

| Action | Method + path | Params/body | Response |
|---|---|---|---|
| All playlists | `GET /users/{uid}/playlists/list` | — | `result: Playlist[]` (each: `uid`, `kind`, `title`, `trackCount`, `revision`, `snapshot`, `visibility`, `modified`, `owner`, `playlistUuid`, `cover`, …). **Heavy, unpaged** (live public sample: 1063 items / 1.98 MB / 3.7–4.9 s). |
| Kinds only | `GET /users/{uid}/playlists/list/kinds` | — | `result: number[]` (live public: 1053 numeric kinds / 5.4 KB / 0.9 s). Cheap way to detect additions/deletions vs a cached kind set. |
| Batch by kinds | `GET /users/{uid}/playlists?kinds=k1&kinds=k2` **[V*]** or `POST /users/{uid}/playlists` form `kinds=k1&kinds=k2` **[R]** | repeated `kinds` | `result: Playlist[]` (full objects; chunk the requests) |
| Detail | `GET /users/{uid}/playlists/{kind}` | optional `rich-tracks=true|false` **[C]**; reference sends none | `result: Playlist` with ordered `tracks[]` (`PlaylistTrack`: `{id, originalIndex, timestamp, track, recent, originalShuffleIndex}`). Public sample: revision 38, snapshot 93, trackCount 9, tracks entries. |
| By UUID | `GET /playlist/{playlistUuid}` | — | same Playlist shape; works publicly; useful for deep links |
| Generated/personal | `GET /playlists/personal/{playlistId}` **[R]** | — | `GeneratedPlaylist`; not needed for own playlists |
| Playlist recommendations | `GET /users/{uid}/playlists/{kind}/recommendations` | — | 401 anon **[V]**; `PlaylistRecommendations` with token **[R]** |

**Efficiency recommendation:** use `/playlists/list` **once** after opt-in (user-triggered, timeout ≥ 45 s, never on startup; cache). For later refresh, `/playlists/list/kinds` is cheap to find added/removed kinds, but has no `modified`/`revision`, so changed existing playlists still require detail fetches (or `/list`). For an account with many playlists, fetching `/list` on every app launch is a privacy/performance smell. On first open of a playlist, fetch detail; use its `revision` and `tracks[]` for writes.

### 3.2 Create / rename / description / visibility / delete

| Action | Method + path | Form body (`application/x-www-form-urlencoded`) | Response |
|---|---|---|---|
| Create | `POST /users/{uid}/playlists/create` | `title` (required), `visibility` (`public` default; use `private` for privacy by default) **[R]**; optional `description` **[C]** | new playlist header `result: Playlist` with `kind`, `revision`, `trackCount`, `tracks`, …; use returned `kind` + `revision` |
| Rename | `POST /users/{uid}/playlists/{kind}/name` | `value=<new title>` | updated `Playlist` |
| Set description | `POST /users/{uid}/playlists/{kind}/description` | `value=<description>` | updated `Playlist` |
| Set visibility | `POST /users/{uid}/playlists/{kind}/visibility` | `value=public|private` | updated `Playlist` |
| Delete | `POST /users/{uid}/playlists/{kind}/delete` | no body | reference expects `result == "ok"`; official-info says empty/Unit → **success = any 2xx** **[C]**; treat any 2xx as success and confirm with a re-list |
| Move/reorder | `POST /users/{uid}/playlists/{kind}/change-position` | query `from=<int>&to=<int>` (not form) | `result == "ok"` |
| Cover upload | `POST /users/{uid}/playlists/{kind}/cover/upload` | multipart field `image` | Playlist |
| Cover clear | `POST /users/{uid}/playlists/{kind}/cover/clear` | no body | Playlist |

Notes:
- Reference `users_playlists_create(title, visibility='public')` sends exactly `title` + `visibility`. The official spec also accepts `description` at create; optional. Do not assume empty title allowed; `title` required.
- Visibility values observed in public playlists: `public`; third-party documents `private`/`public` **[C]**. After change, confirm from the returned `Playlist.visibility`.
- **Delete semantics:** permanent server-side removal of the playlist for an own playlist (there is no documented trash/soft-delete/undo; not live-verified **[U]**). Always require confirmation, never offer "undo" as if server-side. Do not delete server playlists as a side effect of local cleanup; make "also delete on Yandex Music" explicit.
- All of these are auth-gated; anonymous status not probed because that would mean sending a mutation request. Treat as token-required **[U/R]**.

### 3.3 Add / remove tracks — the revision + diff protocol

**Reference route (primary here):**

```
POST /users/{uid}/playlists/{kind}/change
Content-Type: application/x-www-form-urlencoded

kind=<kind>&revision=<currentRevision>&diff=<urlencoded JSON array>
```

Reference `users_playlists_change(kind, diff, revision=1)` builds `data = {'kind': kind, 'revision': revision, 'diff': diff}`; `diff` is a **JSON string** produced by `Difference.to_json()`; all values are form fields. **[R]** `kind` appears both in the path and in the form. (MarshalX's docs mention `album_id`, but v3.3.1 `Difference` code/tests actually emit **`albumId`** — use camelCase.)

**Official-app route reported by third-party analysis [C]:**

```
POST /users/{uid}/playlists/{kind}/change-relative?revision=<currentRevision>
Content-Type: application/x-www-form-urlencoded

diff=<urlencoded JSON array>
```

- Query carries `revision`; form only `diff`; response is a playlist header with the new `revision`. yamusic-rs reportedly sends revision in form and handles **412** for stale revisions. The official spec (build 24026501) uses `change-relative?revision=`; `change` still exists in reference 3.3.1 (released later than that build's analysis). **Recommended implementation: try `/change` per reference; on 404/405, fall back to `/change-relative?revision=`. Both return a Playlist/header.** Exact conflict status for `/change` is **[U]**; handle 412 (and 409/400 conflict validation) defensively regardless.

**`diff` JSON format [R + C]:**

```json
[
  {"op": "insert", "at": 0, "tracks": [{"id": "12345678", "albumId": "8765432"}]},
  {"op": "delete", "from": 5, "to": 6}
]
```

- `insert`: `at` = 0-based index in the base snapshot's `tracks[]`; insert before that index (use `tracks.length` / `trackCount` to append at end). Each track **must** include `albumId` (camelCase), taken from the track's `albums[0].id` / `TrackShort.albumId`; one insert op can carry multiple tracks (order preserved); reference merges multiple inserts with the same `at`.
- `delete`: `from` inclusive, `to` **exclusive** (`from=5,to=6` deletes index 5); no `tracks` needed. Reference `Difference.add_delete(from_, to)`.
- **All indices in a diff are relative to the same base snapshot (the revision you read).** Previous operations in the same array do not shift indices; compute them against the original `tracks[]`. `Difference` docs: indices count from the original playlist. Order of operations in the array is preserved.
- Reference exposes helpers `users_playlists_insert_track(kind, track_id, album_id, at, revision)` and `users_playlists_delete_track(kind, from_, to, revision)` which are just wrappers that build this diff. Use the same computation in C#.
- For adding a track at end: `at = tracks.Count` (the snapshot length; use the actual returned array length and verify it matches `trackCount`). For removal: find the index of the entry in `tracks[]` and use `from=i, to=i+1`. If multiple removals, use original indices (e.g. remove 2 then 5 → `{from:2,to:3}` and `{from:5,to:6}`, not shifted).
- To reorder: either use `/change-position` (query `from`, `to`, result ok) or build delete+insert ops; out of the minimal subset.

**Revision handling — critical [C]/[R]:**

1. `GET /users/{uid}/playlists/{kind}` (fresh, at the moment of edit; if using header-only mode, `rich-tracks=true` to get the ordered tracks). Take `revision` and the ordered `tracks[]`.
2. Build the diff from that exact snapshot; send with that `revision`.
3. On success: save the new `revision` from the returned playlist/header; update local `tracks[]` from response or re-fetch. Never assume `oldRevision + 1` without handling the response.
4. **Stale revision → 412** (`RevisionConflict`) [C]. Correct reaction: re-read the playlist, recompute indices from the new snapshot, and either surface "playlist changed on another device — review and retry" or make **one** user-confirmed retry with recomputed ops. **Never blindly retry the same diff** (indices could now point at different tracks and corrupt the playlist).
5. No automatic retries on network timeout for these writes unless you first re-read the playlist and confirm whether the change landed. There is no documented idempotency key.
6. Serialize writes per playlist (single-flight): one mutation in flight per `(uid, kind)`; queue or reject concurrent local edits. A global write lock is simplest for v1.
7. Track deletion semantics: removing a track from your playlist does not delete the track from the catalogue or from liked tracks; it only removes the entry. Add-then-remove is not guaranteed idempotent; verify state after each write.

### 3.4 Sync strategy for playlists (recommended)

Because playlists are ordered, index-based, and shared across devices/apps, **do not implement automatic two-way merging** of playlist tracks. Recommended model:

- **Server is source of truth for cloud-linked playlists.** Local cache mirrors it. 
- **Local-only playlists** (if WPF adds local playlists) remain local; only on an explicit "Publish to Yandex Music" action create a server playlist (`create` with chosen visibility, default `private`), then add tracks in order using the returned `kind`/`revision` in chunks (create returns an empty playlist; adding N tracks can be one insert op at index 0 carrying all tracks, or chunks; verify each response revision). If any chunk fails, stop and tell the user how many tracks were added; do not blindly replay.
- **For an already-linked playlist:** local edits are *intents* pushed on explicit Save/Sync. Before push: fresh GET → recompute diff → `/change` (or `change-relative`). On conflict (412/409): keep the user's intended action in the UI, show that the server changed, re-read, and ask to retry against the new state. Do not background-overwrite.
- **Deleting a linked playlist:** confirm; default is to remove the local link, not the server playlist. Only with an explicit "delete on Yandex Music" call `/delete` and treat locally as gone after 2xx + re-list. No trash/undo documented.
- **Rename/visibility/description:** straightforward server-authoritative writes; update from response. These don't depend on track indices, so they are safer than track edits.
- **Refresh cadence:** manual or on entering the My Playlists view; cache `/playlists/list`; never poll `/list` in the background. `/list/kinds` is cheap enough for a manual refresh check.
- **First opt-in:** pull server list; show local-only playlists separately. Do not upload local playlists without asking; do not auto-merge by title (titles collide). Match by `playlistUuid` or `(uid, kind)` for server playlists.
- **Failure handling:** 401 → stop, mark token invalid; 403 → no permission; 400 validation (check message; e.g. bad kind/index); 404 → playlist removed on server (re-list, mark local link orphaned); 412 → conflict as above; 429/5xx → backoff; no blind retries.

### 3.5 `collection/sync` — efficient one-call sync, defer until validated [R]

Reference `_client/library.py:collection_sync` calls `POST /collection/sync` with a **JSON** body. This endpoint is separate from the per-playlist legacy protocol and is designed for collection deltas (revision + snapshot + checksum). Anonymous read-only POST body → **401 `not-authenticated`** [V]; success shape **[R]** and not used by any of the third-party clients reviewed **[C]**. It is a promising Phase-2 replacement for polling, but **not** part of the minimal safe subset until tested with a real account.

Request (from reference code + tests + OpenAPI):

```json
{
  "likedTracks": {"revision": 2347},
  "likedAlbums": {"allValuesRequired": true},
  "likedArtists": {"allValuesRequired": true},
  "likedPlaylists": {"playlists": [
    {"uid": "100500", "kind": "3", "revision": 5, "snapshot": 7}
  ]},
  "ownPlaylists": {"playlists": [
    {"uid": "100500", "kind": "4", "revision": 1, "snapshot": 1, "allValuesRequired": true}
  ]}
}
```

- Known section keys: `likedTracks`, `likedAlbums`, `likedArtists`, `likedClips`, `likedWaves`, `likedPlaylists`, `ownPlaylists`, `presavedAlbums`. Each accepts `{revision: n}` or `{allValuesRequired: true}`; playlist sections wrap entries in `{"playlists":[CollectionSyncPlaylistRevision]}`. `revision` omitted → all values; known revision → changes only (per docs summary "Получение изменившихся разделов коллекции").
- Response `result.values`: sections `{info:{revision,snapshot,checksum}, values:{liked:[…],disliked:[…]}, error:{code}}`; `likedPlaylists`/`ownPlaylists` are `{values:{liked:[…], playlists:[…]}, error}` where each playlist entry is `{compositeData:{uid,kind,timestamp}, info:{revision,snapshot,checksum}, values:[CollectionSyncItem]}`; `presavedAlbums` → `{values:{presavedAlbums:[…]}}`. Item fields include `trackId`, `albumId`, `artistId`, `clipId`, `seeds`, `timestamp`. Own playlists carry their track values; liked playlists only metadata.
- Caveats: semantics of `disliked`/`error.code` and threshold behaviour unverified; it's a POST that reads state (policy currently denies all POST except `/tracks` and OAuth); source references two independent implementations of request shape (MarshalX + `yandex-music` Rust crate), response only from MarshalX models. **[R]/[C]**
- **Recommendation:** implement simple pulls/writes first; later add `collection/sync` behind the same opt-in as the single incremental path if the authenticated test proves it. It could replace the heavy `/playlists/list` poll and the tracks conditional GET.

**`GET /library/all-ids`** [V* anon 401; R]: compact auth-only map `{defaultLibrary:{trackId:1|-1}, library:{…}, artists:{…}, albums:{…}, playlists:{"uid:kind":1}, users:{…}, genres:{…}, labels:{…}}`. Good cheap cross-check of counts/ids only after a sync; not a replacement for metadata or ordering. Not minimal.

---

## 4. Personalized recommendations with a token

### 4.1 Endpoint map

| Endpoint | Method | Auth | Live status | What it gives / notes |
|---|---|---|---|---|
| `/feed` | GET | Token for personalization; anon returns generic | [V*] anon 200 | **Primary minimal source.** Same shape as anonymous sample: `generatedPlaylists[]`, `days[].events[]`, `tracksToPlay[]`, `isWizardPassed`, `headlines`. Reference `feed()` sends no params. Token only; no extra header in reference. Auth success shape **[R]**. |
| `/landing3` | GET | Token | anon **400** `eitherUserId` [V] | `blocks` required array; reference example `client.landing(blocks=['personalplaylists'])`. Multiple blocks = repeated `blocks=` query params (live repeated request reached validation, so binding accepted). Known block names from previous probe: `personalplaylists, promotions, new-releases, new-playlists, mixes, chart, artists, albums, playlists, play_contexts`. Result `result.blocks[]`; personal playlists in `entities[]`; e.g. reference `daily_playlist_updater.py` walks `landing.blocks[0].entities`, finds `data.data.generated_playlist_type == 'playlistOfTheDay'`. Parse entity `type`/`data` tolerantly. **[V anon gate]/[R shape]** |
| `/landing3/chart`, `/landing3/chart/{russia|world}` | GET | Public | [V*] anon 200 | Chart playlist (non-personal). Already allowlisted. |
| `/landing3/new-releases`, `/landing3/new-playlists`, `/landing3/podcasts` | GET | Probably public/token-tolerant | not probed this session | Editorial lists; not needed for minimal personalization. **[R]** |
| `/rotor/stations/dashboard` | GET | Anon works; token likely personalizes | [V*] anon 200 | `{dashboardId, stations:[StationResult…], pumpkin}`. Already allowlisted. Safe GET. |
| `/rotor/wave/settings` | GET | **Anon 200** | [V] 200, 28.9 KB | `{defaultStation:{stationId,title,rupTitle,…}, blocks:[{type:"contexts",items:[…]}], settingRestrictions:{diversity,moodEnergy,language}}`. `defaultStation.stationId` for anonymous was a server-issued `user:<numeric>`; **do not treat it as a stable user id**; with token it describes the user's wave. Safe GET; needs allowlist. |
| `/rotor/wave/last` | GET | Token | anon **401** `User id is null` [V] | Last wave for user (`Wave`). Not needed if starting fresh. |
| `/personal/top/artists/month` | GET | Token | anon **401** [V] | `PersonalTopArtists`; optional personal artists module. Not minimal. |
| `/infinite-feed` | GET | Token | anon **400** `eitherUserId` [V] | `batchNumber`, `supportedBlocks=generic`, optional `landingType`. Large/experimental; skip. |
| `/users/{uid}/playlists/{kind}/recommendations` | GET | Token | anon **401** [V] | Recommendations for a playlist; `PlaylistRecommendations`; skip for MVP. |
| `/playlists/personal/{playlistId}` | GET | Token | not probed | GeneratedPlaylist by id; only if you need to resolve personal ids from landing. **[R]** |
| `/wizard3/*`, `/feed/wizard/*` | mixed | Token | `/feed/wizard/is-passed` anon 401 [V*] | Onboarding personalization; out of scope. |

**No `/recommendations` endpoint** exists in the reference (292 paths searched): no generic `GET /recommendations`, `/tracks/{id}/recommendations`, or `/recommendations/...`. The equivalent features are the rows above plus the similar/related endpoints below.

### 4.2 Similar / related endpoints (safe content-based discovery)

| Endpoint | Anon | Observed / shape | Recommendation |
|---|---|---|---|
| `GET /tracks/{id}/similar` | **200** [V] | `{track, similarTracks[18]}` (42.7 KB for probe track) | **Safe GET; allowlist currently denies; add.** 18 similar full track objects — directly playable; no extra batch. |
| `GET /tracks/{id}/full-info` | 200 [V*] | `{track, similarTracks, otherVersions, aliases, artists}` (22 KB) | Existing contract; not allowlisted currently. Optional. |
| `GET /artists/{id}/similar` | **200** [V] | `{artist, similarArtists[36]}` (14 KB) | **Safe GET; add.** |
| `GET /artists/{id}/blocks/similar-artists` | **200** [V] | `{items:[{type,data},…]}` (10 items, 3.1 KB) | **Safe GET; add.** Newer block form; data shapes vary by `type`; parse tolerantly. |
| `GET /albums/{id}/similar-entities` | **400** `eitherUserId` [V] | needs token; `AlbumSimilarEntities` **[R]** | Token-gated; optional. |
| `GET /tracks/{id}/similar-entities` | **400** `eitherUserId` [V] | needs token; `TrackSimilarEntities` with heterogeneous `items[]` (`type`, `data`) **[R]** | Token-gated; optional. |
| `GET /playlist/{playlistUuid}/similar-entities` | not probed | likely token-bound; `PlaylistSimilarEntities` **[R]** | Skip. |
| `GET /artists/{id}/brief-info` | 200 [V*] | includes `similarArtists`, `popularTracks`, etc. | Already used by artist page; `similarArtists` gives similar without another call if brief-info is already loaded. Not allowlisted? Actually brief-info is allowlisted. |

Third-party [C] says `/landing/skeleton/{id}` + `/landing/block/{id}` is what the current official client uses instead of `/landing3`; that's outside reference v3.3.1 and not needed for this app. Stick to `/landing3` unless it fails in authenticated testing.

### 4.3 My Wave / Rotor session — exact protocol (opt-in, not minimal)

Live: `GET /rotor/wave/settings` 200 anon; `GET /rotor/station/user:onyourwave/info` 200 anon; `GET /rotor/station/user:onyourwave/tracks` and `user:<id>/tracks` **400 `Cannot build either user id`**; `POST /rotor/session/new` **401 `EitherUserId is null`** with valid JSON body regardless of client header. So generation needs token. Reference `examples/wave_radio.py` shows the working flow. **[R]**

**1) Start** — `POST /rotor/session/new`, `Content-Type: application/json`:

```json
{"seeds": ["user:onyourwave"]}
```

Optional reference fields (all camelCase): `queue` (already-played `"trackId:albumId"` strings), `trackToStartFrom`, `includeTracksInResponse`, `includeWaveModel`, `interactive`, `incognito` (do not learn from these listens), `child`, `allowExplicit`. `seeds` is required array; `user:onyourwave` is the general My Wave seed; genre/mood/activity/artist seeds also used (e.g. `genre:rock`; third-party lists `track:{id}`, `genre:*`, `mood:*`, `activity:*`, `epoch:*`). Returns `result` RotorSession with `radioSessionId`, `batchId`, `sequence[]` (track + `trackParameters`), `acceptedSeeds` etc. Track ids for queue are composite `"<id>:<albumId>"`.

**2) Next batch** — `POST /rotor/session/{radioSessionId}/tracks`, JSON:

```json
{"queue": ["12345:67890", "…"]}
```

optional `feedbacks` array. Returns `{batchId, sequence:[…], unknownSession, terminated, …}`. `includeWaveModel` for session info: `GET /rotor/session/{id}?includeWaveModel=true`. Use a queue of already-returned/played ids to avoid repeats; handle `unknownSession`/`terminated` by starting a new session.

**3) Feedback (what steers/teaches the wave)** — `POST /rotor/session/{radioSessionId}/feedback`, JSON:

```json
{"event":{"type":"trackFinished","timestamp":"2026-12-27T11:00:00.000Z",
          "trackId":"12345","totalPlayedSeconds":180.5,"playable":null},
 "batchId":"…","from":"desktop-wave_landing_screen-my_wave-radio-default"}
```

Reference event types: `radioStarted` (send once at start, include `from`), `trackStarted`, `trackFinished`, `skip` (with `totalPlayedSeconds`), plus a `playableItemStarted`/clip variant. `SessionFeedback` serializes `event`, `batchId`, `from` (even if `null` in tests). Helpers: `rotor_session_feedback_radio_started`, `_track_started`, `_track_finished`, `_skip`; bulk `POST /rotor/session/{id}/feedbacks` `{"feedbacks":[SessionFeedback,…]}` or `POST /rotor/sessions/feedbacks` `{"sessions":[{"sessionId", "feedbacks":[…]}]}`. Third-party live-tested My Wave via this session API and reports that skip/finish feedback is what makes the wave learn. **[R]/[C]**

**Legacy station path** (don't mix with sessions): `GET /rotor/station/{type:tag}/tracks?settings2=true` (400 anon [V]; with token returns `StationTracksResult` [R]) and `POST /rotor/station/{type:tag}/feedback` with JSON body `{type, timestamp, trackId?, from?, totalPlayedSeconds?}`, optional query `batch-id`, `streamId`; `rotor_station_stream` / `.../stream` is another deprecated path. Use the session API if implementing radio. **[R]**

**Policy note:** the WPF privacy policy currently denies all of these rotor POSTs by default-deny (the policy test explicitly lists `POST /rotor/session/abc/feedback`, `/rotor/station/genre:pop/feedback`, `/rotor/station/genre:pop/stream`, `/rotor/sessions/feedbacks`). Adding My Wave would deliberately reverse part of that policy. Treat My Wave as a separate opt-in feature with a visible toggle; do not silently send skip/finish events. If only reading recommendations is wanted, `/feed` + `/landing3` + static similar endpoints cover it without any rotor POSTs.

### 4.4 Do we need playback reporting / telemetry? Value vs cost

| Endpoint | Reference shape | Needed for sync/personalized reads? | Recommendation |
|---|---|---|---|
| `POST /play-audio` | Form: `track-id`, `from-cache`, `from`, `play-id`, `uid`, `timestamp`, `track-length-seconds`, `total-played-seconds`, `end-position-seconds`, `album-id`, `playlist-id`, `client-now`; returns `"ok"` **[R]** | **No** | Keep blocked. Rich per-play telemetry; not required for streaming; old-style per-track reporting. |
| `POST /plays` | JSON `{"plays":[{...}]}`; reference query `?clientNow=<ISO>`; reference Play fields camelCase (`from`, `playId`, `trackId`, `totalPlayedSeconds`, `pause`, …) **[R]**. Third-party APK analysis says official query is `client-now`, official client sends `X-Yandex-Music-Client-Now`, `X-Request-Id`, client version + device header; header conflicts unresolved **[C]**. | **No** for reads. This is the modern event stream that trains listening history/recommendations; value only for future personalization. | First iteration: keep blocked. If a later opt-in "Improve my recommendations / record listening history" toggle is added, prefer `/plays` only, with explicit consent and verified header profile; never enable silently. No guarantee of immediate recommendation effect (untested). |
| `GET /music-history`, `POST /music-history/items` | History reads/writes [R] | No; privacy-sensitive | Do not call. Local history stays local. |
| Rotor session feedback | see §4.3 | Not needed to fetch a first wave batch; needed for adaptive wave behavior/skip learning | Only if My Wave is implemented as a deliberate opt-in; keep legacy station feedback/stream blocked. |
| `POST /lyric-views`, `GET /after-track`, `/streams/progress/*`, `/queues/*`, `search/feedback`, `wheel/feedbacks`, `ads/*`, AppMetrica | [R] | No | Never; unchanged from `api-contract.md` §10. |

**Bottom line:** token-bearing `/feed` + `/landing3` should give personalized content without any new telemetry. Likes/dislikes already stored server-side are part of the account profile; purely local behavior does not feed Yandex recommendations unless reported. That trade-off (privacy vs. recommendation freshness) is a product choice, not an API requirement.

---

## 5. Minimal safe subset + phasing

**Phase 0 (test-account validation, no product UI):** validate token success for `/feed`, `/landing3?blocks=personalplaylists`, own likes/playlists reads; then a throwaway playlist create → add 2 tracks → rename → visibility → delete; like/unlike one harmless track; record redacted shapes/status. Use a dedicated test account and revert test playlist changes.

**Phase 1 (ship behind "Yandex account" opt-in, manual sync only):**

- **Reads:** `GET /account/status` (uid) [existing], `GET /feed` [existing allowlist], `GET /users/{uid}/likes/{tracks,albums,artists,playlists}` [allowlisted; tracks conditional revision], `GET /users/{uid}/playlists/list` (once, lazy), `GET /users/{uid}/playlists/list/kinds`, `GET /users/{uid}/playlists/{kind}`, `GET /users/{uid}/playlists?kinds=…` (batch). Optional safe recommendations: `/landing3?blocks=personalplaylists`, `/tracks/{id}/similar`, `/artists/{id}/similar`, `/artists/{id}/blocks/similar-artists`, `/rotor/wave/settings`.
- **Writes (explicit user actions):** track likes add/remove (and optionally album/artist/playlist likes), playlist create/rename/visibility/description/delete, playlist track change (`/change`, fallback `/change-relative`), possibly `/change-position`. Never auto-like, auto-follow, auto-delete, or upload local playlists.
- **Not in Phase 1:** `/collection/sync`, `/library/all-ids`, `/personal/top/artists/month`, `/infinite-feed`, `/rotor/session/*`, `/plays`, `/play-audio`, `/music-history`, any legacy radio feedback, wizard, uploads, covers, social/pins/presaves, `account/settings`.

**Phase 2 (only after Phase 0 evidence):** `/collection/sync` as single delta path; My Wave session protocol as separate radio feature; optional `/plays` reporting as separate explicit consent.

---

## 6. WPF implementation constraints (current code; no changes made by this research)

| Current behaviour | File | Impact / needed change for optional features |
|---|---|---|
| `EndpointPolicy` allowlists only specific GETs + `POST /tracks`; **all** other POSTs denied. Explicitly denied paths include `/landing3`, `/tracks/{id}/similar`, `/artists/{id}/similar`, `/artists/{id}/blocks/similar-artists`, `/users/{uid}/playlists/list`, `/users/{uid}/playlists/create`, `/users/{uid}/playlists/{kind}/name`, **all** `/likes/*/add-multiple|remove`, `/rotor/session/*/feedback`, `/plays`, `/play-audio`, `/library/all-ids`, `/collection/sync`, etc. | `src/YandexMusic.Core/Privacy/EndpointPolicy.cs` (`ApiGetPatterns`, `Evaluate`) and `tests/YandexMusic.Core.Tests/PolicyProxyTests.cs` (`PolicyDenied`) | Any optional feature requires a deliberate allowlist + test update. Plan exact patterns: GETs `^/landing3$`, `^/tracks/[^/]+/similar$`, `^/artists/[^/]+/similar$`, `^/artists/[^/]+/blocks/similar-artists$`, `^/rotor/wave/settings$`, `^/users/[^/]+/playlists/list$`, `^/users/[^/]+/playlists/list/kinds$`, optional `^/personal/top/artists/month$`, `^/rotor/station/[^/]+/info$`; POSTs `^/users/[^/]+/likes/(tracks|albums|artists|playlists)/(add-multiple|remove)$`, `^/users/[^/]+/playlists/create$`, `^/users/[^/]+/playlists/[^/]+/(delete|name|description|visibility|change|change-relative|change-position)$`, `^/users/[^/]+/playlists$` (batch read via POST; prefer already-verified GET), optional `^/collection/sync$`, optional rotor session paths. Existing tests asserting these are denied must be changed in the same PR as the feature, not silently. |
| `PrivacyHandler.AllowedRequestHeaders` = only `User-Agent`, `Accept`, `Authorization`. `SanitizeHeaders` strips everything else, including `X-Yandex-Music-Client` (tested: `ClientFakeTests` asserts it is stripped). | `src/YandexMusic.Core/Privacy/PrivacyHandler.cs` | If sending the Android client header, whitelist `X-Yandex-Music-Client` **on api host only** and keep it stripped on images/streams/OAuth (existing image-host test still passes). Do not whitelist device headers. `Accept-Language` is optional. |
| `SendApiAsync` attaches the in-memory token; on 401 with token it clears/invalidates the token and retries **once anonymously**; used by all API GETs and `POST /tracks`. | `src/YandexMusic.Core/YandexMusicClient.cs` | Do **not** reuse for mutations: an anonymous retry is wrong for state changes and hides expiry. Add a separate mutation helper: require token + uid; never anonymous-retry; no automatic network retry; map 401 → session expired, 412 → revision conflict, 400 → validation message; single-flight per playlist. `/tracks` read retry can stay. |
| `GetLikedTracksAsync(uid)` calls `/users/{uid}/likes/tracks` without revision and treats anything not `{library:{tracks}}` as zero likes. | `YandexMusicClient.cs` | For revision sync, handle `result == "no-updates"` before parsing. Also own likes with token; `uid` should come from authenticated `account.uid` for own sync. Add a separate sync method that returns `(revision, refs, noUpdates)` and maps `albumId` + track id. |
| `GetUserPlaylistAsync` uses `/users/{uid}/playlists/{kind}`; `GetPlaylistAsync` resolves `uid:kind` paths and `/playlist/{uuid}`. `GetLikedTracksAsync` exists. No playlist list/create/change methods. | `YandexMusicClient.cs` | Add typed methods for list (prefer `/list` + `/list/kinds`), detail with revision, and writes. Parse `Playlist` tolerantly: `kind` can be int/string; `revision`/`snapshot` ints; `tracks[]` entries may be short/full; `owner.uid` int. |
| `GetAccountStatusAsync` returns account; token validation exists. | `YandexMusicClient.cs` | Use `account.uid` as source of truth for `{uid}` paths; anon `account/status` has no uid. Do not derive own uid from tokens or local config. |
| No local library/playlist sync state found in `src` (no local likes/playlist models in quick scan). | — | If local favorites/playlists are added, keep them separate from server copies and do not auto-upload. Cache sync state `(uid, likedTracksRevision, playlist revision/snapshot)` separate from token storage. |

**Audit/privacy:** `PrivacyHandler` logs method, host, audit path, status, duration; no query/body/token. Do not add logging of playlist diffs, track ids, or tokens. Keep token storage as-is.

**Policy choice for mutations:** the existing design (README and `EndpointPolicy`) describes a read-only client with telemetry/ads/state reporting blocked. Enabling any write endpoint is a product/privacy change; gate behind an explicit opt-in with clear wording ("changes your Yandex Music account; applies on all devices"), separate from sign-in, default off. Likes/playlists sync never requires `/play-audio`, `/plays`, `/music-history`, or advertising/analytics.

---

## 7. Edge cases, error handling, rate limits

| Case | Expected handling | Evidence |
|---|---|---|
| Missing/invalid token on mutation | 401; clear/invalidate token and stop the operation; do **not** retry anonymously; show sign-in. | [R]/[V*] for 401 shapes |
| Anonymous read of own likes/playlists | 401 (or 400 `eitherUserId` for `/landing3`, similar-entities, rotor station tracks). Prefer hiding personal UI when not signed in. | [V]/[V*] |
| `likes/tracks` unchanged | `200 {"result":"no-updates"}` — keep local set + revision. | [V] |
| `likes/tracks` changed | `200 result.library` full snapshot; replace local set, store revision. | [V] |
| Stale playlist revision | **412** on `/change-relative` (reported); treat 412/409 as conflict; re-read + recompute; never retry same indices blindly. `/change` status unverified. | [C]/[U] |
| Invalid kind / uid | 400 validation or 404; parse both `error` and `result`-style errors per contract; re-list playlists. | [R]/[V*] error shapes |
| Playlist deleted on server | 404 on detail/change; remove local link, re-list. | [U, sensible] |
| Playlist delete | irreversible server-side removal (no trash documented); confirm; 2xx = success; re-list to confirm. | [C]/[U] |
| Duplicate like add / duplicate remove | No documented idempotency; send only the diff, avoid repeats; re-pull after write to reconcile. | [U]/[C] |
| Like also clears dislike (and vice versa) | Server cross-effect reported; if dislikes ever added, reconcile local sets from server after writes. | [R]/[C] |
| CSRF | No CSRF token/cookie in reference; OAuth bearer only. | [R] |
| Rate limits | Anonymous probe history: 36-request burst, no 429/Retry-After; authenticated burst unknown. Implement single-flight serial writes, ≤ 50–100 ids per like batch, exponential backoff on 429/5xx, honor `Retry-After`; never parallelize edits to the same playlist; no retry storms on 412. | [V*]/[R]/[U] |
| Timeout after a write | State unknown: re-read playlist/likes before deciding; do not auto-replay the same diff. | [U] policy |
| Token + anonymous endpoint | Bad token makes `/feed` 401 (where anonymous works). Only attach token when present/valid; on 401 invalidate. | [V*] |
| Response envelopes | `{invocationInfo, result}`, bare arrays, `result` strings (`"ok"`, `"no-updates"`); errors in `error.name` or `result.name`. Parse both. IDs int/string inconsistent. | [V]/[V*]/[R] |
| `kind` / index mismatch | Before editing, ensure GET detail `tracks.Length` matches expectation and use indices from that exact response; append at `tracks.Count`. If response appears truncated (e.g. `tracks.Length < trackCount`), request `rich-tracks=true` or fetch full tracks before computing. | [C]/[U] |
| Reorder | `/change-position?from=&to=` is separate; or delete/insert diff. Not needed v1. | [R] |

---

## 8. Verification ledger

### 8.1 Live probes added by this research (2026-12-27, anonymous, proxy 127.0.0.1:10808)

All used `User-Agent: Yandex-Music-API`, `X-Yandex-Music-Client: YandexMusicAndroid/24023621`, `Accept: application/json`, no `Authorization`, no cookies. Public sample uid `103372440`; public track `18743864`, album `9282967`, artist `640570`.

| Request | Result |
|---|---|
| `GET /users/103372440/likes/tracks?if-modified-since-revision=2347` | **200**, 138 B, `result:"no-updates"` |
| `GET /users/103372440/likes/tracks?if-modified-since-revision=5000` | **200**, `result:"no-updates"` |
| `GET /users/103372440/likes/tracks?if-modified-since-revision=0` | **200**, 16.7 KB, `library.revision=2347`, 209 track refs |
| `GET /users/103372440/likes/tracks?if-modified-since-revision=1000` | **200**, full snapshot, revision 2347, 209 refs |
| `GET /users/103372440/likes/tracks?if-modified-since-revision=2346` | **200**, full snapshot, revision 2347, 209 refs |
| `GET /users/103372440/playlists/list/kinds` | **200**, 5.4 KB, 1053 numeric kinds (~0.9 s) |
| `GET /users/103372440/playlists/2581/recommendations` | **401** `not-authenticated` |
| `GET /tracks/18743864/similar` | **200**, 42.7 KB, `{track, similarTracks[18]}` |
| `GET /artists/640570/similar` | **200**, 14 KB, `{artist, similarArtists[36]}` |
| `GET /artists/640570/blocks/similar-artists` | **200**, 3.1 KB, `{items[10]}` |
| `GET /albums/9282967/similar-entities` | **400** `validate` — `eitherUserId` not bound |
| `GET /tracks/18743864/similar-entities` | **400** `validate` — `eitherUserId` not bound |
| `GET /rotor/wave/settings` | **200**, 28.9 KB, `{defaultStation, blocks, settingRestrictions}` (anonymous defaultStation `user:561231028`) |
| `GET /rotor/wave/settings?seeds=user:onyourwave` | **200**, 28.9 KB, same shape |
| `GET /rotor/wave/last` | **401** `unauthorized: User id is null` |
| `GET /personal/top/artists/month` | **401** (anonymous) |
| `GET /infinite-feed?batchNumber=0&supportedBlocks=generic` | **400** `validate` — `eitherUserId` |
| `GET /rotor/station/user:onyourwave/info` | **200**, 4.1 KB, StationResult list |
| `GET /rotor/station/user:onyourwave/tracks?settings2=true` | **400** `validate: Cannot build either user id` |
| `GET /rotor/station/user:561231028/tracks?settings2=true` | **400** `validate: Cannot build either user id` |
| `GET /landing3?blocks=personalplaylists&blocks=promotions` | **400** `validate` — `eitherUserId` |
| `POST /collection/sync` JSON `{likedTracks:{allValuesRequired:true}, ownPlaylists:{allValuesRequired:true}}` | **401** `not-authenticated` (no token; read-only body; nothing mutated) |
| `POST /rotor/session/new` JSON `{"seeds":["user:onyourwave"]}` (with and without client header) | **401** `unauthorized: EitherUserId is null`; JSON body accepted |

Previous live evidence reused from [`api-contract.md`](api-contract.md): `/feed` anon 200, `/landing3/chart` 200, `/tracks/{id}/similar` 200, `/artists/{id}/similar` 200, public likes lists, public playlist read/list, `/rotor/stations/dashboard` 200, `/rotor/station/{id}/info` 200, `/library/all-ids` 401, `/users/{uid}/playlists/list` huge, `/chart/albums` 200, etc.

### 8.2 Reference-derived (not live) — key files/methods

| Area | Reference evidence |
|---|---|
| Likes add/remove/list | `yandex_music/_client/likes.py`: `LikesMixin._like_action`, `users_likes_tracks_add/remove`, `users_likes_albums_add/remove`, `users_likes_artists_add/remove`, `users_likes_playlists_add/remove`, `_get_likes`, `users_likes_tracks`, `users_likes_albums`, `users_likes_artists`, `users_likes_playlists`, `users_likes_albums_page`, `users_likes_artists_page`; `yandex_music/like.py`, `tracks_list.py`, `track_short.py` |
| Playlist read/write | `yandex_music/_client/playlists.py`: `users_playlists`, `users_playlists_list`, `users_playlists_kinds`, `users_playlists_create`, `users_playlists_name`, `users_playlists_description`, `users_playlists_visibility`, `users_playlists_delete`, `users_playlists_change`, `users_playlists_insert_track`, `users_playlists_delete_track`, `users_playlists_change_position`, `users_playlists_cover_upload/clear`, `playlist`; `yandex_music/utils/difference.py` (`Difference.add_insert/add_delete/to_json`); `yandex_music/playlist/playlist.py` |
| Collection sync | `_client/library.py` (`collection_sync`, `library_all_ids`); `yandex_music/library/collection_sync*.py`; `tests/test_library_routes.py` (`test_sync`, `test_sync_known_playlists`); OpenAPI `/collection/sync` |
| Feed / landing | `_client/landing.py`: `feed`, `landing`, `chart`, `new_releases`, `new_playlists`, `infinite_feed`, `personal_top_artists`; `examples/daily_playlist_updater.py`; `tests/test_landing_request.py` if needed; OpenAPI `/feed`, `/landing3`, `/personal/top/artists/month` |
| Rotor / wave | `_client/radio.py` (`rotor_stations_dashboard`, `rotor_station_info`, `rotor_station_tracks`, `rotor_station_feedback`); `_client/rotor_sessions.py` (`rotor_session_new`, `rotor_session_tracks`, `rotor_session_clone`, `rotor_session_feedback*`, `rotor_session_feedbacks`); `_client/wave.py` (`rotor_wave_settings`, `rotor_wave_last`); `tests/test_rotor_sessions.py`, `tests/test_radio_methods.py`; `examples/wave_radio.py`; OpenAPI `/rotor/*` |
| Similar | `_client/tracks.py` (`tracks_similar`, `tracks_similar_entities`), `_client/artists.py` (`artists_similar`, `artists_similar_block`), `_client/albums.py` (`albums_similar_entities`), `_client/playlists.py` (`playlist_similar_entities`); OpenAPI paths |
| Playback reporting | `_client/tracks.py` (`play_audio`, `plays`, `lyric_views`), OpenAPI `/play-audio`, `/plays`; `yandex_music/play.py` |
| Headers | `utils/request_base.py` `HEADERS`, `set_token`, `set_language`; `utils/request.py` `post` passes form `data`; `json=` sets JSON content type (`request_base.py:_request_wrapper`); `tests/test_library_routes.py` asserts request shapes; OpenAPI components `parameters.X-Yandex-Music-Client` |
| OpenAPI itself | `docs/source/_extra/api/openapi.json` — 292 paths; global security OAuth; all request bodies/content types and response schemas used above. Generated from reference models, not server introspection. |

### 8.3 Third-party cross-source evidence [C] (not primary, not independently verified)

- BeyGram issue #1287 — `[Epic][Android/Yandex Music] Yandex Music 2.0 — каталог, коллекция, рекомендации и API`: https://github.com/Beykus-Y/BeyGram/issues/1287 (comments 7309295938, 7318596979, 7319143840) — APK/OpenAPI/yamusic-rs cross-analysis of write contracts, playlists diff/revision/412, like field-name discrepancies, `/plays` headers, landing blocks.
- PR #1446 "Change playlist tracks by revision, with 412 handled": https://github.com/Beykus-Y/BeyGram/pull/1446 — `change-relative?revision=`, 412 → re-read and recompute; `GET playlist?rich-tracks=false`; create/rename/visibility/delete helpers.
- BeyGram `YandexApi.kt` DEV: https://github.com/Beykus-Y/BeyGram/blob/DEV/app/src/main/java/com/beykus/beygram/data/yandex/YandexApi.kt — current live-app usage of old likes form, playlist create/name/visibility/delete, `change-relative`, `waveStart`/`waveNext`/`waveFeedback`, `plays` (dev switch off).
- `yandex_music/api/collection/sync.rs` docs.rs (Rust crate 0.7.0): https://docs.rs/yandex-music/latest/src/yandex_music/api/collection/sync.rs.html — second source for `collection/sync` request shape.
- MarshalX `docs/source/radio.md` (seeds/session docs): https://github.com/MarshalX/yandex-music-api/blob/3fdab8817f54dbdb6b0afc9586417c0e6177cfeb/docs/source/radio.md (`user:onyourwave`, sessions are the current radio method).
- yanusic-rs / YAYMA / vyfor/yandex-music-rs as summarised in the issue; not directly inspected here.

### 8.4 Still unverified — do these with a test account before enabling writes

1. Any authenticated 200: own likes lists, own playlist list/detail/create/name/delete/change/visibility, `/feed` personalization, `/landing3` blocks, `/collection/sync`, `/personal/top/artists/month`, rotor session start/next.
2. **Header sufficiency:** mutation with `Authorization: OAuth` + `X-Yandex-Music-Client` vs token alone; whether any other header/version is required; follow-up on `/plays` if ever considered.
3. Exact success/error bodies for likes add/remove: `track-ids` composite vs raw, repeated vs comma; camelCase vs kebab for album/artist/playlist ids; HTTP 2xx vs `result:"ok"`.
4. Playlist conflicts: status of stale revision on `/change` (is it 412 too?); `/change` vs `/change-relative` both working or one deprecated; response shape (header vs full playlist); whether `rich-tracks=true` is needed for full ordered `tracks[]`; revision increments by exactly 1; error shape for index-out-of-range.
5. Delete semantics: does `/delete` return `result:"ok"`, empty 204, or something else; is it permanent; how does list reflect it; any cooldown.
6. Batch limits / rate limits: maximum ids per like add/remove; max kinds per batch; number of ops per diff; 429/Retry-After on authenticated writes; concurrent mutation behavior.
7. Idempotency/repeat behaviour: re-add existing like, remove absent like, repeat same diff on already-applied playlist; whether like add removes dislike (documented in reference docstring but not live).
8. `collection/sync` response semantics, error codes, snapshot/checksum handling; `likes/tracks` conditional semantics for own account with token (assuming same as public).
9. `/landing3` authenticated response shape and accepted `blocks` values; `/feed` authenticated fields (`generatedPlaylists` etc.); whether `/landing3` is being deprecated in favour of `/landing/skeleton` (third-party claim, not tested).
10. Whether `/plays` (or any telemetry) measurably changes recommendations; do not claim a recommendation effect without an experiment.
11. `if-modified-since-revision` param name when token present; whether a missing token's 401 vs anon effect differs.

---

## 9. Minimal request/response cheat sheet (for C# implementation)

```
Base: https://api.music.yandex.net
Auth: Authorization: OAuth <token>
Recommended client: X-Yandex-Music-Client: YandexMusicAndroid/24023621
User-Agent: YandexMusicWpf/1.0 ; Accept: application/json

LIKES
GET  /users/{uid}/likes/tracks?if-modified-since-revision={rev}
     -> result.library {uid, revision, playlistUuid, tracksCount?, tracks[{id, albumId, timestamp}]}
     -> result "no-updates"
GET  /users/{uid}/likes/albums?rich=true        -> [{id,timestamp}] or [{album,timestamp}]
GET  /users/{uid}/likes/artists?with-timestamps=true -> Artist[] or [{artist,timestamp}]
GET  /users/{uid}/likes/playlists               -> [{playlist, timestamp}] or Like[]
POST /users/{uid}/likes/tracks/add-multiple     form: track-ids=<id[:albumId]> (& repeat)   -> {revision}
POST /users/{uid}/likes/tracks/remove           form: track-ids=...
POST /users/{uid}/likes/albums|artists|playlists/{add-multiple|remove}
     form: album-ids | artist-ids | playlist-ids -> ok/2xx

PLAYLISTS
GET  /users/{uid}/playlists/list                -> Playlist[] (heavy)
GET  /users/{uid}/playlists/list/kinds          -> number[] (cheap)
GET  /users/{uid}/playlists?kinds=a&kinds=b     -> Playlist[]
GET  /users/{uid}/playlists/{kind}              -> Playlist {revision, snapshot, tracks[{track, id, ...}], trackCount, visibility, ...}
POST /users/{uid}/playlists/create              form: title, visibility[=public], [description] -> Playlist
POST /users/{uid}/playlists/{kind}/name         form: value -> Playlist
POST /users/{uid}/playlists/{kind}/description  form: value -> Playlist
POST /users/{uid}/playlists/{kind}/visibility   form: value=public|private -> Playlist
POST /users/{uid}/playlists/{kind}/delete       (no body) -> 2xx / "ok"
POST /users/{uid}/playlists/{kind}/change       form: kind, revision, diff=<JSON string> -> Playlist
POST /users/{uid}/playlists/{kind}/change-relative?revision={rev}  form: diff=<JSON string> -> Playlist [C]
POST /users/{uid}/playlists/{kind}/change-position?from=&to= -> "ok"
diff = [{"op":"insert","at":N,"tracks":[{"id":"...","albumId":"..."}]},
        {"op":"delete","from":N,"to":M}]      # from inclusive, to exclusive, indices on base revision

RECOMMENDATIONS (GETs; token in parentheses)
GET  /feed                                          (token = personalized)
GET  /landing3?blocks=personalplaylists             (token)
GET  /rotor/stations/dashboard                      (anon/token)
GET  /rotor/wave/settings                           (anon 200; token = own contexts)
GET  /rotor/wave/last                               (token)
GET  /tracks/{id}/similar                           (anon 200)
GET  /artists/{id}/similar                          (anon 200)
GET  /artists/{id}/blocks/similar-artists           (anon 200)
GET  /albums/{id}/similar-entities                  (token)
GET  /tracks/{id}/similar-entities                  (token)
GET  /personal/top/artists/month                    (token)
GET  /users/{uid}/playlists/{kind}/recommendations  (token)
GET  /infinite-feed?batchNumber=0&supportedBlocks=generic (token)
POST /rotor/session/new              JSON {"seeds":["user:onyourwave"]} -> {radioSessionId, batchId, sequence[]}
POST /rotor/session/{id}/tracks      JSON {"queue":["id:albumId",...]} -> {batchId, sequence[], unknownSession, terminated}
POST /rotor/session/{id}/feedback    JSON {"event":{type,timestamp,trackId?,totalPlayedSeconds?,...},"batchId":"...","from":"..."}
```

*End of optional sync & recommendations research.*
