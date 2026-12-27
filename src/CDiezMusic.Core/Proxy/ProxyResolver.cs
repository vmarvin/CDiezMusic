using System.Net;
using Microsoft.Win32;

namespace CDiezMusic.Core;

/// <summary>Reads HKCU WinINET proxy settings. Windows-only; other OSes resolve to direct.</summary>
public static class SystemProxyReader
{
    private const string InternetSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

    /// <summary>
    /// Read ProxyEnable/ProxyServer/ProxyOverride/AutoConfigURL from HKCU and translate them
    /// into a fail-closed <see cref="ProxyInfo"/>. A PAC-only (AutoConfigURL) configuration
    /// cannot be safely evaluated here, so it resolves to fail-closed instead of direct.
    /// </summary>
    public static ProxyInfo Read()
    {
        if (!OperatingSystem.IsWindows())
            return new ProxyInfo { Mode = ProxyMode.System, UseProxy = false, ProxyServer = null };

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, writable: false);
            if (key == null)
                return new ProxyInfo { Mode = ProxyMode.System, UseProxy = false, ProxyServer = null };

            var enabled = ToBool(key.GetValue("ProxyEnable"));
            var server = key.GetValue("ProxyServer") as string ?? "";
            var bypass = key.GetValue("ProxyOverride") as string ?? "";
            var autoConfig = key.GetValue("AutoConfigURL") as string ?? "";
            return ProxyResolver.ParseProxyServer(server, bypass, autoConfig, enabled);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            throw new ProxyConfigurationException("Unable to read Windows proxy settings (fail-closed).", ex);
        }
    }

    private static bool ToBool(object? value) => value switch
    {
        null => false,
        bool b => b,
        int i => i != 0,
        long l => l != 0,
        string s => s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };
}

/// <summary>Resolves <see cref="ProxyMode"/> into a concrete, explicit <see cref="ProxyInfo"/>.</summary>
public static class ProxyResolver
{
    /// <summary>
    /// Resolve the effective proxy. System reads the registry; Direct never reads it; Custom
    /// requires a non-empty proxy string. Unusable configurations throw (fail-closed) —
    /// they never degrade to a direct connection.
    /// </summary>
    public static ProxyInfo Resolve(ProxyMode mode, string? customProxy = null)
    {
        switch (mode)
        {
            case ProxyMode.Direct:
                return ProxyInfo.Direct(ProxyMode.Direct);
            case ProxyMode.Custom:
                if (string.IsNullOrWhiteSpace(customProxy))
                    throw new ProxyConfigurationException("ProxyMode.Custom requires a proxy address (fail-closed).");
                return ParseProxyServer(customProxy, null, null, enabled: true, mode: ProxyMode.Custom);
            case ProxyMode.System:
            default:
                return SystemProxyReader.Read();
        }
    }

    /// <summary>Parse a WinINET-style proxy string (<c>host:port</c> or <c>http=...;https=...;socks=...</c>).</summary>
    public static ProxyInfo ParseProxyServer(string? proxyServer, string? bypass = null, string? autoConfigUrl = null, bool enabled = true, ProxyMode mode = ProxyMode.System)
    {
        proxyServer = (proxyServer ?? "").Trim();
        autoConfigUrl = string.IsNullOrWhiteSpace(autoConfigUrl) ? null : autoConfigUrl.Trim();

        if (!enabled)
        {
            if (autoConfigUrl != null)
                return FailClosed("System AutoConfigURL (PAC) is set but ProxyEnable is off; PAC evaluation is unsupported. Configure ProxyMode=Custom or Direct explicitly.", mode, autoConfigUrl, bypass);
            return new ProxyInfo
            {
                Mode = mode,
                UseProxy = false,
                ProxyServer = null,
                BypassList = bypass,
                AutoConfigUrl = null,
            };
        }

        if (proxyServer.Length == 0)
        {
            if (autoConfigUrl != null)
                return FailClosed("System AutoConfigURL (PAC) is set but no explicit ProxyServer is available; PAC evaluation is unsupported.", mode, autoConfigUrl, bypass);
            return FailClosed("System proxy is enabled but ProxyServer is empty.", mode, null, bypass);
        }

        string? http = null, https = null, socks = null;
        foreach (var part in proxyServer.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
            {
                var (uri, kind) = NormalizeBare(part);
                if (kind == "socks") socks = uri;
                else if (kind == "https") https = uri;
                else http = uri;
                continue;
            }

            var key = part[..eq].Trim().ToLowerInvariant();
            var value = part[(eq + 1)..].Trim();
            if (value.Length == 0) continue;
            switch (key)
            {
                case "http":
                    http = NormalizeEndpoint(value, "http");
                    break;
                case "https":
                    https = NormalizeEndpoint(value, "http");
                    break;
                case "socks":
                case "socks5":
                    socks = NormalizeEndpoint(value, "socks5");
                    break;
                case "socks4":
                case "socks4a":
                    socks = NormalizeEndpoint(value, "socks4");
                    break;
                default:
                    break; // ftp etc. are irrelevant for HTTPS API traffic
            }
        }

        if (http == null && https == null && socks == null)
            return FailClosed("System proxy is enabled but no usable HTTP/HTTPS/SOCKS endpoint could be parsed.", mode, autoConfigUrl, bypass);

        return new ProxyInfo
        {
            Mode = mode,
            UseProxy = true,
            ProxyServer = proxyServer,
            HttpProxy = http,
            HttpsProxy = https,
            SocksProxy = socks,
            BypassList = bypass,
            AutoConfigUrl = autoConfigUrl,
        };
    }

    private static ProxyInfo FailClosed(string reason, ProxyMode mode = ProxyMode.System, string? autoConfigUrl = null, string? bypass = null) => new()
    {
        Mode = mode,
        UseProxy = false,
        IsFailClosed = true,
        FailureReason = reason,
        AutoConfigUrl = autoConfigUrl,
        BypassList = bypass,
    };

    private static (string Uri, string Kind) NormalizeBare(string value)
    {
        var lower = value.ToLowerInvariant();
        if (lower.StartsWith("socks4://", StringComparison.Ordinal)) return (NormalizeEndpoint(value, "socks4"), "socks");
        if (lower.StartsWith("socks5://", StringComparison.Ordinal) || lower.StartsWith("socks://", StringComparison.Ordinal) || lower.StartsWith("socks5h://", StringComparison.Ordinal))
            return (NormalizeEndpoint(value, "socks5"), "socks");
        if (lower.StartsWith("https://", StringComparison.Ordinal)) return (NormalizeEndpoint(value, "https"), "https");
        return (NormalizeEndpoint(value, "http"), "http");
    }

    private static string NormalizeEndpoint(string value, string defaultScheme)
    {
        var v = value.Trim();
        var lower = v.ToLowerInvariant();
        if (lower.StartsWith("socks://", StringComparison.Ordinal)) v = "socks5://" + v[8..];
        else if (lower.StartsWith("socks5h://", StringComparison.Ordinal)) v = "socks5://" + v[10..];
        else if (lower.StartsWith("socks4a://", StringComparison.Ordinal)) v = "socks4://" + v[10..];
        else if (!v.Contains("://", StringComparison.Ordinal)) v = defaultScheme + "://" + v;

        if (!Uri.TryCreate(v, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
            throw new ProxyConfigurationException("Invalid proxy endpoint in system/custom configuration (fail-closed).");
        return uri.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>Create the raw transport for a resolved proxy. Redirects are handled (and audited) by <see cref="PrivacyHandler"/>.</summary>
    public static SocketsHttpHandler CreateSocketsHandler(ProxyInfo proxy)
    {
        if (proxy.IsFailClosed)
            throw new ProxyConfigurationException(proxy.FailureReason ?? "Proxy configuration is unusable (fail-closed).");

        var handler = new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false, // PrivacyHandler follows redirects manually so each hop is policy-checked and audited.
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = 8,
            UseProxy = proxy.UseProxy,
            Proxy = proxy.UseProxy ? proxy.CreateWebProxy() : null,
        };
        return handler;
    }
}
