# Proxy / network failure — evidence dossier

Target: `Y.Music.dll` in `A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6`.
All hex values are **file offsets** in the original `Y.Music.dll` unless prefixed `PRI:`.
`app:` = UTF-16 string found in the app data blob (see `../app-region-utf16.txt` and
`../../strings-utf16.txt`); `asc:` = ASCII metadata/method-name strings in `../../strings-ascii.txt`.
See the machine-readable master table `strings-evidence.tsv` (area `proxy`).

## 1. What the shipped binary contains

| Offset/source | String | What it establishes |
|---|---|---|
| app 0x0132888c | `Windows.Web.Http.Filters.HttpBaseProtocolFilter` | App-specific string pool directly names the WinRT HTTP filter |
| app 0x013353c4 | `Windows.Web.Http.HttpClient` | Windows.Web.Http client is compiled in (also used by the bundled VK SDK) |
| app 0x013282cc | `System.Net.Http.HttpRequestMessage` | System.Net.Http request type is compiled into app code |
| asc 0x00c52195 | `HttpClientHandler` | System.Net.Http handler implementation present |
| asc 0x00c52158 | `HttpClient$HttpMessageInvoker$HttpMessageHandler` | System.Net.Http client stack present |
| asc 0x00a68e42 | `set_UseProxy`, `set_AllowAutoRedirect`, `set_MaxAutomaticRedirections`, `set_ServerCertificateCustomValidationCallback` | The UWP System.Net.Http → WinRT bridge exposes these settings; UseProxy is a supported knob |
| asc 0x00a68ebc / 0x00a68f86 | `CreateFilter` / `SetFilterProxyCredential` | The bridge creates an `HttpBaseProtocolFilter` and wires proxy credentials |
| asc 0x00c32e55 | `UseProxy` | WinRT property metadata for the filter (default true per Microsoft docs) |
| asc 0x00b0ef44 | `IWebProxy` | Proxy abstraction present in the compiled System.Net.Http stack |
| asc 0x00ed8193 (u16) | `net_NoLoopback` | Framework network-error key only; not an app workaround |
| app 0x013509ec | `Windows.Networking.Connectivity.NetworkInformation` | App performs connectivity/online checks |
| app 0x01359c34 / 0x01359c84 | `Errors_NoInternetConnection` / `Errors_NoInternetConnectionTitle` | Resource keys used for generic no-internet presentation |
| PRI:0x08a6b / PRI:0x08a87 | `Errors_NoInternetConnection` / `Errors_NoInternetConnectionTitle` | Key names in resources.pri (raw UTF-8 offsets) |
| PRI:0x14824 | `Check your internet connection.` | English value adjacent in value pool to title (likely the content string) |
| PRI:0x14844 | `Connection problems` | English value matching the observed UI text (title) |
| app 0x01359a84 / 0x01359b04 | `Errors_GenericError_Title` / `Errors_GenericError_Content` | Generic error resources also exist |
| app 0x01359644 etc. | `WebException` in SkipToNext paths | App catches WebException; `Report error called from … showMessageBox` at 0x013597b4 |

No app-region string was found for `CheckNetIsolation`, `LoopbackExempt`, `BypassProxyOnLocal`,
`WebProxy`, a custom proxy host/port, or a `UseProxy = false` setting. `UseProxy` exists only in
framework metadata (`asc`), so **the app does not appear to configure a custom proxy**; whether it
explicitly sets `UseProxy=false` cannot be determined from strings alone.

### Network diagnostics UI (app-level)

| Offset | String |
|---|---|
| app 0x013ac23c | `NetworkDiagnosticsDialog_Title` |
| app 0x013ac65c | `NetworkDiagnosticsButtonText` |
| app 0x013ac8ac | `NetworkDiagnostics` (About page member) |
| asc 0x00d09f5e | `ExecuteNetworkDiagnostics` (`AboutViewModel` command) |
| app 0x013de12c | `ms-appx:///Views/NetworkDiagnosticsDialog.xaml` |
| asc 0x00d22e28 / 0x00d22e4e / 0x00d22d71 | `urls` / `DiagnosticsTextBox` / `SendRequest` (dialog fields/method) |
| app 0x013e003c | `Downloaded {0} in {1} ({2} kbps)` |
| app 0x013e0094 | `Response timeout to ` |
| app 0x013e00d4 | `Error during request to '` |
| app 0x013ddeac–0x013de0ac | five `https://s09{man,sas,vla,myt,iva}.storage.yandex.net/mds-test/5mb.dump` URLs |

**Inference (medium-high):** the Run-diagnostics button downloads a list of URLs (the `urls`
field) and renders per-URL results into `DiagnosticsTextBox`; the five 5 MB `mds-test/5mb.dump`
objects are very likely those targets, and the timings are rendered as download kbps. This is a
useful live probe for the proxy problem: if diagnostics can show which requests fail, that
distinguishes loopback-proxy failure from TLS/host failure. It is not proven that the five URLs
are the exact `urls` array (no disassembly of the initializer was done).

## 2. Platform facts (external, authoritative)

1. **Both UWP HttpClient APIs use WinINet, and read IE/Edge proxy settings by default.**
   Microsoft's Windows Developer Blog "Demystifying HttpClient APIs in the Universal Windows
   Platform" (2015-11-23): System.Net.Http in UWP "has been changed to layer it on top of
   Windows.Web.Http and the WinINet HTTP stack of Windows"; Windows.Web.Http "implementation is
   based on the WinINet HTTP stack of Windows". Under "Proxy Settings": "For both APIs, proxy
   settings are automatically obtained from Internet Explorer/Microsoft Edge settings and are used
   for all the HTTP calls by default. … Neither API provides a way to specify a custom proxy for
   your app. However, you can choose to not use the default proxy by setting
   HttpClientHandler.UseProxy to false … or HttpBaseProtocolFilter.UseProxy to false."
   https://blogs.windows.com/windowsdeveloper/2015/11/23/demystifying-httpclient-apis-in-the-universal-windows-platform/
2. **UseProxy default is true**, with the caveat that "it is possible for this property to be
   true and a proxy exists, but HttpBaseProtocolFilter still doesn't use the proxy… depending on
   WPAD settings and whether the target URI is to an internal versus an external web server."
   With a static per-user `ProxyServer` and no WPAD/AutoConfigURL, that caveat is unlikely to be
   the operative cause. https://learn.microsoft.com/en-us/uwp/api/windows.web.http.filters.httpbaseprotocolfilter.useproxy
3. **Loopback is blocked by default for packaged apps.** Microsoft's UWP IPC documentation
   ("Loopback"): "loopback connections for IPC are blocked by default for packaged applications";
   all participating packaged apps must declare `privateNetworkClientServer`; packaged-to-packaged
   loopback requires `uap4:LoopbackAccessRules` in both manifests; for a packaged app connecting
   to an **unpackaged** application/service (a local proxy is normally unpackaged), run
   `CheckNetIsolation.exe LoopbackExempt -a -n=<PACKAGEFAMILYNAME>` as administrator.
   https://learn.microsoft.com/en-us/windows/uwp/communication/interprocess-communication
   The older "How to enable loopback and troubleshoot network isolation" doc also states that
   loopback "cannot be used for interprocess communication … in a Windows Runtime app since this
   is restricted by network isolation", and that `CheckNetIsolation.exe LoopbackExempt -s` lists
   exempt apps. https://learn.microsoft.com/en-us/previous-versions/windows/apps/hh780593(v=win.10)
4. WFP drop capture and loopback debugging: Microsoft's "Troubleshooting UWP App Connectivity
   Issues in Windows Firewall" shows the `CheckNetIsolation.exe LoopbackExempt -a -n=…` command and
   `Netsh wfp capture start keywords=19` for `FWPM_NET_EVENT_TYPE_CLASSIFY_DROP` events.
   https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/windows-firewall/troubleshooting-uwp-firewall

## 3. App-specific facts that select the loopback cause

**AppxManifest (`AppxManifest.xml`, package root):**

- `<Capabilities>`: `internetClient`, `privateNetworkClientServer`, `musicLibrary`,
  `backgroundMediaPlayback`. **No** `location`, `runFullTrust`, `enterpriseAuthentication`,
  `allowElevation`; and no `uap4:LoopbackAccessRules` (the app is not a packaged loopback peer).
- `<Application Id="App" Executable="Y.Music.exe" EntryPoint="Y.Music.App">`; UWP AppContainer.
  Package family name: `A025C540.Yandex.Music_vfvw9svesycw6` (also embedded at 0x013f9664).
- Package SID embedded in app strings: `S-1-15-2-854309635-507244792-3839856979-3106749862-1975154029-3002879641-4084177615`
  (`ms-app://…` at 0x013bf144) — likely usable with `CheckNetIsolation -p=`.
- TargetDeviceFamily Windows.Universal, MinVersion 10.0.17763.0, MaxVersionTested 10.0.22000.0.

**Observed machine state (see `live-state.md`):**

- WinINET: `ProxyEnable=1`, `ProxyServer=127.0.0.1:10808`, `ProxyOverride=<local>;localhost;127.*;…`,
  no AutoConfigURL, no AutoDetect.
- WinHTTP: `Direct access (no proxy server)`.
- Listener: 127.0.0.1:10808, PID 5784. Several loopback client connections were present but could
  not be attributed to Y.Music.
- Direct TCP 443 to api.music.yandex.net, music.yandex.ru, startup.mobile.yandex.net,
  report.appmetrica.yandex.net and google.com succeeded at sample time.

**Mechanism (inference):**
With the default `UseProxy=true`, WinINet resolves the IE/Edge static proxy
`127.0.0.1:10808` for `api.music.yandex.net` etc. (the `ProxyOverride` entries bypass the proxy
for local *targets*, not for a proxy that happens to listen on localhost). The connection from the
Yandex.Music AppContainer to the loopback proxy (presumed unpackaged desktop process; its owning
PID 5784 could not be identified/attributed from the sandbox) is then blocked by Windows' loopback
isolation unless the package is on the CheckNetIsolation exemption list. The app has no custom
proxy and no direct fallback when proxy use fails. The generic error path surfaces
`Errors_NoInternetConnectionTitle` = "Connection problems" / content "Check your internet
connection." even though the machine has working egress (Python is not in an AppContainer and
therefore reaches the proxy fine).

## 4. Ranked causes / confidence

| Rank | Hypothesis | Confidence | Why / what argues against |
|---|---|---|---|
| 1 | **UWP AppContainer loopback block on 127.0.0.1:10808** | Medium-high (most probable) | Manifest has no loopback exemption/access rule; proxy is unpackaged loopback; both UWP HTTP stacks read the WinINET proxy; direct TCP works, so generic egress failure is unlikely; Python outside AppContainer works. Missing proof: exemption list unreadable, no Y.Music TCP attempt observed, no WFP drop capture |
| 2 | App explicitly sets `UseProxy=false` (or a stack that ignores WinINet proxy) | Low | No app-level `UseProxy=false`/custom-proxy strings; the compiled metadata only shows framework support. If this were the only issue, direct TCP worked at sample time, so the app would likely work; unless TLS/HTTP direct is separately blocked |
| 3 | Proxy reached, but TLS interception/certificate failure (MITM CA untrusted in AppContainer store), HTTP/2 issue, or proxy rules reject Yandex | Low-medium | Would require proxy to receive the connection first; no evidence. Fiddler/Clash logs would show CONNECT; diagnostics error text would show timeout/request error rather than a no-internet title |
| 4 | App/network outage, DNS, Yandex outage, blocked by firewall policy (not loopback) | Low | Direct TCP to four Yandex hosts succeeded; user reports Python via proxy works; the app error is generic |
| 5 | WPAD/internal-vs-external caveat from UseProxy docs | Very low | AutoConfigURL/AutoDetect are empty and proxy is static; targets are external public hosts |

Residual unknowns: whether `UseProxy` is explicitly set anywhere (strings can't prove it); whether
the package is already loopback-exempt (admin-only query failed); whether Y.Music actually attempts
127.0.0.1:10808 (no app-attributed TCP sample); whether the failure is at WFP or later (e.g.
TLS/cert in AppContainer); whether `System.Net.Http` here receives proxy settings from WinINet or
some policy override.

## 5. What would confirm / falsify (not executed here; do not change settings casually)

1. **Admin read:** `CheckNetIsolation.exe LoopbackExempt -s` — check for
   `A025C540.Yandex.Music_vfvw9svesycw6` (or the package SID above). Absence supports cause #1.
2. **Reversible A/B:** as admin, `CheckNetIsolation.exe LoopbackExempt -a -n=A025C540.Yandex.Music_vfvw9svesycw6`
   (or `-a -p=S-1-15-2-854309635-…`), fully restart the app (not just resume), retry. If it starts
   working, cause #1 is confirmed; remove with `-d -n=…`. This is the single most decisive test.
3. **WFP capture:** admin `Netsh wfp capture start keywords=19`, launch/reproduce, stop; look in
   `wfpdiag.xml` for `FWPM_NET_EVENT_TYPE_CLASSIFY_DROP` with destination `127.0.0.1:10808` and the
   Yandex.Music package SID / app path.
4. **Proxy-side logging:** while launching the app, watch Clash/proxy logs and
   `Get-NetTCPConnection -RemotePort 10808`; zero SYNs from Y.Music => fail-before-connect
   (loopback/WFP); SYNs/ESTABLISHED but app error => TLS/HTTP/proxy-rule cause.
5. **Non-loopback proxy test:** temporarily point the WinINET proxy at a LAN address / non-loopback
   listener (or use a TUN-mode proxy). If the app then works, the loopback address is the differentiator.
6. **UseProxy test:** set up a known non-loopback proxy that logs requests; if the app never
   connects and direct succeeds, investigate a `UseProxy=false`/stack override. If it connects to a
   non-loopback proxy, default proxy use is confirmed.
7. **App diagnostics dialog:** open About → Network diagnostics and copy results; the `urls` /
   kbps flow described above should show which requests time out vs succeed.

## 6. Implications for the WPF reconstruction

- WPF is a normal full-trust Win32 process, **not** an AppContainer: no loopback isolation, no
  CheckNetIsolation exemption. An `HttpClient` in WPF can connect to `http://127.0.0.1:10808`
  directly.
- Do not rely on WinHTTP's machine proxy (`netsh winhttp`), which is direct here. Use the
  per-user WinINet system proxy (default for .NET `HttpClient` on Windows) **or**, more robustly,
  expose an explicit proxy setting in the client: `HttpClientHandler.Proxy = new WebProxy("http://127.0.0.1:10808")`
  with `UseProxy=true`; support "system default" and "direct". The original offers no custom proxy
  UI, so an explicit setting is a reconstruction improvement, not a fidelity requirement.
- Use a normal `HttpClient`/`SocketsHttpHandler`; add timeouts and a clear proxy/auth error
  surface; do not blindly show "Connection problems" for every exception (distinguish proxy
  connect failure, DNS, TLS, 401/403, 429).
- If the app is ever packaged as MSIX/UWP again, this failure returns; WPF avoids it by design.
