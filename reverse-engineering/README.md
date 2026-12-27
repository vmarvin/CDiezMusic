# Reverse-engineering evidence index

This directory contains the evidence behind the WPF reconstruction and the proxy/privacy fixes.
It was produced from the installed package `A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6`
and read-only UI/network observation. No original-app embedded credentials are reproduced here; the raw
string extracts were sanitized and the personal account name was removed from UI evidence.

## Start here

| File | What it covers |
|---|---|
| [static-analysis.md](static-analysis.md) | Original binary architecture; proxy-failure analysis; telemetry inventory; feature/API map; confidence and unknowns |
| [static/evidence/proxy-network-evidence.md](static/evidence/proxy-network-evidence.md) | Detailed proxy evidence, WinINET/WinHTTP/live state, loopback-isolation reasoning and confirmation plan |
| [static/evidence/privacy-evidence.md](static/evidence/privacy-evidence.md) | AppMetrica SDK, fields/events/endpoints, headers, upload paths, social SDKs |
| [static/evidence/feature-api-evidence.md](static/evidence/feature-api-evidence.md) | Hosts and endpoints, auth flows, pages, local files, streaming/equalizer |
| [static/evidence/strings-evidence.tsv](static/evidence/strings-evidence.tsv) | 277 validated string/offset evidence rows |
| [static/evidence/live-state.md](static/evidence/live-state.md) | Read-only proxy/TCP samples and admin-denied probes |
| [api/api-contract.md](api/api-contract.md) | Live anonymous API contract, OAuth Device Flow, stream chain, errors/limits, privacy never-call list |
| [api/optional-sync-research.md](api/optional-sync-research.md) | Opt-in feature research: likes add/remove, playlist diff/revision APIs, own playlist list, recommendation endpoints, header/auth verdicts, test-account checklist |
| [api/samples/](api/samples/) | Sanitized JSON samples and matrices (36 files) |
| [ui/ui-spec.md](ui/ui-spec.md) | Reconstructed UI specification from UIA + 161 decompiled XBF files + assets |
| [ui/design-tokens.json](ui/design-tokens.json), [ui/icons.json](ui/icons.json), [ui/labels-en.json](ui/labels-en.json) | Palette/type/layout, 52 PathIcon geometries, English label map |
| [ui/xaml/](ui/xaml/) | Decompiled XAML views from the original XBF resources |
| [ui/ref/](ui/ref/) | Sanitized UIA trees, design board, derived wireframe and reference assets |
| [core-notes.md](core-notes.md) | Core library API, design, tests and live-run evidence |
| [../docs/REVERSE-ENGINEERING.md](../docs/REVERSE-ENGINEERING.md) | Integrated Russian narrative and reconstruction mapping |
| [../docs/VERIFICATION.md](../docs/VERIFICATION.md) | Build, test, UI and proxy/privacy verification evidence |

## Raw extraction notes

- `strings-ascii.txt`, `strings-utf16.txt`, `app-region-utf16.txt`: literal string extracts from
  `Y.Music.dll` used for evidence offsets. Known embedded partner credentials from the target were
  replaced with `[REDACTED-EMBEDDED-APP-SECRET]`; treat the rest as static observations, not instructions.
- `pri-*.txt`, `urls-and-hosts.txt`: extracts from `resources.pri` / binary string pools used for UI
  labels, hosts and endpoints.
- `static/` contains focused, sanitized evidence plus reproducible extraction scripts.
- `ui/ref/uia-*.txt`: raw accessibility trees; personal account name replaced by `[account]`.

## Sources/tools used

- Installed UWP package under `C:\Program Files\WindowsApps\…` (read-only).
- ILSpy 10.0.1 (CLI) was used for XBF/decompilation helpers; .NET Native `Y.Music.dll` itself has no
  managed metadata and was analyzed via PE/strings/metadata names.
- XbfTools extraction/decompilation was run by the UI investigation; outputs are in `ui/xaml/`.
- Python 3.14 stdlib for probes/extraction; PE analysis used vendored `pefile`/`capstone` wheels.
- Open-source reference for API shapes and OAuth Device Flow:
  [MarshalX/yandex-music-api](https://github.com/MarshalX/yandex-music-api) (MIT). Its public OAuth client
  credentials are reused by Core with env override; the original target app's credentials are not used.
- Live probes used the machine's system proxy `http://127.0.0.1:10808`; no credentials or real account
  tokens were captured.

## Scope / legal

This is independent interoperability research requested by the machine owner. It does not bypass DRM,
payments or authentication, does not reuse the original app's embedded secrets, and is not affiliated
with or endorsed by Yandex. Yandex Music is a trademark of Yandex LLC. Public catalog metadata/titles in
the demo fallback come from the public API and remain the property of their respective owners.
