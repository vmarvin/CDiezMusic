# Live/read-only state sampled during static analysis

Sampled 2026-12-27 ~12:45–12:56 +05:00 (Asia/Yekaterinburg) from the sandboxed shell.
No proxy, registry, firewall, AppX, account, or network setting was changed.

## Target identity

- Package root: `C:\Program Files\WindowsApps\A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6`
- `Y.Music.dll`: 42,438,144 bytes; SHA-256 `ED9213B0349181623EA20C9825FF1A99FC2D986C518AF542FAFD44C3A4B339A6`
- `resources.pri`: 1,268,112 bytes; SHA-256 `3C82DE6219E69FCDE0B10C1DBDDE9462E272CF3449592A3CC8AA1F1E9759411F`
- Package family name (embedded at file offset 0x013f9664 of Y.Music.dll): `A025C540.Yandex.Music_vfvw9svesycw6`
- Identity from AppxManifest: Name `A025C540.Yandex.Music`, Publisher `CN=664B951F-9687-4D48-9CA2-CD26E58A4C07`, Version `4.54.8517.0`, x64.
- .NET Native build: `ilc.exe 2.2.30601.02`, TargetFrameworkMoniker `.NETCore,Version=v5.0` (from AppxManifest build metadata).

## WinINET (HKCU Internet Settings, per-user system proxy)

```
ProxyEnable   : 1
ProxyServer   : 127.0.0.1:10808
ProxyOverride : <local>;localhost;127.*;10.*;172.16.*;...;192.168.*
AutoConfigURL : (empty)
AutoDetect    : (empty)
```

This is the setting read by WinINet and, per Microsoft, by both UWP `HttpClient` APIs
(`System.Net.Http.HttpClient` and `Windows.Web.Http.HttpClient`) by default.

## WinHTTP (machine-wide WinHTTP configuration)

```
netsh winhttp show proxy
Current WinHTTP proxy settings:
    Direct access (no proxy server).
```

WinHTTP's proxy configuration is separate from the WinINET setting. The UWP HttpClient APIs
used here are WinINet-backed, so this WinHTTP "direct" setting does not mean the app bypasses
the user's proxy.

## TCP state for 127.0.0.1:10808

- `Get-NetTCPConnection -LocalPort 10808`: LISTENING on 127.0.0.1:10808, owning PID 5784.
- Several loopback client connections in ESTABLISHED / FIN_WAIT_2 / TIME_WAIT states; some
  transient client PIDs (e.g. 8344, 12576, 4856, 3128) were observed at the proxy endpoint.
- `Get-Process -Id 8344,12576,4856` and `Get-CimInstance Win32_Process` returned no rows for the
  transient PIDs; `tasklist` did not list a Y.Music process at sample time. Therefore **none of
  the proxy client connections could be attributed to Yandex.Music**, and no conclusion about
  whether the app reached the proxy is drawn from this sample.
- The user-reported behaviour (app shows "Connection problems" while Python works via the proxy)
  was taken as given; it was not re-tested by this task.

## Loopback exemption state: NOT READABLE

```
CheckNetIsolation.exe LoopbackExempt -s
  -> "Ошибка: в доступе отказано, запустите команду от имени администратора"
     (Access denied; run the command as administrator)
Get-AppxPackage -Name '*Yandex*'
  -> Access denied (UnauthorizedAccessException)
```

`reg query` of the likely AppIsolation and AppModel repository keys returned "key not found"
(sandbox). Exemption state for `A025C540.Yandex.Music_vfvw9svesycw6` therefore remains
**unknown**; this is the main missing fact needed to turn the loopback hypothesis into proof.

## Direct TCP reachability (no proxy), sampled at the same time

`socket.create_connection((host,443), timeout=6)`; TCP handshake only, no HTTP/TLS payload:

| host | result | time |
|---|---|---|
| api.music.yandex.net | TCP OK (87.250.250.246) | 0.08 s |
| music.yandex.ru | TCP OK (213.180.204.186) | 0.06 s |
| startup.mobile.yandex.net | TCP OK (213.180.204.244) | 0.11 s |
| report.appmetrica.yandex.net | TCP OK (141.8.134.77) | 0.09 s |
| www.google.com | TCP OK | 0.05 s |

So plain direct egress was not blocked at TCP level at that moment. This makes an
`UseProxy=false`/direct-only failure less likely (a direct path was available), although an
app-level failure on direct TLS/HTTP cannot be excluded from a TCP handshake alone.
