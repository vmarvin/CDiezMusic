#!/usr/bin/env python3
"""Read-only probe for the Yandex Music API and OAuth Device Flow.

This script was written for the WPF client feasibility study.  It is a
research tool, not part of the application.

Safety rules built into this script
-----------------------------------
* It only performs read-only API calls.  It never calls play/telemetry,
  feedback, like, pin, stream-progress, ad or account-mutating endpoints.
* It never completes OAuth login.  ``device-code`` only asks for a code and
  ``poll`` performs exactly ONE token poll.  It does not loop.
* Access tokens, client secrets, ``device_code`` / ``user_code`` values and
  signed stream/lyrics URLs are never printed (unless you explicitly ask
  ``device-code`` to show the human code), never saved to disk and never
  included in the sanitized samples.
* OAuth public client credentials are read at runtime from the open-source
  reference checkout (``.tools/ref/yandex-music-api-main``) instead of being
  duplicated in this file.

Network
-------
External network access in this environment works only through the local
HTTP proxy (default ``http://127.0.0.1:10808``).  Use ``--proxy`` or the
``YM_PROXY`` environment variable to override.  ``--no-proxy`` is available
for machines with direct access.

Examples
--------
    python tools/api/probe.py status
    python tools/api/probe.py headers
    python tools/api/probe.py scan
    python tools/api/probe.py samples
    python tools/api/probe.py stream --track-id 18743864
    python tools/api/probe.py rate
    python tools/api/probe.py get /account/status
    python tools/api/probe.py device-code --mask-codes
    python tools/api/probe.py poll --code <device_code>
    python tools/api/probe.py oauth-url --probe

Shortcut flags ``--status``, ``--headers``, ``--scan``, ``--samples``,
``--stream``, ``--rate``, ``--device-code``, ``--oauth-url`` are accepted for
convenience; subcommands are the primary interface.

Output language: files are always UTF-8.  Console output is forced to UTF-8
where possible.
"""

from __future__ import annotations

import argparse
import base64
import hashlib
import hmac
import json
import os
import re
import secrets
import statistics
import string
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass, field
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Iterable, Mapping, Sequence

# ---------------------------------------------------------------------------
# Paths / defaults
# ---------------------------------------------------------------------------

ROOT = Path(__file__).resolve().parents[2]
REF_DEVICE_AUTH = (
    ROOT
    / ".tools"
    / "ref"
    / "yandex-music-api-main"
    / "yandex_music"
    / "_client"
    / "device_auth.py"
)
REF_SIGN_REQUEST = (
    ROOT
    / ".tools"
    / "ref"
    / "yandex-music-api-main"
    / "yandex_music"
    / "utils"
    / "sign_request.py"
)
SAMPLE_DIR = ROOT / "reverse-engineering" / "api" / "samples"

BASE_URL = "https://api.music.yandex.net"
OAUTH_BASE = "https://oauth.yandex.ru"
DEFAULT_PROXY = os.environ.get("YM_PROXY", "http://127.0.0.1:10808")

# Values used by the published Python reference client.  The header is
# OPTIONAL for the endpoints we tested; keeping it reproduces the reference
# behaviour.  See reverse-engineering/api/samples/headers_matrix.json.
CLIENT_HEADER = "YandexMusicAndroid/24023621"
DESKTOP_CLIENT_HEADER = "YandexMusicDesktopAppWindows/5.95.0"
DEFAULT_UA = "Yandex-Music-API"

# Public example identifiers from the catalogue (stable in our probe window).
TRACK_ID = "18743864"
TRACK_ID_2 = "10994738"
ALBUM_ID = "9282967"
ALBUM_ID_2 = "33398702"
ARTIST_ID = "640570"
ARTIST_ID_2 = "2385856"
PUBLIC_UID = "103372440"
PUBLIC_KIND = "2533"
PUBLIC_PLAYLIST_UUID = "ed.fa77498c-4011-0aa6-b953-966cd63a42d4"
STATION = "genre:allrock"
SEARCH_TEXT = "test"

# OAuth public client credentials documented in the reference client.
# They are read from the reference file so this script carries no secret.
# The same client id/secret pair was also found in the original app strings.
_OAUTH_DEFAULT_CLIENT_ID: str | None = None
_OAUTH_DEFAULT_CLIENT_SECRET: str | None = None

# Signing constants from the reference client (public client-side keys).
_SIGN_KEYS: tuple[str, str] | None = None
FILE_INFO_CODECS = ["flac", "flac-mp4", "aac-mp4", "he-aac-mp4", "aac", "he-aac", "mp3"]
STREAM_SALT = "XGRlBW9FXlekgbPrRHuSiA"

# ---------------------------------------------------------------------------
# Console / small helpers
# ---------------------------------------------------------------------------

try:  # make Russian metadata readable where the console supports it
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
except Exception:  # pragma: no cover - old consoles
    pass


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z")


def info(*parts: Any) -> None:
    print(*parts)


def warn(*parts: Any) -> None:
    print(*parts, file=sys.stderr)


def load_oauth_credentials() -> tuple[str, str]:
    """Return (client_id, client_secret) read from the reference checkout."""
    global _OAUTH_DEFAULT_CLIENT_ID, _OAUTH_DEFAULT_CLIENT_SECRET
    if _OAUTH_DEFAULT_CLIENT_ID and _OAUTH_DEFAULT_CLIENT_SECRET:
        return _OAUTH_DEFAULT_CLIENT_ID, _OAUTH_DEFAULT_CLIENT_SECRET
    try:
        text = REF_DEVICE_AUTH.read_text(encoding="utf-8")
    except OSError as exc:  # pragma: no cover
        raise SystemExit(
            f"Cannot read reference OAuth credentials at {REF_DEVICE_AUTH}: {exc}\n"
            "Pass --client-id / --client-secret or restore the reference checkout."
        ) from exc
    cid = re.search(r"_DEFAULT_CLIENT_ID\s*=\s*['\"]([^'\"]+)['\"]", text)
    csec = re.search(r"_DEFAULT_CLIENT_SECRET\s*=\s*['\"]([^'\"]+)['\"]", text)
    if not cid or not csec:
        raise SystemExit(
            "Could not parse the public client credentials from the reference device_auth.py."
        )
    _OAUTH_DEFAULT_CLIENT_ID = cid.group(1)
    _OAUTH_DEFAULT_CLIENT_SECRET = csec.group(1)
    return _OAUTH_DEFAULT_CLIENT_ID, _OAUTH_DEFAULT_CLIENT_SECRET


def load_sign_keys() -> tuple[str, str]:
    """Return (DEFAULT_SIGN_KEY, DESKTOP_SIGN_KEY) read from the reference checkout.

    These are public client-side HMAC constants published in the open-source
    reference; they are loaded at runtime so this repo carries no literal key.
    """
    global _SIGN_KEYS
    if _SIGN_KEYS:
        return _SIGN_KEYS
    try:
        text = REF_SIGN_REQUEST.read_text(encoding="utf-8")
    except OSError as exc:  # pragma: no cover
        raise SystemExit(f"Cannot read reference signing constants at {REF_SIGN_REQUEST}: {exc}") from exc
    default = re.search(r"DEFAULT_SIGN_KEY\s*=\s*[\x27\"]([^\x27\"]+)[\x27\"]", text)
    desktop = re.search(r"DESKTOP_SIGN_KEY\s*=\s*[\x27\"]([^\x27\"]+)[\x27\"]", text)
    if not default or not desktop:
        raise SystemExit("Could not parse the public signing constants from the reference sign_request.py")
    _SIGN_KEYS = (default.group(1), desktop.group(1))
    return _SIGN_KEYS


def elapsed_ms(start: float) -> int:
    return int(round((time.monotonic() - start) * 1000))


# ---------------------------------------------------------------------------
# HTTP layer (stdlib only)
# ---------------------------------------------------------------------------


@dataclass
class HttpResult:
    status: int
    headers: dict[str, str]
    body: bytes
    elapsed_ms: int
    final_url: str
    text: str = ""

    def json(self) -> Any:
        return json.loads(self.body.decode("utf-8", "replace"))

    def header(self, name: str) -> str | None:
        low = name.lower()
        for k, v in self.headers.items():
            if k.lower() == low:
                return v
        return None


class Client:
    """Tiny urllib client with explicit proxy, optional token, no cookies jar."""

    def __init__(
        self,
        proxy: str | None = DEFAULT_PROXY,
        token: str | None = None,
        timeout: float = 45.0,
        client_header: bool = True,
    ) -> None:
        handlers: list[Any] = []
        if proxy:
            handlers.append(urllib.request.ProxyHandler({"http": proxy, "https": proxy}))
        else:
            handlers.append(urllib.request.ProxyHandler({}))
        self.opener = urllib.request.build_opener(*handlers)
        self.proxy = proxy
        self.token = token or None
        self.timeout = timeout
        self.client_header = client_header

    # -- low level ---------------------------------------------------------

    def request(
        self,
        method: str,
        url: str,
        *,
        params: Mapping[str, Any] | Sequence[tuple[str, Any]] | None = None,
        form: Mapping[str, Any] | Sequence[tuple[str, Any]] | None = None,
        json_body: Any = None,
        headers: Mapping[str, str] | None = None,
        anonymous_headers: bool = False,
        timeout: float | None = None,
        path: bool = False,
        allow_redirects: bool = True,
    ) -> HttpResult:
        """Perform one HTTP request.

        ``url`` is absolute unless ``path=True``, in which case it is appended
        to BASE_URL.  ``anonymous_headers=True`` sends only the supplied
        headers (used for the header matrix and for direct stream URLs).
        """
        if path:
            url = BASE_URL + url
        if params:
            query = urllib.parse.urlencode(params, doseq=True)
            url = url + ("&" if "?" in url else "?") + query

        h: dict[str, str] = {}
        if not anonymous_headers:
            h["User-Agent"] = DEFAULT_UA
            h["Accept"] = "application/json"
            if self.client_header:
                h["X-Yandex-Music-Client"] = CLIENT_HEADER
            if self.token:
                h["Authorization"] = f"OAuth {self.token}"
        if headers:
            h.update(headers)

        data: bytes | None = None
        if form is not None:
            data = urllib.parse.urlencode(form, doseq=True).encode("utf-8")
            h["Content-Type"] = "application/x-www-form-urlencoded"
        elif json_body is not None:
            data = json.dumps(json_body, ensure_ascii=False).encode("utf-8")
            h["Content-Type"] = "application/json"

        req = urllib.request.Request(url, data=data, headers=h, method=method.upper())
        start = time.monotonic()
        try:
            resp = self.opener.open(req, timeout=timeout or self.timeout)
            try:
                body = resp.read()
                status = resp.status
                final = resp.geturl()
                rh = {k: v for k, v in resp.headers.items()}
            finally:
                resp.close()
        except urllib.error.HTTPError as exc:
            body = exc.read()
            status = exc.code
            final = exc.geturl()
            rh = {k: v for k, v in exc.headers.items()} if exc.headers else {}
        except urllib.error.URLError as exc:
            return HttpResult(
                status=0,
                headers={},
                body=b"",
                elapsed_ms=elapsed_ms(start),
                final_url=url,
                text=f"URLError: {exc.reason}",
            )
        except TimeoutError:
            return HttpResult(0, {}, b"", elapsed_ms(start), url, "TimeoutError")
        return HttpResult(
            status=status,
            headers=rh,
            body=body,
            elapsed_ms=elapsed_ms(start),
            final_url=final,
            text=body.decode("utf-8", "replace"),
        )

    # -- convenience -------------------------------------------------------

    def get(self, path: str, params: Any = None, **kwargs: Any) -> HttpResult:
        return self.request("GET", path, params=params, path=True, **kwargs)

    def post_form(self, path: str, form: Any, params: Any = None, **kwargs: Any) -> HttpResult:
        return self.request("POST", path, form=form, params=params, path=True, **kwargs)

    def post_json(self, path: str, body: Any, params: Any = None, **kwargs: Any) -> HttpResult:
        return self.request("POST", path, json_body=body, params=params, path=True, **kwargs)


# ---------------------------------------------------------------------------
# Error extraction / signing
# ---------------------------------------------------------------------------


def describe_error(status: int, text: str) -> str:
    """Extract a compact, non-sensitive error description from a body."""
    try:
        data = json.loads(text)
    except Exception:
        return text.strip()[:200]
    if isinstance(data, dict):
        err = data.get("error")
        if isinstance(err, dict):
            return f"{err.get('name')}: {err.get('message', '')}".strip()[:200]
        res = data.get("result")
        if isinstance(res, dict) and (res.get("name") or res.get("message")):
            msg = res.get("message") or ""
            if len(msg) > 160:
                msg = msg[:160] + "…"
            return f"{res.get('name')}: {msg}".strip()[:220]
        if isinstance(err, str):
            return f"{err}: {data.get('error_description', '')}".strip()[:200]
        if data.get("error") and data.get("message"):
            return f"{data.get('error')}: {data.get('message')}"[:200]
        if data.get("status") and data.get("error"):
            return f"{data.get('error')} ({data.get('status')})"[:200]
    return text.strip()[:200]


def sign_lyrics(track_id: str) -> tuple[int, str]:
    """HMAC signature for GET /tracks/{id}/lyrics (reference algorithm)."""
    timestamp = int(time.time())
    message = f"{convert_track_id_to_number(track_id)}{timestamp}".encode()
    digest = hmac.new(load_sign_keys()[0].encode(), message, hashlib.sha256).digest()
    return timestamp, base64.b64encode(digest).decode()


def sign_file_info(track_id: str, quality: str, codecs: Sequence[str], transport: str) -> tuple[int, str]:
    """HMAC signature for GET /get-file-info (desktop reference algorithm)."""
    timestamp = int(time.time())
    message = f"{timestamp}{track_id}{quality}{''.join(codecs)}{transport}".encode()
    digest = hmac.new(load_sign_keys()[1].encode(), message, hashlib.sha256).digest()
    return timestamp, base64.b64encode(digest).decode()[:-1]


def convert_track_id_to_number(track_id: str) -> str:
    """Reference helper: '123:456' -> '456', plain ids unchanged."""
    return str(track_id).split(":")[-1]


# ---------------------------------------------------------------------------
# Sanitization (for samples and console output)
# ---------------------------------------------------------------------------

REDACTED = "<REDACTED>"

_SENSITIVE_KEYS = {
    "access_token",
    "refresh_token",
    "token",
    "id_token",
    "user_code",
    "device_code",
    "client_secret",
    "sign",
    "authorization",
    "cookie",
    "set-cookie",
    "password",
    "passwd",
    "downloadInfoUrl",
    "download_info_url",
    "download_url",
    "downloadUrl",
    "direct_link",
    "directLink",
}
_EPHEMERAL_KEYS = {"req-id", "requestId", "searchRequestId", "dashboardId"}
_PII_KEYS = {
    "email",
    "default_email",
    "defaultEmail",
    "phone",
    "phone_number",
    "displayName",
    "display_name",
    "real_name",
    "first_name",
    "last_name",
}


def _looks_like_signed_url(value: str) -> bool:
    if not value.startswith("http"):
        return False
    needles = ("ysign1=", "/get-mp3/", "X-Amz-Signature", "X-Amz-Credential", "music-v2/raw/")
    return any(n in value for n in needles)


def redact_value(value: Any) -> str:
    if isinstance(value, (str, bytes)):
        return f"<REDACTED len={len(value)}>"
    if isinstance(value, (list, tuple)):
        return f"<REDACTED {len(value)} items>"
    return REDACTED


def sanitize(value: Any, key: str | None = None, path: tuple[str, ...] = ()) -> Any:
    """Recursively replace secrets, signed URLs, ephemeral ids and owner PII."""
    if isinstance(value, dict):
        out: dict[str, Any] = {}
        for k, v in value.items():
            if k in _SENSITIVE_KEYS:
                # Do not double-redact placeholders such as "<redacted; 8 chars>".
                already_placeholder = isinstance(v, str) and v.startswith("<") and v.endswith(">")
                out[k] = v if already_placeholder else redact_value(v)
            elif k in _EPHEMERAL_KEYS:
                out[k] = "<ephemeral>"
            elif k in _PII_KEYS or (
                k in ("login", "name", "display_name") and any(p in ("owner", "user", "users", "account") for p in path)
            ):
                out[k] = "<redacted-pii>"
            else:
                out[k] = sanitize(v, k, path + (k,))
        return out
    if isinstance(value, list):
        return [sanitize(v, key, path) for v in value]
    if isinstance(value, str):
        if _looks_like_signed_url(value):
            return f"<REDACTED signed-url len={len(value)}>"
        return value
    return value


def dump_json(path: Path, obj: Any, *, sanitize_it: bool = True) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    data = sanitize(obj) if sanitize_it else obj
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def jd(obj: Any) -> str:
    """Compact JSON for console output (unicode preserved)."""
    return json.dumps(obj, ensure_ascii=False)


# ---------------------------------------------------------------------------
# Body-shape helpers
# ---------------------------------------------------------------------------

def list_counts(obj: Mapping[str, Any]) -> dict[str, int]:
    return {k: len(v) for k, v in obj.items() if isinstance(v, list)}


def _count_block(block: Any) -> dict[str, Any]:
    if not isinstance(block, dict):
        return {}
    return {
        "total": block.get("total"),
        "perPage": block.get("perPage"),
        "returned": len(block.get("results") or []),
        "order": block.get("order"),
    }


def _trim_playlist_meta(p: Mapping[str, Any]) -> dict[str, Any]:
    """Playlist metadata without the heavy/irrelevant fields."""
    drop = {
        "tracks",
        "similarPlaylists",
        "lastOwnerPlaylists",
        "derivedColors",
        "trailer",
        "customWave",
        "backgroundImageUrl",
    }
    return {k: v for k, v in p.items() if k not in drop}


# ---------------------------------------------------------------------------
# Commands: status / headers
# ---------------------------------------------------------------------------

def run_status(client: Client) -> int:
    info(f"proxy: {client.proxy or '(direct)'}")
    info(f"base : {BASE_URL}")
    res = client.get("/account/status")
    info(f"GET /account/status -> {res.status} in {res.elapsed_ms} ms, {len(res.body)} bytes")
    if res.status == 200:
        try:
            result = res.json()["result"]
            acct = result.get("account") or {}
            info(
                "  account: "
                + jd(
                    {
                        k: acct.get(k)
                        for k in ("uid", "region", "regionCode", "serviceAvailable", "now")
                        if k in acct
                    }
                )
            )
            info(f"  permissions: {jd(result.get('permissions'))}")
            info(f"  advertisement present: {'advertisement' in result}")
            info(f"  token attached: {bool(client.token)}")
        except Exception as exc:
            warn("  parse error:", exc)
    else:
        warn("  body:", res.text[:300])
    return 0 if res.status == 200 else 1


def run_headers(client: Client, save: bool = True) -> int:
    """Show which headers matter and whether download-info quality changes."""
    cases: list[tuple[str, dict[str, str]]] = [
        ("no_headers", {}),
        ("user_agent_only", {"User-Agent": DEFAULT_UA}),
        ("x_music_client_only", {"X-Yandex-Music-Client": CLIENT_HEADER}),
        ("ua_and_android_client", {"User-Agent": DEFAULT_UA, "X-Yandex-Music-Client": CLIENT_HEADER}),
        ("desktop_client_header", {"User-Agent": DEFAULT_UA, "X-Yandex-Music-Client": DESKTOP_CLIENT_HEADER}),
        ("browser_user_agent", {"User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64)"}),
        ("android_client_and_ru", {
            "User-Agent": DEFAULT_UA,
            "X-Yandex-Music-Client": CLIENT_HEADER,
            "Accept-Language": "ru",
        }),
    ]
    out: dict[str, Any] = {"generated_at": utc_now(), "endpoint": "/account/status", "cases": []}
    info("== /account/status header matrix ==")
    for name, h in cases:
        r = client.request("GET", BASE_URL + "/account/status", headers=h, anonymous_headers=True)
        entry: dict[str, Any] = {"name": name, "sent_headers": sorted(h), "status": r.status, "ms": r.elapsed_ms, "bytes": len(r.body)}
        if r.status == 200:
            try:
                res = r.json()["result"]
                acct = res.get("account") or {}
                entry["top_result_keys"] = sorted(res.keys())
                entry["account_keys"] = sorted(acct.keys())
                entry["uid_present"] = "uid" in acct
                entry["regionCode"] = acct.get("regionCode")
                entry["serviceAvailable"] = acct.get("serviceAvailable")
                entry["advertisement_present"] = "advertisement" in res
            except Exception as exc:
                entry["parse_error"] = str(exc)
        else:
            entry["error"] = describe_error(r.status, r.text)
        out["cases"].append(entry)
        info(f"  {name:24s} -> {r.status} {r.elapsed_ms:4d} ms  keys={entry.get('top_result_keys')}  adv={entry.get('advertisement_present')}")

    search_cases = [
        ("no_headers", {}),
        ("x_music_client_only", {"X-Yandex-Music-Client": CLIENT_HEADER}),
        ("ua_and_android_client", {"User-Agent": DEFAULT_UA, "X-Yandex-Music-Client": CLIENT_HEADER}),
    ]
    out["search_cases"] = []
    info("== /search?text=test&type=track header matrix ==")
    for name, h in search_cases:
        r = client.request(
            "GET",
            BASE_URL + "/search",
            params={"text": "test", "type": "track", "page": 0},
            headers=h,
            anonymous_headers=True,
        )
        e = {"name": name, "sent_headers": sorted(h), "status": r.status, "ms": r.elapsed_ms, "bytes": len(r.body)}
        out["search_cases"].append(e)
        info(f"  {name:24s} -> {r.status} {r.elapsed_ms:4d} ms  {len(r.body)} bytes")

    # Does download-info quality depend on headers while anonymous?
    out["download_info_cases"] = []
    info(f"== /tracks/{TRACK_ID}/download-info header matrix (anonymous) ==")
    for name, h in cases[:4]:
        r = client.request("GET", BASE_URL + f"/tracks/{TRACK_ID}/download-info", headers=h, anonymous_headers=True)
        e = {"name": name, "sent_headers": sorted(h), "status": r.status, "ms": r.elapsed_ms}
        if r.status == 200:
            try:
                item = (r.json().get("result") or [{}])[0]
                e["item"] = {k: item.get(k) for k in ("codec", "bitrateInKbps", "preview", "gain", "direct")}
            except Exception as exc:
                e["parse_error"] = str(exc)
        else:
            e["error"] = describe_error(r.status, r.text)
        out["download_info_cases"].append(e)
        info(f"  {name:24s} -> {r.status} {r.elapsed_ms:4d} ms  {jd(e.get('item'))}")

    out["conclusion"] = (
        "No custom headers are required for the tested API endpoints. "
        "An Android X-Yandex-Music-Client value (YandexMusicAndroid/...) adds the `advertisement` field to /account/status; "
        "a desktop client value (YandexMusicDesktopAppWindows/...) or no header does not; "
        "download-info is identical with or without headers. "
        "The desktop header value is required only for GET /get-file-info because its HMAC signature is bound to it."
    )
    if save:
        dump_json(SAMPLE_DIR / "headers_matrix.json", out)
        info(f"saved -> {SAMPLE_DIR / 'headers_matrix.json'}")
    return 0


# ---------------------------------------------------------------------------
# Commands: endpoint scan
# ---------------------------------------------------------------------------

@dataclass
class ProbeCase:
    id: str
    method: str
    path: str
    params: Any = None
    form: Any = None
    headers: dict[str, str] = field(default_factory=dict)
    note: str = ""
    kind: str = "anon"


def build_matrix(track_id: str, album_id: str, artist_id: str, uid: str, kind: str) -> list[ProbeCase]:
    """Curated endpoint matrix.  Only read-only requests."""
    cases: list[ProbeCase] = [
        # accounts / public config
        ProbeCase("account.status", "GET", "/account/status", note="Anonymous status works; account.uid absent => not logged in. With X-Yandex-Music-Client an extra `advertisement` field appears."),
        ProbeCase("account.about", "GET", "/account/about", note="Anonymous geo / subscription flags."),
        ProbeCase("account.settings", "GET", "/account/settings", note="Requires own account (401 anon)."),
        ProbeCase("account.experiments", "GET", "/account/experiments", note="Available anonymously but NOT recommended for a privacy-minimized client (AB experiments, 31 KB)."),
        ProbeCase("settings", "GET", "/settings", note="Anonymous billing/product settings; not needed by a minimal client."),
        ProbeCase("permission-alerts", "GET", "/permission-alerts", note="Anonymous; alerts array is empty in probe."),
        ProbeCase("rotor.account.status", "GET", "/rotor/account/status", note="Anonymous variant with skips/plus fields."),
        # search
        ProbeCase("search.all", "GET", "/search", params={"text": SEARCH_TEXT, "type": "all", "page": 0}, note="Largest composite search response; `best` is {type,result}."),
        ProbeCase("search.track", "GET", "/search", params={"text": SEARCH_TEXT, "type": "track", "page": 0}, note="Type-specific shape has no `best`."),
        ProbeCase("search.album", "GET", "/search", params={"text": SEARCH_TEXT, "type": "album", "page": 0}),
        ProbeCase("search.artist", "GET", "/search", params={"text": SEARCH_TEXT, "type": "artist", "page": 0}),
        ProbeCase("search.playlist", "GET", "/search", params={"text": SEARCH_TEXT, "type": "playlist", "page": 0}),
        ProbeCase("search.user", "GET", "/search", params={"text": SEARCH_TEXT, "type": "user", "page": 0}, note="No `users` block returned in probe; only meta."),
        ProbeCase("search.suggest", "GET", "/search/suggest", params={"part": SEARCH_TEXT}),
        ProbeCase("search.instant-mixed", "GET", "/search/instant/mixed", params=[("text", SEARCH_TEXT), ("type", "track"), ("type", "album"), ("page-size", 5)], note="Current API expects `type` (repeatable), not `types`."),
        # catalogue / home
        ProbeCase("feed", "GET", "/feed", note="Anonymous feed returns generic events + tracksToPlay; headline says not-logged-in-pretty."),
        ProbeCase("feed.wizard.is-passed", "GET", "/feed/wizard/is-passed", note="Auth only."),
        ProbeCase("landing3", "GET", "/landing3", params={"blocks": "chart"}, note="Anon => 400 validate (eitherUserId custom binder). Effectively needs auth; use /feed + /landing3/chart instead."),
        ProbeCase("landing3.chart", "GET", "/landing3/chart", note="Anonymous chart with 100 tracks."),
        ProbeCase("landing3.metatags", "GET", "/landing3/metatags"),
        ProbeCase("chart.albums", "GET", "/chart/albums", note="Album chart positions."),
        ProbeCase("genres", "GET", "/genres"),
        # albums / artists / tracks
        ProbeCase("album.with-tracks", "GET", f"/albums/{album_id}/with-tracks", note="Full album with volumes[][] of tracks."),
        ProbeCase("artist.brief-info", "GET", f"/artists/{artist_id}/brief-info", note="Everything the artist page needs."),
        ProbeCase("artist.info", "GET", f"/artists/{artist_id}/info", note="Bare object (no result/invocationInfo envelope)."),
        ProbeCase("artist.tracks", "GET", f"/artists/{artist_id}/tracks", params={"page": 0, "page-size": 10}),
        ProbeCase("artist.direct-albums", "GET", f"/artists/{artist_id}/direct-albums", params={"page": 0, "page-size": 10}),
        ProbeCase("track.get", "GET", f"/tracks/{track_id}", note="Returns a list with one Track."),
        ProbeCase("track.full-info", "GET", f"/tracks/{track_id}/full-info"),
        ProbeCase("track.similar", "GET", f"/tracks/{track_id}/similar"),
        ProbeCase("track.supplement", "GET", f"/tracks/{track_id}/supplement", note="Contains lyric metadata + maybe text."),
        ProbeCase("track.download-info", "GET", f"/tracks/{track_id}/download-info", note="Anonymous => mp3 128 kbps preview:true."),
        ProbeCase("availability.tracks", "GET", "/availability/tracks", params={"track-ids": track_id}),
        ProbeCase("tracks.batch-post", "POST", "/tracks", form=[("track-ids", track_id), ("track-ids", TRACK_ID_2), ("with-positions", "true")], note="Form-urlencoded; repeated ids or comma-separated both work."),
        ProbeCase("tracks.batch-get", "GET", "/tracks", params={"track-ids": f"{track_id},{TRACK_ID_2}", "with-positions": "true"}, note="GET batch also works."),
        ProbeCase("albums.batch-post", "POST", "/albums", form=[("album-ids", album_id), ("album-ids", ALBUM_ID_2)]),
        ProbeCase("artists.batch-post", "POST", "/artists", form=[("artist-ids", artist_id), ("artist-ids", ARTIST_ID_2)]),
        # playlists / likes (for a public user; authenticated requests use own uid)
        ProbeCase("user.playlists.kind", "GET", f"/users/{uid}/playlists/{kind}", note="Public playlist detail with tracks. For own playlists with token."),
        ProbeCase("user.playlists.list", "GET", f"/users/{uid}/playlists/list", note="No paging; heavy public example (1063 playlists / ~2 MB / ~5 s)."),
        ProbeCase("user.playlists.kinds-get", "GET", f"/users/{uid}/playlists", params={"kinds": kind}),
        ProbeCase("user.playlists.kinds-post", "POST", f"/users/{uid}/playlists", form=[("kinds", kind)], note="Reference uses POST for a list of kinds."),
        ProbeCase("playlists.get", "GET", "/playlists", params={"playlistIds": f"{uid}:{kind}"}, note="Shape: {playlists:[...]}."),
        ProbeCase("playlist.uuid", "GET", f"/playlist/{PUBLIC_PLAYLIST_UUID}", note="Playlist by playlistUuid; works anonymously for public playlists; same shape as /users/{uid}/playlists/{kind}."),
        ProbeCase("playlists.list-post", "POST", "/playlists/list", form=[("playlist-ids", f"{uid}:{kind}")], note="Shape: result is a list."),
        ProbeCase("likes.tracks", "GET", f"/users/{uid}/likes/tracks", note="Public likes readable by uid; own likes need token. Returns track refs {id,albumId,timestamp}."),
        ProbeCase("likes.albums", "GET", f"/users/{uid}/likes/albums", note="Public likes => [{id,timestamp}]."),
        ProbeCase("likes.artists", "GET", f"/users/{uid}/likes/artists", note="Public likes => full Artist objects."),
        ProbeCase("likes.playlists", "GET", f"/users/{uid}/likes/playlists", note="Public likes => [{playlist,timestamp}]."),
        ProbeCase("library.all-ids", "GET", "/library/all-ids", note="Auth only."),
        ProbeCase("collection.sync", "GET", "/collection/sync", note="GET is 405; POST would be auth-only (not probed)."),
        ProbeCase("pins", "GET", "/pins", note="Auth only."),
        ProbeCase("queues", "GET", "/queues", note="Auth only."),
        # rotor
        ProbeCase("rotor.stations.list", "GET", "/rotor/stations/list", params={"language": "ru"}, note="681 stations, ~2.37 MB; cache it."),
        ProbeCase("rotor.stations.dashboard", "GET", "/rotor/stations/dashboard", note="Recommended stations; works anon."),
        ProbeCase("rotor.station.info", "GET", f"/rotor/station/{STATION}/info", note="Works anon."),
        ProbeCase("rotor.station.tracks", "GET", f"/rotor/station/{STATION}/tracks", note="Anon => 400 validate 'Cannot build either user id'; needs token."),
        ProbeCase("rotor.session.new", "GET", "/rotor/session/new", params={"includeWaveModel": "false"}, note="Session creation is auth-only; check observed error."),
    ]
    return cases


def run_scan(client: Client, save: bool = True) -> int:
    cases = build_matrix(TRACK_ID, ALBUM_ID, ARTIST_ID, PUBLIC_UID, PUBLIC_KIND)
    # Signed requests need fresh params at call time.
    results: list[dict[str, Any]] = []
    info(f"scanning {len(cases)} read-only endpoints anonymously (token attached: {bool(client.token)})")
    for i, c in enumerate(cases, 1):
        params = c.params
        if c.id in ("track.get",) and isinstance(params, dict):
            params = dict(params)
        if c.id == "track.download-info":
            params = None
        if c.method == "GET" and c.path.endswith("/lyrics"):
            ts, sig = sign_lyrics(TRACK_ID)
            params = {"format": "TEXT", "timeStamp": ts, "sign": sig}
        if c.id == "get-file-info":
            ts, sig = sign_file_info(TRACK_ID, "nq", FILE_INFO_CODECS, "raw")
            params = {"ts": ts, "trackId": TRACK_ID, "quality": "nq", "codecs": ",".join(FILE_INFO_CODECS), "transports": "raw", "sign": sig}
        headers = dict(c.headers)
        r = client.request(c.method, c.path, params=params, form=c.form, headers=headers, path=True)
        entry: dict[str, Any] = {
            "id": c.id,
            "method": c.method,
            "path": c.path,
            "status": r.status,
            "ms": r.elapsed_ms,
            "bytes": len(r.body),
            "note": c.note,
        }
        if params and c.id not in ("track.download-info",):
            entry["params"] = sanitize(params)
        if r.status == 200:
            entry["ok"] = True
            try:
                body = r.json()
                if isinstance(body, dict):
                    entry["top_keys"] = sorted(body.keys())
                    res = body.get("result")
                    entry["result_type"] = type(res).__name__ if "result" in body else "bare"
                    if isinstance(res, list):
                        entry["result_count"] = len(res)
                    elif isinstance(res, dict):
                        entry["result_keys"] = sorted(res.keys())[:14]
                elif isinstance(body, list):
                    entry["top_keys"] = "list"
                    entry["result_count"] = len(body)
            except Exception:
                entry["result_type"] = "non-json"
        else:
            entry["error"] = describe_error(r.status, r.text)
            entry["verdict"] = (
                "auth-required" if r.status in (401, 403)
                else "needs-params-or-auth-binding" if r.status == 400
                else "method-not-allowed" if r.status == 405
                else "error"
            )
        results.append(entry)
        flag = "OK " if r.status == 200 else "ERR"
        info(f"  [{i:02d}/{len(cases)}] {flag} {r.status} {r.elapsed_ms:5d}ms {len(r.body):8d}B  {c.id}")
        if r.status != 200:
            info(f"          -> {entry.get('error')}")

    # Included out-of-band because it needs special signed params + desktop header.
    ts, sig = sign_file_info(TRACK_ID, "nq", FILE_INFO_CODECS, "raw")
    r = client.request(
        "GET",
        "/get-file-info",
        params={"ts": ts, "trackId": TRACK_ID, "quality": "nq", "codecs": ",".join(FILE_INFO_CODECS), "transports": "raw", "sign": sig},
        headers={"X-Yandex-Music-Client": DESKTOP_CLIENT_HEADER},
        path=True,
    )
    entry = {"id": "get-file-info", "method": "GET", "path": "/get-file-info", "status": r.status, "ms": r.elapsed_ms, "bytes": len(r.body), "note": "Signed desktop request; anonymous => quality 'preview' mp3 128. Real quality/lossless needs subscription + token."}
    if r.status == 200:
        try:
            di = (r.json().get("result") or {}).get("downloadInfo") or {}
            entry["downloadInfo"] = {k: ("<urls>" if k == "urls" else "<signed-url>" if k == "url" else di.get(k)) for k in ("trackId", "quality", "codec", "bitrate", "transport", "gain", "urls", "url")}
        except Exception:
            pass
    else:
        entry["error"] = describe_error(r.status, r.text)
    results.append(entry)

    # Signed lyrics call (documented separately because /tracks/{id}/lyrics is auth-only).
    ts, sig = sign_lyrics(TRACK_ID)
    r = client.get(f"/tracks/{TRACK_ID}/lyrics", params={"format": "TEXT", "timeStamp": ts, "sign": sig})
    results.append({
        "id": "track.lyrics",
        "method": "GET",
        "path": f"/tracks/{TRACK_ID}/lyrics",
        "status": r.status,
        "ms": r.elapsed_ms,
        "bytes": len(r.body),
        "note": "Valid HMAC timestamp+sign sent; anon => 401 not-authenticated. Lyrics need token.",
        "error": describe_error(r.status, r.text),
    })

    # Invalid-token behaviour (three representative endpoints).
    invalid = "invalid-token-for-probe"
    for cid, path in (("invalid-token.account-status", "/account/status"), ("invalid-token.feed", "/feed"), ("invalid-token.account-settings", "/account/settings")):
        r = client.request("GET", path, headers={"Authorization": f"OAuth {invalid}"}, path=True)
        results.append({"id": cid, "method": "GET", "path": path, "status": r.status, "ms": r.elapsed_ms, "bytes": len(r.body), "note": "Deliberately invalid OAuth token.", "error": describe_error(r.status, r.text)})
    # Malformed scheme is ignored and treated as anonymous.
    r = client.request("GET", "/account/status", headers={"Authorization": "Bearer invalid"}, path=True)
    results.append({"id": "malformed-bearer.account-status", "method": "GET", "path": "/account/status", "status": r.status, "ms": r.elapsed_ms, "bytes": len(r.body), "note": "Authorization: Bearer ... is ignored; behaves as anonymous (200)."})

    ok = [x for x in results if x["status"] == 200]
    summary = {
        "total": len(results),
        "http_200": len(ok),
        "http_401": sum(1 for x in results if x["status"] == 401),
        "http_400": sum(1 for x in results if x["status"] == 400),
        "http_403": sum(1 for x in results if x["status"] == 403),
        "http_405": sum(1 for x in results if x["status"] == 405),
        "http_other": sum(1 for x in results if x["status"] not in (200, 400, 401, 403, 405)),
        "latency_ms_200": {
            "min": min((x["ms"] for x in ok), default=None),
            "median": statistics.median([x["ms"] for x in ok]) if ok else None,
            "max": max((x["ms"] for x in ok), default=None),
        },
    }
    out = {
        "generated_at": utc_now(),
        "base_url": BASE_URL,
        "proxy": client.proxy,
        "token_attached": bool(client.token),
        "example_ids": {"track": TRACK_ID, "track2": TRACK_ID_2, "album": ALBUM_ID, "album2": ALBUM_ID_2, "artist": ARTIST_ID, "artist2": ARTIST_ID_2, "public_uid": PUBLIC_UID, "public_kind": PUBLIC_KIND, "station": STATION},
        "default_headers": {"User-Agent": DEFAULT_UA, "X-Yandex-Music-Client": CLIENT_HEADER},
        "summary": summary,
        "endpoints": results,
    }
    info("summary:", jd(summary))
    if save:
        dump_json(SAMPLE_DIR / "endpoint_matrix.json", out)
        info(f"saved -> {SAMPLE_DIR / 'endpoint_matrix.json'}")
    return 0


# ---------------------------------------------------------------------------
# Commands: stream / download-info verification
# ---------------------------------------------------------------------------

def _fetch_download_info(client: Client, track_id: str) -> tuple[HttpResult, list[dict[str, Any]]]:
    res = client.get(f"/tracks/{track_id}/download-info")
    items = []
    if res.status == 200:
        items = res.json().get("result") or []
    return res, items


def run_stream(client: Client, track_id: str, save: bool = True) -> int:
    """Resolve download-info -> XML -> signed direct URL -> ranged GET."""
    info(f"== stream chain for track {track_id} (anonymous) ==")
    track_res = client.get(f"/tracks/{track_id}")
    track_meta: dict[str, Any] = {}
    if track_res.status == 200:
        try:
            tr = (track_res.json().get("result") or [{}])[0]
            track_meta = {k: tr.get(k) for k in ("id", "title", "durationMs", "previewDurationMs", "available", "availableForPremiumUsers")}
            info("track:", jd(track_meta))
        except Exception:
            pass

    res, items = _fetch_download_info(client, track_id)
    info(f"GET /tracks/{track_id}/download-info -> {res.status} in {res.elapsed_ms} ms")
    if res.status != 200 or not items:
        warn("download-info failed:", res.status, describe_error(res.status, res.text))
        return 1
    item = items[0]
    sanitized_items = [{k: ("<download-info URL>" if k == "downloadInfoUrl" else v) for k, v in it.items()} for it in items]
    info("items:", jd(sanitized_items))
    di_url = item.get("downloadInfoUrl")
    if not di_url:
        return 1
    info(f"downloadInfoUrl host={urllib.parse.urlparse(di_url).netloc} path_prefix={urllib.parse.urlparse(di_url).path[:36]}… len={len(di_url)}")

    # Absolute URL on purpose (do NOT prefix BASE_URL).  If a token is attached
    # to this client it is sent to api.music.yandex.net only; the stream host
    # below is fetched with anonymous_headers=True.
    xml_res = client.request("GET", di_url)
    xml = xml_res.body
    info(f"GET downloadInfoUrl -> {xml_res.status} in {xml_res.elapsed_ms} ms, {len(xml)} bytes, ct={xml_res.header('Content-Type')}")
    if xml_res.status != 200:
        warn("XML fetch failed:", xml_res.status, xml_res.text[:200])
        return 1
    fields: dict[str, str] = {}
    for tag in ("host", "path", "ts", "s"):
        m = re.search(rf"<{tag}>(.*?)</{tag}>".encode(), xml, re.S)
        fields[tag] = m.group(1).decode() if m else ""
    if not all(fields.values()):
        warn("XML missing fields; tags present:", re.findall(rb"<([a-zA-Z]+)>", xml))
        return 1
    sign = hashlib.md5((STREAM_SALT + fields["path"][1:] + fields["s"]).encode()).hexdigest()
    direct = f"https://{fields['host']}/get-mp3/{sign}/{fields['ts']}{fields['path']}"
    info(f"derived direct URL: scheme=https host={fields['host']} path_prefix=/get-mp3/<md5>/… len={len(direct)}")

    # Fetch only the first 2 KiB.  Use a bare request so the OAuth token (if
    # any) is never forwarded to the stream host.
    stream_res = client.request(
        "GET",
        direct,
        headers={"User-Agent": DEFAULT_UA, "Range": "bytes=0-2047", "Accept-Encoding": "identity"},
        anonymous_headers=True,
    )
    final = urllib.parse.urlparse(stream_res.final_url)
    content_range = stream_res.header("Content-Range") or ""
    total = None
    m = re.search(r"/(\d+)$", content_range)
    if m:
        total = int(m.group(1))
    magic = stream_res.body[:16]
    info(
        f"GET direct (Range 0-2047) -> {stream_res.status} in {stream_res.elapsed_ms} ms, ct={stream_res.header('Content-Type')}, "
        f"content-range={content_range!r}, bytes={len(stream_res.body)}, final_host={final.netloc}"
    )
    info(f"first16 hex={magic.hex()} id3={magic[:3] == b'ID3'}")

    preview_seconds = round(total * 8 / 1000 / item.get("bitrateInKbps", 128), 2) if total else None
    out = {
        "generated_at": utc_now(),
        "track": track_meta,
        "download_info": {
            "status": res.status,
            "ms": res.elapsed_ms,
            "items": sanitized_items,
        },
        "download_info_xml": {
            "status": xml_res.status,
            "ms": xml_res.elapsed_ms,
            "bytes": len(xml),
            "tags": ["host", "path", "ts", "s"],
            "host": fields["host"],
            "path_len": len(fields["path"]),
            "ts_len": len(fields["ts"]),
            "s_len": len(fields["s"]),
        },
        "direct_link_derivation": {
            "formula": "md5('XGRlBW9FXlekgbPrRHuSiA' + path[1:] + s); url = https://{host}/get-mp3/{md5}/{ts}{path}",
            "md5_len": 32,
            "url_len": len(direct),
        },
        "direct_get": {
            "status": stream_res.status,
            "ms": stream_res.elapsed_ms,
            "content_type": stream_res.header("Content-Type"),
            "content_length_header": stream_res.header("Content-Length"),
            "content_range": content_range,
            "accept_ranges": stream_res.header("Accept-Ranges"),
            "body_bytes": len(stream_res.body),
            "first16_hex": magic.hex(),
            "looks_like_id3": magic[:3] == b"ID3",
            "final_host": final.netloc,
            "final_route_prefix": final.path.split("?")[0].split("ysign1=")[0] if "/music-v2/" in final.path else "<redacted>",
            "redirected": final.netloc != fields["host"],
        },
        "observations": {
            "preview_flag": item.get("preview"),
            "codec": item.get("codec"),
            "bitrateInKbps": item.get("bitrateInKbps"),
            "total_bytes": total,
            "approx_seconds_at_bitrate": preview_seconds,
            "track_durationMs": track_meta.get("durationMs"),
            "anonymous_download_info_all_preview": all(it.get("preview") for it in items),
            "note": "Anonymous download-info gave preview:true mp3 128 kbps, ~30 s (481115 bytes) in this probe; a full track was NOT available without auth. Direct links are tokenized; do not log or persist them. Per reference docstring they expire after about one minute (not re-tested here).",
        },
    }
    if save:
        dump_json(SAMPLE_DIR / "stream_direct_info.json", out)
        info(f"saved -> {SAMPLE_DIR / 'stream_direct_info.json'}")
    return 0 if stream_res.status in (200, 206) else 1


# ---------------------------------------------------------------------------
# Commands: anonymous preview survey
# ---------------------------------------------------------------------------

def run_preview_survey(client: Client, count: int = 12, save: bool = True) -> int:
    """Check whether anonymous download-info ever yields non-preview tracks."""
    feed = client.get("/feed")
    if feed.status != 200:
        warn("feed failed:", feed.status, describe_error(feed.status, feed.text))
        return 1
    days = feed.json()["result"].get("days") or []
    tracks = (days[0].get("tracksToPlay") or [])[:count] if days else []
    rows: list[dict[str, Any]] = []
    info(f"surveying anonymous download-info for {len(tracks)} feed tracks")
    for t in tracks:
        tid = str(t.get("id"))
        r = client.get(f"/tracks/{tid}/download-info")
        ent: dict[str, Any] = {"trackId": tid, "title": t.get("title"), "available": t.get("available"), "availableForPremiumUsers": t.get("availableForPremiumUsers")}
        if r.status == 200:
            items = r.json().get("result") or []
            ent["itemsCount"] = len(items)
            ent["preview"] = [it.get("preview") for it in items]
            ent["codec"] = [it.get("codec") for it in items]
            ent["bitrateInKbps"] = [it.get("bitrateInKbps") for it in items]
        else:
            ent["status"] = r.status
            ent["error"] = describe_error(r.status, r.text)
        rows.append(ent)
        info(f"  {tid:10s} preview={ent.get('preview')} codec={ent.get('codec')} bitrate={ent.get('bitrateInKbps')}")
    preview_true = sum(1 for x in rows if x.get("preview") == [True])
    out = {
        "generated_at": utc_now(),
        "method": "GET /feed -> take day[0].tracksToPlay[:N] -> GET /tracks/{id}/download-info anonymously",
        "sampled": len(rows),
        "all_items_preview_true": preview_true,
        "any_non_preview": any(x.get("preview") and x.get("preview") != [True] for x in rows),
        "rows": rows,
        "conclusion": "Every anonymous download-info in this sample was a single mp3 128 kbps preview:true item. Anonymous users get ~30 s previews, not full tracks.",
    }
    info(f"preview:true {preview_true}/{len(rows)}")
    if save:
        dump_json(SAMPLE_DIR / "preview_survey.json", out)
        info(f"saved -> {SAMPLE_DIR / 'preview_survey.json'}")
    return 0


# ---------------------------------------------------------------------------
# Commands: rate limit / geo
# ---------------------------------------------------------------------------

def run_rate(client: Client, status_count: int = 20, search_count: int = 10, download_count: int = 6, save: bool = True) -> int:
    suites: list[dict[str, Any]] = []

    def burst(label: str, count: int, fn: Any) -> dict[str, Any]:
        rows = []
        for i in range(count):
            r = fn(i)
            rows.append({"status": r.status, "ms": r.elapsed_ms})
            if r.status != 200:
                warn(f"  {label} non-200 at {i}: {r.status} {describe_error(r.status, r.text)}")
        statuses: dict[str, int] = {}
        for row in rows:
            statuses[str(row["status"])] = statuses.get(str(row["status"]), 0) + 1
        ms = [row["ms"] for row in rows]
        entry = {
            "label": label,
            "requests": count,
            "statuses": statuses,
            "latency_ms": {"min": min(ms), "median": statistics.median(ms), "max": max(ms)},
        }
        info(f"  {label}: {statuses}  ms min/med/max = {min(ms)}/{statistics.median(ms):g}/{max(ms)}")
        return entry

    info("== burst tests (sequential, no sleep) ==")
    suites.append(burst("/account/status", status_count, lambda i: client.get("/account/status")))
    suites.append(burst("/search?type=track", search_count, lambda i: client.get("/search", params={"text": f"probe{i}", "type": "track", "page": 0})))
    suites.append(burst(f"/tracks/{TRACK_ID}/download-info", download_count, lambda i: client.get(f"/tracks/{TRACK_ID}/download-info")))

    geo: dict[str, Any] = {}
    try:
        ipr = client.request("GET", "https://ipinfo.io/json", headers={"User-Agent": "curl/8", "Accept": "application/json"}, anonymous_headers=True, timeout=20)
        if ipr.status == 200:
            d = ipr.json()
            geo["ipinfo_observed_by_proxy"] = {k: d.get(k) for k in ("country", "region", "city", "org")}
    except Exception as exc:
        geo["ipinfo_error"] = str(exc)

    acct = client.get("/account/status")
    if acct.status == 200:
        try:
            a = acct.json()["result"]["account"]
            geo["yandex_account_status"] = {k: a.get(k) for k in ("region", "regionCode", "serviceAvailable")}
        except Exception:
            pass
    about = client.get("/account/about")
    if about.status == 200:
        try:
            geo["yandex_account_about"] = {k: about.json()["result"].get(k) for k in ("geoRegionIso", "userSessionRegionIso", "serviceAvailable")}
        except Exception:
            pass

    out = {
        "generated_at": utc_now(),
        "base_url": BASE_URL,
        "proxy": client.proxy,
        "suites": suites,
        "geo": geo,
        "observations": "No HTTP 429, no CAPTCHA, no Retry-After/rate-limit headers observed in this modest burst (36 requests in the recorded run). This is not a guarantee; label requests with a real User-Agent and keep concurrency low. Proxy exit node was reported as FI by ipinfo.io while Yandex returned regionCode=ru and serviceAvailable=true, i.e. no geo block was hit.",
    }
    info("geo:", jd(geo))
    if save:
        dump_json(SAMPLE_DIR / "rate_limit.json", out)
        info(f"saved -> {SAMPLE_DIR / 'rate_limit.json'}")
    return 0


# ---------------------------------------------------------------------------
# Commands: OAuth
# ---------------------------------------------------------------------------

def _oauth_post(client: Client, path: str, form: Mapping[str, str]) -> HttpResult:
    return client.request("POST", f"{OAUTH_BASE}{path}", form=form, headers={"Accept": "application/json"}, anonymous_headers=True)


def run_device_code(client: Client, device_name: str, mask_codes: bool, save: bool = True) -> int:
    cid, _ = load_oauth_credentials()
    device_id = "".join(secrets.choice(string.ascii_letters + string.digits) for _ in range(10))
    form = {"client_id": cid, "device_id": device_id, "device_name": device_name}
    r = _oauth_post(client, "/device/code", form)
    info(f"POST https://oauth.yandex.ru/device/code -> {r.status} in {r.elapsed_ms} ms")
    if r.status != 200:
        warn("body:", describe_error(r.status, r.text))
        return 1
    try:
        data = r.json()
    except Exception:
        warn("non-JSON body:", r.text[:300])
        return 1
    # Only whitelisted metadata is ever persisted; actual codes are placeholders.
    safe = {
        "generated_at": utc_now(),
        "endpoint": "POST https://oauth.yandex.ru/device/code",
        "request_form_fields": ["client_id", "device_id", "device_name"],
        "status": r.status,
        "ms": r.elapsed_ms,
        "response_keys": sorted(data.keys()),
        "expires_in": data.get("expires_in"),
        "interval": data.get("interval"),
        "verification_url": data.get("verification_url"),
        "device_code": f"<redacted; {len(str(data.get('device_code', '')))} chars>",
        "user_code": f"<redacted; {len(str(data.get('user_code', '')))} chars>",
        "client_id": "<public Android client id; withheld from samples>",
    }
    info("  verification_url:", data.get("verification_url"))
    info("  expires_in:", data.get("expires_in"), " interval:", data.get("interval"))
    if mask_codes:
        info(f"  user_code: <redacted; {len(str(data.get('user_code', '')))} chars>")
        info(f"  device_code: <redacted; {len(str(data.get('device_code', '')))} chars>")
    else:
        info("  user_code:", data.get("user_code"))
        info("  device_code (secret — keep out of logs; use for poll):", data.get("device_code"))
    info("  NOTE: no login was completed. This code expires; do not share it.")
    if save:
        dump_json(SAMPLE_DIR / "oauth_device_code.json", safe)
        info(f"saved sanitized metadata -> {SAMPLE_DIR / 'oauth_device_code.json'}")
    return 0


def run_poll(client: Client, code: str, mask: bool = True) -> int:
    """One single token poll.  Never loops and never prints/saves a token."""
    cid, csec = load_oauth_credentials()
    if not code:
        warn("no device code supplied (pass --code or set YM_DEVICE_CODE)")
        return 2
    r = _oauth_post(client, "/token", {"grant_type": "device_code", "code": code, "client_id": cid, "client_secret": csec})
    info(f"POST https://oauth.yandex.ru/token -> {r.status} in {r.elapsed_ms} ms")
    try:
        data = r.json()
    except Exception:
        warn("non-JSON body:", r.text[:300])
        return 1
    if isinstance(data, dict) and data.get("access_token"):
        # Should only happen after a human approved the code in a browser.
        info("TOKEN RECEIVED — NOT printed and NOT saved by this probe.")
        info(jd({"status": "token_received", "token_type": data.get("token_type"), "expires_in": data.get("expires_in"), "refresh_token_present": bool(data.get("refresh_token"))}))
        return 0
    sanitized = {k: v for k, v in data.items() if k in ("error", "error_description")}
    info("body:", jd(sanitized))
    return 1


def run_oauth_url(client: Client, probe: bool, redirect_uri: str | None, save: bool = True) -> int:
    cid, _ = load_oauth_credentials()
    base = f"{OAUTH_BASE}/authorize?response_type=token&client_id={cid}"
    if redirect_uri:
        base += "&redirect_uri=" + urllib.parse.quote(redirect_uri, safe="")
    info("Browser implicit-flow URL (token returned in URL fragment after login):")
    info("  " + base)
    info("Original app template (from UTF-16 app strings):")
    info("  {oauth}/authorize?response_type=token&client_id={client_id}&redirect_uri={redirect_uri}&force_confirm={force_confirm}&language={language}")
    info("  Exact redirect_uri used by the original app was not recovered; omit it to use the client's registered default.")
    out: dict[str, Any] = {
        "generated_at": utc_now(),
        "implicit_url_template": "https://oauth.yandex.ru/authorize?response_type=token&client_id=<public_client_id>[&redirect_uri=<uri>][&force_confirm=true][&language=ru]",
        "app_string_template": "{0}authorize?response_type=token&client_id={1}&redirect_uri={2}&force_confirm={3}&language={4}",
        "note": "WebView flow: intercept navigation; on successful login the access token is in the URL fragment (#access_token=...). Requires login and a registered redirect URI; NOT verified end-to-end. Device Flow is preferred.",
    }
    if probe:
        ua = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36"
        r = client.request("GET", base, headers={"User-Agent": ua, "Accept": "text/html,application/xhtml+xml"}, anonymous_headers=True, timeout=30)
        text = r.text
        m = re.search(r"<title[^>]*>(.*?)</title>", text, re.S | re.I)
        final = urllib.parse.urlparse(r.final_url)
        out["probe"] = {
            "status": r.status,
            "ms": r.elapsed_ms,
            "final_host": final.netloc,
            "final_path": final.path,
            "final_url_retpath_has_authorize": "authorize" in r.final_url,
            "content_type": r.header("Content-Type"),
            "html_bytes": len(r.body),
            "title": (m.group(1).strip() if m else None),
            "contains_login_form_indicators": any(x in text.lower() for x in ("passport", "login", "password")),
            "contains_invalid_client": "invalid_client" in text.lower(),
            "note": "Redirects to passport.yandex.ru login page. Token redirect behaviour after login was NOT tested (would require completing login).",
        }
        info("probe:", jd(out["probe"]))
    if save:
        dump_json(SAMPLE_DIR / "oauth_web_probe.json", out)
        info(f"saved -> {SAMPLE_DIR / 'oauth_web_probe.json'}")
    return 0


# ---------------------------------------------------------------------------
# Commands: curated sanitized samples
# ---------------------------------------------------------------------------

def _ok(res: HttpResult) -> Any:
    if res.status != 200:
        raise RuntimeError(f"HTTP {res.status}: {describe_error(res.status, res.text)}")
    return res.json()


def run_samples(client: Client) -> int:
    SAMPLE_DIR.mkdir(parents=True, exist_ok=True)
    errors: list[str] = []

    def attempt(name: str, fn: Any) -> None:
        try:
            fn()
            info(f"  sample {name}: ok")
        except Exception as exc:  # keep going, report at end
            errors.append(f"{name}: {exc}")
            warn(f"  sample {name}: FAILED - {exc}")

    # --- account / public config -----------------------------------------
    def s_account() -> None:
        with_h = _ok(client.get("/account/status"))
        r = client.request("GET", BASE_URL + "/account/status", headers={}, anonymous_headers=True)
        without_h = _ok(r)
        dump_json(SAMPLE_DIR / "account_status_variants.json", {
            "_note": "Anonymous /account/status. With X-Yandex-Music-Client an `advertisement` key is added; without it only account+permissions. No uid => not logged in.",
            "with_default_headers": with_h,
            "without_any_headers": without_h,
        })
        dump_json(SAMPLE_DIR / "account_about_anon.json", {"_note": "Anonymous geo/subscription flags.", "data": _ok(client.get("/account/about"))})

    def s_search() -> None:
        res = _ok(client.get("/search", params={"text": SEARCH_TEXT, "type": "all", "page": 0}))["result"]
        blocks = {k: _count_block(res.get(k)) for k in ("tracks", "albums", "artists", "playlists", "podcasts", "podcast_episodes")}
        summary = {
            "_note": "Trimmed /search?type=all response (lists cut to 1-2 examples). Full per-type shapes are identical.",
            "result": {
                "misspellCorrected": res.get("misspellCorrected"),
                "nocorrect": res.get("nocorrect"),
                "searchRequestId": "<ephemeral>",
                "text": res.get("text"),
                "best": res.get("best"),
                "blocks": blocks,
                "examples": {
                    "tracks": (res.get("tracks", {}).get("results") or [])[:2],
                    "albums": (res.get("albums", {}).get("results") or [])[:1],
                    "artists": (res.get("artists", {}).get("results") or [])[:1],
                    "playlists": (res.get("playlists", {}).get("results") or [])[:1],
                    "podcasts": (res.get("podcasts", {}).get("results") or [])[:1],
                },
            },
        }
        dump_json(SAMPLE_DIR / "search_all_summary.json", summary)

        types_out: dict[str, Any] = {"_note": "Top-level shape differs by `type`: type-specific searches have no `best`, and `user` returned no `users` block in the probe."}
        for typ in ("track", "album", "artist", "playlist", "user", "podcast"):
            body = _ok(client.get("/search", params={"text": SEARCH_TEXT, "type": typ, "page": 0}))["result"]
            block = None
            for k in ("tracks", "albums", "artists", "playlists", "podcasts", "users"):
                if isinstance(body.get(k), dict):
                    block = {"key": k, **_count_block(body[k]), "first": (body[k].get("results") or [])[:1]}
                    break
            types_out[typ] = {"top_keys": sorted(body.keys()), "type": body.get("type"), "page": body.get("page"), "perPage": body.get("perPage"), "text": body.get("text"), "block": block}
        dump_json(SAMPLE_DIR / "search_by_type_summary.json", types_out)

        sug = _ok(client.get("/search/suggest", params={"part": SEARCH_TEXT}))["result"]
        dump_json(SAMPLE_DIR / "search_suggest_summary.json", {"_note": "Trimmed suggestions (best + first 4).", "result": {"best": sug.get("best"), "total": len(sug.get("suggestions") or []), "suggestions": (sug.get("suggestions") or [])[:4]}})

        im = _ok(client.get("/search/instant/mixed", params=[("text", SEARCH_TEXT), ("type", "track"), ("type", "album"), ("page-size", 5)]))["result"]
        dump_json(SAMPLE_DIR / "search_instant_mixed_summary.json", {"_note": "Instant mixed search: `type` must be repeated; result items are tagged unions {type, track|album|artist|playlist|...}. Results trimmed to 3.", "result": {**{k: im.get(k) for k in ("searchRequestId", "text", "misspellCorrected", "lastPage", "perPage", "responseType")}, "filters": im.get("filters"), "resultsCount": len(im.get("results") or []), "results": (im.get("results") or [])[:3]}})

    def s_feed() -> None:
        res = _ok(client.get("/feed"))["result"]
        days_out = []
        for day in (res.get("days") or []):
            events = []
            for ev in (day.get("events") or []):
                item = {k: ev.get(k) for k in ("id", "type", "typeForFrom", "title", "message") if k in ev}
                for key in ("tracks", "albums", "playlists"):
                    if ev.get(key) is not None:
                        item[key + "Count"] = len(ev.get(key) or [])
                        item[key] = (ev.get(key) or [])[:2]
                events.append(item)
            days_out.append({
                "day": day.get("day"),
                "events": events,
                "tracksToPlayCount": len(day.get("tracksToPlay") or []),
                "tracksToPlay": (day.get("tracksToPlay") or [])[:2],
                "tracksToPlayWithAdsCount": len(day.get("tracksToPlayWithAds") or []),
                "tracksToPlayWithAds": (day.get("tracksToPlayWithAds") or [])[:2],
            })
        dump_json(SAMPLE_DIR / "feed_summary.json", {"_note": "Anonymous /feed: generic content (headline notification says not-logged-in-pretty); events include tracks/albums/notification; lists trimmed to 2 examples.", "result": {"canGetMoreEvents": res.get("canGetMoreEvents"), "pumpkin": res.get("pumpkin"), "isWizardPassed": res.get("isWizardPassed"), "generatedPlaylists": res.get("generatedPlaylists"), "headlines": res.get("headlines"), "today": res.get("today"), "days": days_out}})

    def s_landing_chart() -> None:
        res = _ok(client.get("/landing3/chart"))["result"]
        c = res.get("chart") or {}
        meta_keys = ("owner", "playlistUuid", "available", "uid", "kind", "title", "revision", "snapshot", "trackCount", "visibility", "collective", "created", "modified", "durationMs", "cover", "ogImage", "tags", "likesCount")
        dump_json(SAMPLE_DIR / "landing3_chart_summary.json", {"_note": "GET /landing3/chart works anonymously; result.chart is a playlist whose tracks are chart entries {id, track, timestamp, playCount, chart, recent}. First 2 entries kept.", "result": {**{k: res.get(k) for k in ("id", "type", "typeForFrom", "title", "chartDescription", "menu")}, "chart": {**{k: c.get(k) for k in meta_keys if k in c}, "tracksCount": len(c.get("tracks") or []), "tracks": (c.get("tracks") or [])[:2]}}})

        ca = _ok(client.get("/chart/albums"))["result"]
        dump_json(SAMPLE_DIR / "chart_albums_summary.json", {"_note": "Album chart: chartPositions[] = {album, chartPosition}; first 2 kept.", "result": {**{k: ca.get(k) for k in ("chartType", "typeForFrom", "title", "description", "backgroundImageUrl", "backgroundVideoUrl", "backgroundVideoId") if k in ca}, "positionsCount": len(ca.get("chartPositions") or []), "chartPositions": (ca.get("chartPositions") or [])[:2]}})

        g = _ok(client.get("/genres"))["result"]
        dump_json(SAMPLE_DIR / "genres_summary.json", {"_note": "36 genres; first 2 shown in full.", "total": len(g), "items": g[:2]})

    def s_album_artist() -> None:
        al = _ok(client.get(f"/albums/{ALBUM_ID}/with-tracks"))["result"]
        meta_keys = [k for k in al.keys() if k not in ("volumes", "artists", "pager")]
        dump_json(SAMPLE_DIR / "album_with_tracks_summary.json", {"_note": "Album with volumes[][] of tracks; volumes trimmed to first 2 tracks each. Album has artists[] embedded (no extra call needed).", "result": {**{k: al.get(k) for k in meta_keys}, "artists": (al.get("artists") or [])[:2], "volumesCount": len(al.get("volumes") or []), "volumeSizes": [len(v) for v in (al.get("volumes") or [])], "volumes": [[t for t in (v or [])[:2]] for v in (al.get("volumes") or [])], "pager": al.get("pager")}})

        bi = _ok(client.get(f"/artists/{ARTIST_ID}/brief-info"))["result"]
        list_counts_ = list_counts(bi)
        dump_json(SAMPLE_DIR / "artist_brief_info_summary.json", {"_note": "Artist page from one call: artist, albums, popularTracks, similarArtists; list fields counted and trimmed.", "result": {"artist": bi.get("artist"), "list_counts": list_counts_, "albums": (bi.get("albums") or [])[:2], "popularTracks": (bi.get("popularTracks") or [])[:2], "similarArtists": (bi.get("similarArtists") or [])[:2], "lastReleaseIds": bi.get("lastReleaseIds"), "hasTrailer": bi.get("hasTrailer")}})

        ainfo = _ok(client.get(f"/artists/{ARTIST_ID}/info"))
        dump_json(SAMPLE_DIR / "artist_info.json", {"_note": "Bare object (no result envelope).", "data": ainfo})

        at = _ok(client.get(f"/artists/{ARTIST_ID}/tracks", params={"page": 0, "page-size": 10}))["result"]
        dump_json(SAMPLE_DIR / "artist_tracks_summary.json", {"_note": "Paged artist tracks; tracks trimmed to 2.", "result": {"pager": at.get("pager"), "tracksCount": len(at.get("tracks") or []), "tracks": (at.get("tracks") or [])[:2]}})

    def s_playlists_likes() -> None:
        pd = _ok(client.get(f"/users/{PUBLIC_UID}/playlists/{PUBLIC_KIND}"))["result"]
        meta = _trim_playlist_meta(pd)
        dump_json(SAMPLE_DIR / "playlist_detail_summary.json", {"_note": "Public playlist detail. tracks[] entries are {id, originalIndex, timestamp, track, recent, originalShuffleIndex}; first 3 kept. For a private/own playlist the same endpoint is used with the own uid + token.", "result": {**meta, "owner": pd.get("owner"), "tracksCount": len(pd.get("tracks") or []), "tracks": (pd.get("tracks") or [])[:3], "pager": pd.get("pager")}})

        pl = _ok(client.get(f"/users/{PUBLIC_UID}/playlists/list"))["result"]
        dump_json(SAMPLE_DIR / "user_playlists_list_summary.json", {"_note": "Public user playlist list is huge and unpaged: 1063 playlists / 1.98 MB in ~5 s in this probe. Only first 2 kept. Avoid on startup for accounts with many playlists.", "count": len(pl), "first2": pl[:2]})

        batch = _ok(client.get("/playlists", params={"playlistIds": f"{PUBLIC_UID}:{PUBLIC_KIND}"}))["result"]
        dump_json(SAMPLE_DIR / "playlists_batch_summary.json", {"_note": "GET /playlists?playlistIds=uid:kind -> {playlists:[...]}. POST /playlists/list returns a bare list instead (verified 200).", "resultKeys": sorted(batch.keys()), "count": len(batch.get("playlists") or []), "first": (batch.get("playlists") or [])[:1]})

        lt = _ok(client.get(f"/users/{PUBLIC_UID}/likes/tracks"))["result"]
        lib = lt.get("library") or {}
        refs = lib.get("tracks") or []
        dump_json(SAMPLE_DIR / "likes_tracks_summary.json", {"_note": "Public user's liked tracks: only refs {id, albumId, timestamp} are returned; fetch metadata with POST /tracks. For the logged-in user use own uid + token.", "result": {"library": {"uid": lib.get("uid"), "revision": lib.get("revision"), "playlistUuid": lib.get("playlistUuid"), "tracksCount": len(refs), "tracks": refs[:5]}}})

        ids = [str(t["id"]) for t in refs[:3]]
        bres = _ok(client.post_form("/tracks", form=[("track-ids", i) for i in ids] + [("with-positions", "true")]))["result"]
        dump_json(SAMPLE_DIR / "likes_tracks_batch_fetch.json", {"_note": "POST /tracks with ids taken from likes. `track-ids` can be repeated or comma-separated; JSON body is rejected (400); form-urlencoded required. First 2 tracks kept.", "request": {"method": "POST", "path": "/tracks", "content_type": "application/x-www-form-urlencoded", "fields": {"track-ids": ids, "with-positions": "true"}}, "returned": len(bres), "tracks": bres[:2]})

        la = _ok(client.get(f"/users/{PUBLIC_UID}/likes/albums"))["result"]
        lart = _ok(client.get(f"/users/{PUBLIC_UID}/likes/artists"))["result"]
        lp = _ok(client.get(f"/users/{PUBLIC_UID}/likes/playlists"))["result"]
        dump_json(SAMPLE_DIR / "likes_other_summary.json", {"_note": "Public user's liked albums/artists/playlists. albums => [{id,timestamp}]; artists => full Artist[]; playlists => [{playlist, timestamp}] (playlist trimmed).", "albums": {"count": len(la), "first3": la[:3]}, "artists": {"count": len(lart), "first": lart[:1]}, "playlists": {"count": len(lp), "first": [{"timestamp": lp[0].get("timestamp"), "playlist": _trim_playlist_meta(lp[0].get("playlist") or {})}] if lp else []}})

    def s_rotor() -> None:
        db = _ok(client.get("/rotor/stations/dashboard"))["result"]
        dump_json(SAMPLE_DIR / "rotor_dashboard_summary.json", {"_note": "Anonymous dashboard: 4 StationResult entries with nested station.id {type,tag}. Station route id = '<type>:<tag>' (e.g. genre:allrock). Tracks are NOT included; anon track generation needs auth.", "result": db})

        sl = client.get("/rotor/stations/list", params={"language": "ru"})
        arr = _ok(sl)["result"]
        ids = [f"{x['station']['id']['type']}:{x['station']['id']['tag']}" for x in arr if isinstance(x.get("station", {}).get("id"), dict)]
        dump_json(SAMPLE_DIR / "rotor_stations_list_summary.json", {"_note": f"/rotor/stations/list is heavy: {len(arr)} stations, {len(sl.body)} bytes, {sl.elapsed_ms} ms. Cache/trim on the client. First 2 entries kept; route ids listed.", "count": len(arr), "bytes": len(sl.body), "ms": sl.elapsed_ms, "routeIdsFirst20": ids[:20], "first2": arr[:2]})

        si = _ok(client.get(f"/rotor/station/{STATION}/info"))["result"]
        dump_json(SAMPLE_DIR / "rotor_station_info_summary.json", {"_note": "Station info works anonymously; result is a list. Track generation needs auth.", "result": si})

    def s_tracks_download() -> None:
        tr = _ok(client.get(f"/tracks/{TRACK_ID}"))["result"]
        dump_json(SAMPLE_DIR / "track_get_summary.json", {"_note": "GET /tracks/{id} returns a list with one full Track (artists[], albums[], coverUri, lyricsInfo, availability flags).", "resultCount": len(tr), "track": tr[0] if tr else None})

        batch = _ok(client.post_form("/tracks", form=[("track-ids", TRACK_ID), ("track-ids", TRACK_ID_2), ("with-positions", "true")]))["result"]
        dump_json(SAMPLE_DIR / "tracks_batch_summary.json", {"_note": "POST /tracks with repeated track-ids + with-positions=true; returns full tracks. GET /tracks?track-ids=a,b&with-positions=true also works.", "resultCount": len(batch), "tracks": batch[:2]})

        di = _ok(client.get(f"/tracks/{TRACK_ID}/download-info"))["result"]
        dump_json(SAMPLE_DIR / "download_info.json", {"_note": "Anonymous download-info: one item, preview:true, mp3 128 kbps. downloadInfoUrl is a signed, short-lived URL (redacted). Follow it -> XML -> md5 -> direct URL; see stream_direct_info.json.", "result": di})

        ts, sig = sign_file_info(TRACK_ID, "nq", FILE_INFO_CODECS, "raw")
        fi = client.request("GET", "/get-file-info", params={"ts": ts, "trackId": TRACK_ID, "quality": "nq", "codecs": ",".join(FILE_INFO_CODECS), "transports": "raw", "sign": sig}, headers={"X-Yandex-Music-Client": DESKTOP_CLIENT_HEADER}, path=True)
        if fi.status == 200:
            di2 = (fi.json().get("result") or {}).get("downloadInfo") or {}
            dump_json(SAMPLE_DIR / "file_info_signed_anon_preview.json", {"_note": "Signed desktop /get-file-info without token returns quality 'preview' mp3 128 (downloadInfo.url/urls redacted). With token+subscription this is the endpoint for lossless/hq; not verified live.", "response": {"result": {"downloadInfo": {k: ("<redacted-urls>" if k == "urls" else "<redacted-signed-download-url>" if k == "url" else di2.get(k)) for k in ("trackId", "quality", "codec", "bitrate", "transport", "gain", "urls", "url")}}}})
        else:
            dump_json(SAMPLE_DIR / "file_info_signed_anon_preview.json", {"_note": "unexpected status", "status": fi.status, "error": describe_error(fi.status, fi.text)})

        ts, sig = sign_lyrics(TRACK_ID)
        ly = client.get(f"/tracks/{TRACK_ID}/lyrics", params={"format": "TEXT", "timeStamp": ts, "sign": sig})
        dump_json(SAMPLE_DIR / "lyrics_anon_401.json", {"_note": "Valid HMAC timestamp+sign were sent; lyrics still require an OAuth token (401 not-authenticated). Response shape per reference: {downloadUrl, lyricId, externalLyricId, writers, major}; actual lyrics text is fetched from downloadUrl. NOT verified live.", "status": ly.status, "error": describe_error(ly.status, ly.text)})

        # Error shapes (collected from probes).
        e1 = client.get("/account/settings")
        e2 = client.get("/library/all-ids")
        e3 = client.request("GET", "/account/status", headers={"Authorization": "OAuth invalid-token-for-probe"}, path=True)
        e4 = client.get("/rotor/station/genre:allrock/tracks")
        dump_json(SAMPLE_DIR / "error_shapes.json", {"_note": "Observed error envelopes for common failures.", "missing_auth_401": {"status": e1.status, "body": _safe_json(e1)}, "library_401": {"status": e2.status, "body": _safe_json(e2)}, "invalid_oauth_token_401": {"status": e3.status, "body": _safe_json(e3)}, "rotor_tracks_anon_400": {"status": e4.status, "body": _safe_json(e4)}})

    def _safe_json(r: HttpResult) -> Any:
        try:
            return r.json()
        except Exception:
            return {"raw": r.text[:300]}

    attempt("account", s_account)
    attempt("search", s_search)
    attempt("feed", s_feed)
    attempt("landing/chart", s_landing_chart)
    attempt("album/artist", s_album_artist)
    attempt("playlists/likes", s_playlists_likes)
    attempt("rotor", s_rotor)
    attempt("tracks/download", s_tracks_download)

    if errors:
        warn(f"{len(errors)} sample groups failed: " + "; ".join(errors))
        return 1
    info("all sample groups generated")
    return 0


# ---------------------------------------------------------------------------
# Commands: generic GET
# ---------------------------------------------------------------------------

def run_get(client: Client, path: str, queries: list[str], full: bool, save: str | None) -> int:
    params: list[tuple[str, str]] = []
    for kv in queries:
        k, _, v = kv.partition("=")
        params.append((k, v))
    res = client.get(path, params=params or None)
    info(f"GET {path} -> {res.status} in {res.elapsed_ms} ms, {len(res.body)} bytes, ct={res.header('Content-Type')}")
    if res.status != 200:
        info("error:", describe_error(res.status, res.text))
        return 1
    try:
        data = res.json()
        if full:
            info(jd(sanitize(data)))
        else:
            info("top keys:", list(data.keys()) if isinstance(data, dict) else type(data).__name__)
            if isinstance(data, dict):
                for k in ("result", "invocationInfo"):
                    if k in data:
                        v = data[k]
                        info(f"  {k}: {type(v).__name__} " + (jd(list(v.keys())[:20]) if isinstance(v, dict) else (f"len={len(v)}" if isinstance(v, list) else str(v)[:120])))
        if save:
            dump_json(Path(save), data)
            info("saved ->", save)
    except Exception:
        info(res.text[:2000])
    return 0


# ---------------------------------------------------------------------------
# CLI
# ---------------------------------------------------------------------------

def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(
        prog="probe.py",
        description="Read-only Yandex Music API + OAuth Device Flow probe.",
        epilog="Shortcut flags: --status --headers --scan --samples --stream --rate --device-code --oauth-url",
    )
    p.add_argument("--proxy", default=DEFAULT_PROXY, help=f"HTTP proxy URL (default: {DEFAULT_PROXY}); use '' for direct")
    p.add_argument("--no-proxy", action="store_true", help="do not use a proxy")
    p.add_argument("--timeout", type=float, default=45.0, help="per-request timeout seconds (default 45)")
    p.add_argument("--token", default=None, help="OAuth access token (prefer YM_TOKEN env; NEVER pass on shared shells)")
    p.add_argument("--no-client-header", action="store_true", help="do not send X-Yandex-Music-Client")
    p.add_argument("--quiet", action="store_true", help="reserved")

    # convenience top-level flags
    p.add_argument("--status", action="store_true", help="shortcut for `status`")
    p.add_argument("--headers", action="store_true", help="shortcut for `headers`")
    p.add_argument("--scan", action="store_true", help="shortcut for `scan`")
    p.add_argument("--samples", action="store_true", help="shortcut for `samples`")
    p.add_argument("--stream", action="store_true", help="shortcut for `stream`")
    p.add_argument("--rate", action="store_true", help="shortcut for `rate`")
    p.add_argument("--preview-survey", action="store_true", help="shortcut for `preview-survey`")
    p.add_argument("--device-code", action="store_true", help="shortcut for `device-code`")
    p.add_argument("--oauth-url", action="store_true", help="shortcut for `oauth-url`")

    sub = p.add_subparsers(dest="cmd")

    sub.add_parser("status", help="quick connectivity + anonymous status")
    sub.add_parser("headers", help="header matrix + download-info header sensitivity")
    sub.add_parser("scan", help="full read-only endpoint matrix -> samples/endpoint_matrix.json")
    sub.add_parser("samples", help="regenerate curated sanitized JSON samples")
    sub.add_parser("rate", help="modest burst tests + geo fields")

    sp = sub.add_parser("preview-survey", help="check anonymous preview flags across feed tracks")
    sp.add_argument("--count", type=int, default=12)

    sp = sub.add_parser("stream", help="download-info -> XML -> md5 -> ranged GET")
    sp.add_argument("--track-id", default=TRACK_ID)

    sp = sub.add_parser("device-code", help="request an OAuth device code (does NOT log in)")
    sp.add_argument("--device-name", default="YandexMusicWPF-probe")
    sp.add_argument("--mask-codes", action="store_true", help="mask user_code/device_code on console too")

    sp = sub.add_parser("poll", help="ONE token poll (never loops; never prints/saves a token)")
    sp.add_argument("--code", default=os.environ.get("YM_DEVICE_CODE", ""), help="device_code (or env YM_DEVICE_CODE)")

    sp = sub.add_parser("oauth-url", help="show/probe the browser implicit token-flow URL")
    sp.add_argument("--probe", action="store_true", help="GET the authorize URL and report where it redirects (no login)")
    sp.add_argument("--redirect-uri", default=None)

    sp = sub.add_parser("get", help="arbitrary GET (read-only!)")
    sp.add_argument("path", help="API path beginning with /")
    sp.add_argument("--query", "-q", action="append", default=[], metavar="K=V")
    sp.add_argument("--full", action="store_true", help="print full sanitized JSON")
    sp.add_argument("--save", default=None, help="save sanitized JSON to this file")
    return p


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)

    proxy = None if args.no_proxy else (args.proxy or None)
    token = args.token or os.environ.get("YM_TOKEN") or None
    client = Client(proxy=proxy, token=token, timeout=args.timeout, client_header=not args.no_client_header)

    # Resolve shortcut flags when no subcommand was given.
    cmd = args.cmd
    if cmd is None:
        for flag, name in (
            (args.status, "status"),
            (args.headers, "headers"),
            (args.scan, "scan"),
            (args.samples, "samples"),
            (args.stream, "stream"),
            (args.rate, "rate"),
            (args.preview_survey, "preview-survey"),
            (args.device_code, "device-code"),
            (args.oauth_url, "oauth-url"),
        ):
            if flag:
                cmd = name
                break
    if cmd is None:
        parser.print_help()
        return 0

    if cmd == "status":
        return run_status(client)
    if cmd == "headers":
        return run_headers(client)
    if cmd == "scan":
        return run_scan(client)
    if cmd == "samples":
        return run_samples(client)
    if cmd == "stream":
        return run_stream(client, args.track_id if hasattr(args, "track_id") else TRACK_ID)
    if cmd == "rate":
        return run_rate(client)
    if cmd == "preview-survey":
        return run_preview_survey(client, getattr(args, "count", 12))
    if cmd == "device-code":
        mask = bool(getattr(args, "mask_codes", False))
        name = getattr(args, "device_name", "YandexMusicWPF-probe")
        return run_device_code(client, name, mask)
    if cmd == "poll":
        return run_poll(client, getattr(args, "code", ""))
    if cmd == "oauth-url":
        return run_oauth_url(client, bool(getattr(args, "probe", False)), getattr(args, "redirect_uri", None))
    if cmd == "get":
        return run_get(client, args.path, args.query, args.full, args.save)
    parser.error(f"unknown command {cmd}")
    return 2


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit(130)
