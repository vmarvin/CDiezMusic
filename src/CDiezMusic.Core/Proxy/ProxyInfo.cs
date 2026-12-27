using System.Net;
using System.Text.RegularExpressions;

namespace CDiezMusic.Core;

/// <summary>How the HTTP transport picks its proxy.</summary>
public enum ProxyMode
{
    /// <summary>Read HKCU WinINET settings (default). Fail-closed when enabled but unusable.</summary>
    System = 0,
    /// <summary>Explicitly connect directly; never read the registry.</summary>
    Direct = 1,
    /// <summary>Use the user-supplied proxy string (<see cref="AppSettings.CustomProxy"/>).</summary>
    Custom = 2,
}

/// <summary>
/// Immutable resolved proxy configuration. <see cref="UseProxy"/> means an explicit proxy
/// must be used; there is no fallback to a direct connection. If <see cref="IsFailClosed"/>
/// is set, constructing the transport throws <see cref="ProxyConfigurationException"/>.
/// </summary>
public sealed class ProxyInfo
{
    public ProxyMode Mode { get; init; } = ProxyMode.System;
    /// <summary>True when requests must go through <see cref="EffectiveProxy"/>.</summary>
    public bool UseProxy { get; init; }
    public string? ProxyServer { get; init; }
    public string? HttpProxy { get; init; }
    public string? HttpsProxy { get; init; }
    public string? SocksProxy { get; init; }
    public string? BypassList { get; init; }
    public string? AutoConfigUrl { get; init; }
    public bool IsFailClosed { get; init; }
    public string? FailureReason { get; init; }

    public bool IsDirect => !UseProxy && !IsFailClosed;

    /// <summary>Proxy that will actually be used (prefers the HTTPS mapping), null when direct.</summary>
    public string? EffectiveProxy => HttpsProxy ?? HttpProxy ?? SocksProxy;

    public string Description
    {
        get
        {
            if (IsFailClosed) return $"fail-closed: {FailureReason ?? "proxy configuration unusable"}";
            if (!UseProxy) return "direct (no proxy)";
            var via = EffectiveProxy ?? ProxyServer ?? "proxy";
            return $"{Mode}: via {via}";
        }
    }

    public static ProxyInfo Direct(ProxyMode mode = ProxyMode.Direct) => new()
    {
        Mode = mode,
        UseProxy = false,
        ProxyServer = null,
    };

    /// <summary>Create the explicit .NET proxy (with bypass rules). Returns null for direct mode.</summary>
    public IWebProxy? CreateWebProxy()
    {
        if (IsFailClosed) throw new ProxyConfigurationException(FailureReason ?? "Proxy configuration is unusable (fail-closed).");
        if (!UseProxy) return null;
        return new ExplicitWebProxy(HttpProxy, HttpsProxy, SocksProxy, BypassList);
    }

    public override string ToString() => Description;
}

/// <summary>
/// Explicit <see cref="IWebProxy"/> with per-scheme endpoints and WinINET-style bypass rules.
/// GetProxy never returns null for a non-bypassed host: the request either goes to the
/// configured proxy or throws — it can never silently fall back to a direct connection.
/// </summary>
public sealed class ExplicitWebProxy : IWebProxy
{
    private readonly Uri? _http;
    private readonly Uri? _https;
    private readonly Uri? _socks;
    private readonly List<(Regex Pattern, int? Port)> _bypassPatterns = new();
    private readonly bool _hasLocal;

    public ExplicitWebProxy(string? httpProxy, string? httpsProxy, string? socksProxy, string? bypassList)
    {
        _http = ParseEndpoint(httpProxy);
        _https = ParseEndpoint(httpsProxy);
        _socks = ParseEndpoint(socksProxy);
        if (_http == null && _https == null && _socks == null)
            throw new ProxyConfigurationException("No usable proxy endpoint was configured (fail-closed).");

        foreach (var raw in (bypassList ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.Equals("<local>", StringComparison.OrdinalIgnoreCase)) { _hasLocal = true; continue; }
            var p = StripPort(raw, out var rulePort);
            if (p.Length == 0) continue;
            var regex = "^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            try { _bypassPatterns.Add((new Regex(regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), rulePort)); }
            catch { /* ignore malformed bypass rule */ }
        }

        Credentials = null;
    }

    public ICredentials? Credentials { get; set; }

    private static Uri? ParseEndpoint(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        if (!s.Contains("://", StringComparison.Ordinal)) s = "http://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri)) throw new ProxyConfigurationException("Invalid proxy endpoint (fail-closed).");
        return uri;
    }

    private static string StripPort(string rule, out int? port)
    {
        port = null;
        var r = rule.Trim();
        // IPv6 literal or host:port (only strip a trailing :digits when there is one colon).
        var idx = r.LastIndexOf(':');
        if (idx > 0 && r.IndexOf(':') == idx && int.TryParse(r[(idx + 1)..], out var p))
        {
            port = p;
            r = r[..idx];
        }
        return r;
    }

    public bool IsBypassed(Uri host)
    {
        if (host == null) return true;
        var h = host.IdnHost.TrimEnd('.').ToLowerInvariant();
        if (_hasLocal)
        {
            if (h == "localhost" || h == "127.0.0.1" || h == "::1" || h == "0.0.0.0") return true;
            if (!h.Contains('.') && !h.Contains(':')) return true;
        }
        foreach (var (pattern, port) in _bypassPatterns)
        {
            if (port.HasValue && port.Value != host.Port) continue;
            if (pattern.IsMatch(h)) return true;
        }
        return false;
    }

    public Uri? GetProxy(Uri destination)
    {
        if (destination == null) throw new ArgumentNullException(nameof(destination));
        if (IsBypassed(destination)) return destination;
        Uri? proxy;
        if (destination.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            proxy = _https ?? _http ?? _socks;
        else
            proxy = _http ?? _https ?? _socks;
        if (proxy == null) throw new ProxyConfigurationException("No proxy endpoint matches the target scheme (fail-closed).");
        return proxy;
    }
}
