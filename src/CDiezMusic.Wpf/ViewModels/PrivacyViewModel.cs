using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class AuditRowViewModel
{
    public string Time { get; init; } = "";
    public string Method { get; init; } = "";
    public string Target { get; init; } = "";
    public string Status { get; init; } = "";
    public string Duration { get; init; } = "";
    public string Outcome { get; init; } = "";
    public bool Blocked { get; init; }
    public bool Allowed => !Blocked;
    public string Reason { get; init; } = "";
}

public sealed class NeverSentFact
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
}

public sealed class PrivacyViewModel : ObservableObject, IDisposable
{
    private readonly IShell _shell;
    private bool _disposed;
    private bool _isTesting;
    private string _testMessage = "";
    private bool _testSuccess;
    private bool _hasTestResult;

    public ObservableCollection<AuditRowViewModel> Rows { get; } = new();
    public bool IsEmpty => Rows.Count == 0;
    public bool HasRows => Rows.Count > 0;
    public int AllowedCount => _shell.Services.Audit.Entries.Count(e => e.Allowed && !e.Blocked);
    public int BlockedCount => _shell.Services.Audit.Entries.Count(e => e.Blocked || !e.Allowed);
    public int TotalCount => AllowedCount + BlockedCount;
    public string AllowedCountText => AllowedCount.ToString();
    public string BlockedCountText => BlockedCount.ToString();
    public string TotalCountText => TotalCount == 0 ? "No requests yet" : $"{TotalCount} total · this session only";
    public string ProxyTitle => "System proxy (WinINET)";
    public string ProxyDescription => _shell.Services.Client.Proxy.Description;
    public string ProxyTechnical
    {
        get
        {
            var p = _shell.Services.Client.Proxy;
            var parts = new List<string>();
            parts.Add(p.UseProxy ? "Proxy: ON" : "Proxy: OFF (direct)");
            if (!string.IsNullOrWhiteSpace(p.EffectiveProxy)) parts.Add("endpoint " + p.EffectiveProxy);
            if (p.IsFailClosed) parts.Add("fail-closed");
            return string.Join(" · ", parts);
        }
    }
    public string SystemProxyState
    {
        get
        {
            try
            {
                var s = SystemProxyReader.Read();
                return s.UseProxy ? "Windows has a system proxy configured. This client uses it for all API, OAuth, cover and audio requests." : "Windows has no active static system proxy. Traffic is direct unless you choose a custom proxy in Settings.";
            }
            catch
            {
                return "System proxy state could not be read.";
            }
        }
    }

    public IReadOnlyList<string> AllowedHosts { get; } = new[]
    {
        "api.music.yandex.net",
        "oauth.yandex.ru",
        "avatars.yandex.net",
        "avatars.mds.yandex.net",
        "*.strm.yandex.net"
    };

    public bool AnyOptionalFeatureActive => _shell.Services.AnyOptionalFeatureActive;
    public bool ServerSyncActive => _shell.Services.ServerSyncActive;
    public bool RecommendationsActive => _shell.Services.RecommendationsActive;
    public bool ListeningActivityActive => _shell.Services.ListeningActivityActive;
    public string FirewallBadgeText => AnyOptionalFeatureActive ? "FIREWALL ACTIVE · OPT-IN" : "FIREWALL ACTIVE";
    public string PolicyModeTitle => AnyOptionalFeatureActive ? "Opt-in" : "Strict";
    public string PolicyModeDetail => AnyOptionalFeatureActive
        ? "Base allowlist plus only the enabled extras"
        : "Exact method + path allowlist";
    public string PolicyModeSummary => AnyOptionalFeatureActive
        ? "Base read/OAuth access plus only the opt-in endpoints listed below. Everything else is still blocked before a socket."
        : "Only GET, OAuth device-flow POSTs and the read-only track batch POST are allowed. Every playback-related telemetry POST is denied.";
    public string NeverSentTitle => AnyOptionalFeatureActive ? "Never sent (opt-in exceptions noted)" : "Never sent to Yandex";
    public IReadOnlyList<string> ExtraAllowlist => EndpointPolicy.DescribeOptionalAllowlist(_shell.Services.Client.Features);
    public bool HasExtraAllowlist => ExtraAllowlist.Count > 0;

    public IReadOnlyList<NeverSentFact> NeverSent
    {
        get
        {
            var facts = new List<NeverSentFact>
            {
                new() { Title = "AppMetrica & analytics SDKs", Detail = "The original app embeds Yandex.Metrica UWP 3.6.0 and AppMetrica Push 0.3.1. None of it is included here, in any mode." },
            };
            if (ListeningActivityActive)
                facts.Add(new NeverSentFact
                {
                    Title = "Playback reporting is ON — opt-in exception",
                    Detail = "Only one compact POST /play-audio per finished or skipped track (track, album, seconds played, date/time). No continuous progress, no /plays, /streams/progress, /music-history, /queues or ads."
                });
            else
                facts.Add(new NeverSentFact { Title = "Playback & history reporting", Detail = "No /play-audio, /plays, /streams/progress, /music-history or /queues calls." });

            facts.Add(new NeverSentFact { Title = "Search & feedback telemetry", Detail = "No /search/feedback, /search/suggestions/q2v/feedback, rotor feedback or searchRequestId storage." });
            facts.Add(new NeverSentFact { Title = "Ads & experiments", Detail = "No /ads/save-ads, /account/experiments, /dynamic-pages triggers, promo or wheel feedback." });

            if (ServerSyncActive)
                facts.Add(new NeverSentFact
                {
                    Title = "Server library sync is ON — opt-in exception",
                    Detail = "Liked tracks, albums, artists and saved/own playlists are mirrored with your Yandex account. This is the only path that writes your library to Yandex."
                });
            else
                facts.Add(new NeverSentFact { Title = "Server library mutations", Detail = "Likes and saved playlists stay in local library.json; no like/save mutation reaches Yandex." });

            facts.Add(AnyOptionalFeatureActive
                ? new NeverSentFact { Title = "Device fingerprint", Detail = "No X-Yandex-Music-Device header, no advertising ID, no hardware ID, no manufacturer/model/screen data. Opt-in writes attach only the fixed X-Yandex-Music-Client version string recommended by the public API reference." }
                : new NeverSentFact { Title = "Device fingerprint", Detail = "No X-Yandex-Music-Device header, no advertising ID, no hardware ID, no manufacturer/model/screen data." });
            facts.Add(new NeverSentFact { Title = "Original app secrets", Detail = "The original app's embedded OAuth/download secrets are not used. OAuth uses the public client pair from the open-source reference, or your own overrides." });
            return facts;
        }
    }

    public bool IsTesting { get => _isTesting; private set { if (SetProperty(ref _isTesting, value)) OnPropertyChanged(nameof(IsNotTesting)); } }
    public bool IsNotTesting => !IsTesting;
    public string TestMessage { get => _testMessage; private set { if (SetProperty(ref _testMessage, value)) OnPropertyChanged(nameof(HasTestResult)); } }
    public bool HasTestResult { get => _hasTestResult; private set => SetProperty(ref _hasTestResult, value); }
    public bool TestSuccess { get => _testSuccess; private set => SetProperty(ref _testSuccess, value); }

    public ICommand RefreshCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand TestConnectionCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand BackCommand { get; }

    public PrivacyViewModel(IShell shell)
    {
        _shell = shell;
        RefreshCommand = new RelayCommand(Reload);
        ClearLogCommand = new RelayCommand(ClearLog, () => TotalCount > 0);
        TestConnectionCommand = new AsyncRelayCommand(TestConnectionAsync, () => IsNotTesting);
        OpenSettingsCommand = new RelayCommand(() => _shell.OpenSettings());
        BackCommand = new RelayCommand(() => _shell.GoBack());
        _shell.Services.AuditChanged += OnAuditChanged;
        _shell.Services.ProxyChanged += OnProxyChanged;
        _shell.Services.ServerFeaturesChanged += OnServerFeaturesChanged;
        Reload();
    }

    private void OnAuditChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(Reload);
            return;
        }
        Reload();
    }

    private void OnProxyChanged()
    {
        OnPropertiesChanged(nameof(ProxyDescription), nameof(ProxyTechnical), nameof(SystemProxyState), nameof(ProxyTitle));
    }

    private void OnServerFeaturesChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(OnServerFeaturesChanged);
            return;
        }
        Reload();
    }

    public void Reload()
    {
        var entries = _shell.Services.Audit.Entries;
        Rows.Clear();
        foreach (var e in entries.Reverse().Take(200))
        {
            var blocked = e.Blocked || !e.Allowed;
            Rows.Add(new AuditRowViewModel
            {
                Time = e.Timestamp.ToLocalTime().ToString("HH:mm:ss"),
                Method = e.Method,
                Target = e.Host + e.Path,
                Status = e.Status?.ToString() ?? (blocked ? "BLOCKED" : "—"),
                Duration = e.DurationMs is > 0 ? $"{e.DurationMs} ms" : "",
                Outcome = blocked ? "Blocked" : "Allowed",
                Blocked = blocked,
                Reason = e.Reason ?? ""
            });
        }
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasRows), nameof(AllowedCount), nameof(BlockedCount),
            nameof(TotalCount), nameof(AllowedCountText), nameof(BlockedCountText), nameof(TotalCountText),
            nameof(ProxyDescription), nameof(ProxyTechnical), nameof(SystemProxyState),
            nameof(AnyOptionalFeatureActive), nameof(ServerSyncActive), nameof(RecommendationsActive), nameof(ListeningActivityActive),
            nameof(FirewallBadgeText), nameof(PolicyModeTitle), nameof(PolicyModeDetail), nameof(PolicyModeSummary),
            nameof(NeverSentTitle), nameof(NeverSent), nameof(ExtraAllowlist), nameof(HasExtraAllowlist));
        if (ClearLogCommand is RelayCommand c) c.RaiseCanExecuteChanged();
    }

    private void ClearLog()
    {
        _shell.Services.Audit.Clear();
        Reload();
        _shell.ShowToast("Local request log cleared");
    }

    private async Task TestConnectionAsync()
    {
        if (IsTesting) return;
        IsTesting = true;
        HasTestResult = true;
        TestMessage = "Testing API connectivity through the current proxy…";
        try
        {
            var result = await _shell.Services.Client.TestConnectionAsync().ConfigureAwait(true);
            TestSuccess = result.Success;
            TestMessage = result.Success
                ? $"Connection OK · {(int?)result.StatusCode ?? 200} · {result.DurationMs} ms · {(result.IsAuthenticated ? "signed in" : "anonymous")} · {ProxyDescription}"
                : "Connection failed: " + (result.Error ?? "Unknown error") + " · " + ProxyDescription;
        }
        catch (Exception ex)
        {
            TestSuccess = false;
            TestMessage = "Connection test failed: " + ex.Message;
        }
        finally
        {
            IsTesting = false;
            if (TestConnectionCommand is AsyncRelayCommand tc) tc.RaiseCanExecuteChanged();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shell.Services.AuditChanged -= OnAuditChanged;
        _shell.Services.ProxyChanged -= OnProxyChanged;
        _shell.Services.ServerFeaturesChanged -= OnServerFeaturesChanged;
    }
}
