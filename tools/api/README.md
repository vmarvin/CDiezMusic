# tools/api — Yandex Music API + OAuth probe

`probe.py` is the read-only probe used to produce
[`reverse-engineering/api/api-contract.md`](../../reverse-engineering/api/api-contract.md)
and the sanitized JSON under
[`reverse-engineering/api/samples/`](../../reverse-engineering/api/samples/).

It is standalone Python (3.14, standard library only; no pip packages).

## Safety rules

- **Read-only.** It never calls play/telemetry, feedback, like, pin,
  stream-progress, ad or account-mutating endpoints.
- **No login completion.** `device-code` only asks for a code; `poll` performs
  exactly one token poll and never loops. No token was obtained during the
  investigation.
- **No secrets in logs/files.** `access_token`, `client_secret` and signed
  stream/lyrics URLs are never printed or saved by the probe. `device_code`
  and `user_code` are never written to disk; the human code is printed only by
  `device-code` when you run it yourself — use `--mask-codes` in any recorded
  session. The samples contain placeholders only.
- OAuth public client credentials are **not** stored in this repo copy; they
  are read at runtime from the open-source reference checkout at
  `.tools/ref/yandex-music-api-main/yandex_music/_client/device_auth.py`
  (the same public Android client id/secret pair also appears in the original
  app strings). The values are intentionally omitted from reports and samples.

## Network

This workspace has no direct internet. External traffic works through the
local system proxy `http://127.0.0.1:10808` (urllib's `ProxyHandler`; curl TLS
and direct connections fail here). The default is that proxy; override with
`--proxy` or `YM_PROXY`, or pass `--no-proxy` on a machine with direct access.

`urllib` follows redirects by default, which the stream probe relies on
(`api.music.yandex.net/get-mp3/...` → `strm-*.strm.yandex.net`).

## Quick start

```powershell
# connectivity + anonymous account status
python tools/api/probe.py status

# what headers matter, and does download-info change with them?
python tools/api/probe.py headers

# read-only endpoint matrix (56 cases + signed/invalid-token extras)
python tools/api/probe.py scan

# rebuild all curated sanitized samples
python tools/api/probe.py samples

# download-info -> XML -> md5 -> signed direct URL -> ranged GET (2 KiB)
python tools/api/probe.py stream --track-id 18743864

# check that anonymous download-info is always a preview
python tools/api/probe.py preview-survey

# modest burst + exit-IP/Yandex-region comparison
python tools/api/probe.py rate

# one-off GET (read-only!); prints shape summary, or full sanitized JSON with --full
python tools/api/probe.py get /account/status --full
python tools/api/probe.py get /search -q text=test -q type=track -q page=0
```

Shortcut flags `--status --headers --scan --samples --stream --rate
--preview-survey --device-code --oauth-url --stream` are accepted as aliases
for the subcommands.

## OAuth commands (never completes auth by themselves)

```powershell
# 1) request a device code. Console shows user_code + verification_url;
#    the sanitized file written to samples/ only contains lengths/placeholders.
python tools/api/probe.py device-code --mask-codes

# 2) after a human opens the verification_url and enters the code, ONE poll:
python tools/api/probe.py poll --code <device_code>

# browser implicit-flow URL (and optional redirect probe; reaches Passport login)
python tools/api/probe.py oauth-url --probe
```

`poll` prints `{"error":"authorization_pending", ...}` until the user approves;
for a real login loop the application must poll at the returned `interval`
seconds until `expires_in`, and on success store the token itself (this probe
intentionally never prints or saves `access_token`).

## Authenticated runs (for later verification with a test account)

The script supports an optional token for authenticated endpoint checks, but
only if you provide it yourself (use a throwaway/test account; do not use the
user's account):

```powershell
$env:YM_TOKEN = "<token>"       # prefer env over --token (shell history)
python tools/api/probe.py get /account/status --full
python tools/api/probe.py scan   # will record `token_attached: true`
Remove-Item Env:YM_TOKEN
```

Without `YM_TOKEN` everything runs anonymously, which is the reproducible
state of the recorded samples.

## Commands reference

| Command | What it does | Writes |
|---|---|---|
| `status` | `/account/status`; region, permissions, latency | — |
| `headers` | header matrix on `/account/status`, `/search`, download-info | `samples/headers_matrix.json` |
| `scan` | curated read-only endpoint matrix + signed/invalid-token cases | `samples/endpoint_matrix.json` |
| `samples` | curated sanitized JSON samples (search, feed, album, artist, playlists, likes, rotor, tracks, errors) | `samples/*.json` |
| `preview-survey` | download-info preview flags for first N feed tracks | `samples/preview_survey.json` |
| `stream` | full anonymous playback chain + ranged GET evidence | `samples/stream_direct_info.json` |
| `rate` | 20 status + 10 search + 6 download-info burst, ipinfo vs Yandex region | `samples/rate_limit.json` |
| `device-code` | `POST /device/code`; prints user code/verification URL; never logs in | `samples/oauth_device_code.json` |
| `poll` | ONE `POST /token` poll; never prints/saves an access token | — |
| `oauth-url` | implicit token-flow URL template + optional login-page probe | `samples/oauth_web_probe.json` |
| `get PATH` | arbitrary read-only GET; `-q k=v`; `--full`; `--save FILE` | optional |

## What the samples contain

All files are generated from anonymous responses and passed through
`probe.py`'s sanitizer:

- sensitive keys (`access_token`, `refresh_token`, `token`, `user_code`,
  `device_code`, `client_secret`, `sign`, cookies, `downloadInfoUrl`,
  `download_url`, `url`/`urls` when they are signed stream URLs) become
  placeholders such as `<REDACTED len=1083>`;
- ephemeral ids (`req-id`, `requestId`, `searchRequestId`, `dashboardId`)
  become `<ephemeral>`;
- owner/user `login` and `name` become `<redacted-pii>`.

Large lists are trimmed; trimming notes are in each file's `_note`.

## If the catalogue changes

Example IDs live at the top of `probe.py` (`TRACK_ID`, `ALBUM_ID`, `ARTIST_ID`,
`PUBLIC_UID`, `PUBLIC_KIND`, `STATION`). If a probe suddenly starts returning
404, pick fresh IDs from `GET /search` and update those constants. The scan
and samples commands always print their status per endpoint, so drift is
visible in `samples/endpoint_matrix.json`.

## Important limitations

- No authenticated call was made; authenticated shapes are inferred from the
  published reference client models (`yandex_music` v3.3.1) and are
  explicitly marked "not verified live" in the contract.
- `preview_survey.json` is a sample of 12 tracks, not a guarantee that every
  anonymous stream is a preview.
- Rate-limit results (no 429/captcha in a 36-request burst) are not a SLA.
- The probe does not implement token refresh or persistent storage; those are
  application concerns (see the contract's C# sequence).
