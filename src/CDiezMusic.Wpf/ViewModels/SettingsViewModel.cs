using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly IShell _shell;
    private bool _disposed;
    private bool _isTesting;
    private bool _isApplyingProxy;
    private string _proxyTestMessage = "";
    private bool _proxyTestSuccess;
    private bool _hasProxyTestResult;
    private string _customProxyText = "";
    private string _cacheSizeText = "Calculating…";
    private string _cacheDetailsText = "";
    private string _proxyDescriptionText = "";
    private string _proxyTechnicalText = "";
    private string _proxyModeText = "";
    private bool _featureBusy;
    private string _featureMessage = "";
    private bool _featureMessageIsError;

    public bool IsSignedIn => _shell.IsSignedIn;
    public bool ServerSyncEnabled => _shell.Services.Settings.ServerSyncEnabled;
    public bool RecommendationsEnabled => _shell.Services.Settings.RecommendationsEnabled;
    public bool ListeningActivityEnabled => _shell.Services.Settings.ListeningActivityEnabled;
    public bool IsFeatureBusy => _featureBusy || _shell.Services.IsSyncingServer;
    public bool CanToggleServerSync => IsSignedIn && !IsFeatureBusy;
    public bool CanToggleRecommendations => IsSignedIn && !IsFeatureBusy;
    public bool CanToggleListeningActivity => IsSignedIn && RecommendationsEnabled && !IsFeatureBusy;
    public string ServerSyncSwitchLabel => ServerSyncEnabled ? "ON" : "OFF";
    public string RecommendationsSwitchLabel => RecommendationsEnabled ? "ON" : "OFF";
    public string ListeningActivitySwitchLabel => ListeningActivityEnabled ? "ON" : "OFF";
    public string GoodToKnowText
    {
        get
        {
            var lines = new List<string>
            {
                "• System proxy is used correctly, and an explicit Custom/Direct option is available.",
            };
            if (!_shell.Services.AnyOptionalFeatureActive)
            {
                lines.Add("• No AppMetrica, no playback reporting, no device fingerprint.");
                lines.Add("• Favorites are local-only instead of sending like/history events.");
            }
            else
            {
                lines.Add("• No AppMetrica, no device fingerprint, no search feedback, ads or experiments — in every mode.");
                if (ServerSyncEnabled) lines.Add("• Server sync is ON: likes, saved playlists and your own playlists mirror your Yandex account (own playlists can be created, renamed, deleted and have tracks added/removed; every edit is server-first).");
                if (RecommendationsEnabled) lines.Add("• Personalization is ON: Home uses your Yandex feed and Now Playing may request similar tracks.");
                if (ListeningActivityEnabled) lines.Add("• Listening activity is ON: one compact /play-audio report per finished or skipped track; no continuous progress.");
            }
            lines.Add("• Theme changes apply live.");
            lines.Add("• 30-second previews play anonymously; sign-in unlocks full tracks where Yandex allows.");
            return string.Join("\n", lines);
        }
    }
    public string OptionalFeaturesSummary
    {
        get
        {
            if (!IsSignedIn) return "SIGN-IN REQUIRED";
            var count = (ServerSyncEnabled ? 1 : 0) + (RecommendationsEnabled ? 1 : 0) + (ListeningActivityEnabled ? 1 : 0);
            return count == 0 ? "ALL OFF · STRICT MODE" : $"{count} OF 3 ENABLED";
        }
    }
    public string ServerSyncStatus
    {
        get
        {
            if (!IsSignedIn) return "Sign in required";
            if (!ServerSyncEnabled) return "Off · likes and saved playlists stay on this device";
            if (IsFeatureBusy) return "Syncing with Yandex…";
            if (!string.IsNullOrWhiteSpace(_shell.Services.ServerSyncError)) return "Sync failed · " + _shell.Services.ServerSyncError;
            var last = _shell.Services.LastServerSync;
            return last is null
                ? "On · press Sync now to pull your Yandex library"
                : $"On · last sync {last.SyncedAt.ToLocalTime():HH:mm} · {last.Describe()}";
        }
    }
    public string RecommendationsStatus
    {
        get
        {
            if (!IsSignedIn) return "Sign in required";
            if (!RecommendationsEnabled) return "Off · shared non-personalized feed, no similar tracks";
            return "On · personal Home feed and 'More like this' suggestions in Now Playing";
        }
    }
    public string ListeningActivityStatus
    {
        get
        {
            if (!IsSignedIn) return "Sign in required";
            if (!RecommendationsEnabled) return "Unavailable · enable personalized recommendations first";
            if (!ListeningActivityEnabled) return "Off · nothing is reported";
            return "On · one compact /play-audio report per finished or skipped track";
        }
    }
    public string FeatureMessage { get => _featureMessage; private set { if (SetProperty(ref _featureMessage, value)) OnPropertyChanged(nameof(HasFeatureMessage)); } }
    public bool HasFeatureMessage => !string.IsNullOrWhiteSpace(FeatureMessage);
    public bool FeatureMessageIsError { get => _featureMessageIsError; private set => SetProperty(ref _featureMessageIsError, value); }

    public bool IsThemeSystem => _shell.Services.Settings.Theme == "System";
    public bool IsThemeLight => _shell.Services.Settings.Theme == "Light";
    public bool IsThemeDark => _shell.Services.Settings.Theme != "Light" && _shell.Services.Settings.Theme != "System";
    public string EffectiveThemeText => _shell.Services.Theme.EffectiveTheme == "Light" ? "Light theme active" : "Dark theme active";

    public bool AutoScrollToCurrentTrack => _shell.Services.Settings.AutoScrollToCurrentTrack;
    public string AutoScrollSwitchLabel => AutoScrollToCurrentTrack ? "ON" : "OFF";
    public string AutoScrollStatus => AutoScrollToCurrentTrack
        ? "On · open track lists follow the highlighted track when it changes, if that track is present in the list"
        : "Off · track lists keep your current scroll position";

    public bool IsProxySystem => _shell.Services.Settings.ProxyMode == ProxyMode.System;
    public bool IsProxyDirect => _shell.Services.Settings.ProxyMode == ProxyMode.Direct;
    public bool IsProxyCustom => _shell.Services.Settings.ProxyMode == ProxyMode.Custom;
    public string CustomProxyText { get => _customProxyText; set => SetProperty(ref _customProxyText, value); }
    public string ProxyDescriptionText { get => _proxyDescriptionText; private set => SetProperty(ref _proxyDescriptionText, value); }
    public string ProxyTechnicalText { get => _proxyTechnicalText; private set => SetProperty(ref _proxyTechnicalText, value); }
    public string ProxyModeText { get => _proxyModeText; private set => SetProperty(ref _proxyModeText, value); }
    public bool IsTesting { get => _isTesting; private set { if (SetProperty(ref _isTesting, value)) OnPropertyChanged(nameof(IsNotTesting)); } }
    public bool IsNotTesting => !IsTesting;
    public bool IsApplyingProxy { get => _isApplyingProxy; private set { if (SetProperty(ref _isApplyingProxy, value)) OnPropertyChanged(nameof(IsNotApplyingProxy)); } }
    public bool IsNotApplyingProxy => !IsApplyingProxy;
    public string ProxyTestMessage { get => _proxyTestMessage; private set { if (SetProperty(ref _proxyTestMessage, value)) OnPropertyChanged(nameof(HasProxyTestMessage)); } }
    public bool HasProxyTestMessage => !string.IsNullOrWhiteSpace(ProxyTestMessage);
    public bool ProxyTestSuccess { get => _proxyTestSuccess; private set => SetProperty(ref _proxyTestSuccess, value); }
    public bool HasProxyTestResult { get => _hasProxyTestResult; private set => SetProperty(ref _hasProxyTestResult, value); }

    public string CacheSizeText { get => _cacheSizeText; private set => SetProperty(ref _cacheSizeText, value); }
    public string CacheDetailsText { get => _cacheDetailsText; private set => SetProperty(ref _cacheDetailsText, value); }
    public string DataDirectory => UiPaths.DataDirectory;
    public string VersionText => "Version 3.2.3";
    public string BuildText => "Independent C# client for Yandex Music — rebuilt from the 4.54.8517.0 package";
    public string PrivacyRequestsText
    {
        get
        {
            var entries = _shell.Services.Audit.Entries;
            var blocked = entries.Count(e => e.Blocked || !e.Allowed);
            return $"{entries.Count} request{(entries.Count == 1 ? "" : "s")} this session · {blocked} blocked";
        }
    }
    public string PrivacyModeText => _shell.Services.AnyOptionalFeatureActive ? "Opt-in · extended allowlist" : "Strict · endpoint + host allowlist";
    public int PrivacyAllowedCount => _shell.Services.Audit.Entries.Count(e => e.Allowed && !e.Blocked);
    public int PrivacyBlockedCount => _shell.Services.Audit.Entries.Count(e => e.Blocked || !e.Allowed);

    public ICommand SetThemeCommand { get; }
    public ICommand ToggleAutoScrollCommand { get; }
    public ICommand SetSystemProxyCommand { get; }
    public ICommand SetDirectProxyCommand { get; }
    public ICommand ApplyCustomProxyCommand { get; }
    public ICommand TestConnectionCommand { get; }
    public ICommand OpenPrivacyCommand { get; }
    public ICommand RefreshCacheInfoCommand { get; }
    public ICommand ClearImageCacheCommand { get; }
    public ICommand ClearAudioCacheCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand ToggleServerSyncCommand { get; }
    public ICommand ToggleRecommendationsCommand { get; }
    public ICommand ToggleListeningActivityCommand { get; }
    public ICommand SyncServerNowCommand { get; }

    public SettingsViewModel(IShell shell)
    {
        _shell = shell;
        _customProxyText = shell.Services.Settings.CustomProxy ?? "";
        SetThemeCommand = new RelayCommand(p => SetTheme(p as string ?? "Dark"));
        ToggleAutoScrollCommand = new RelayCommand(ToggleAutoScroll);
        SetSystemProxyCommand = new AsyncRelayCommand(() => SetProxyModeAsync(ProxyMode.System), () => IsNotApplyingProxy);
        SetDirectProxyCommand = new AsyncRelayCommand(() => SetProxyModeAsync(ProxyMode.Direct), () => IsNotApplyingProxy);
        ApplyCustomProxyCommand = new AsyncRelayCommand(ApplyCustomProxyAsync, () => IsNotApplyingProxy);
        TestConnectionCommand = new AsyncRelayCommand(TestConnectionAsync, () => IsNotTesting);
        OpenPrivacyCommand = new AsyncRelayCommand(() => _shell.OpenPrivacyAsync());
        RefreshCacheInfoCommand = new RelayCommand(RefreshCacheInfo);
        ClearImageCacheCommand = new AsyncRelayCommand(ClearImageCacheAsync, () => IsNotTesting);
        ClearAudioCacheCommand = new AsyncRelayCommand(ClearAudioCacheAsync, () => IsNotTesting);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        ToggleServerSyncCommand = new AsyncRelayCommand(ToggleServerSyncAsync, () => CanToggleServerSync);
        ToggleRecommendationsCommand = new AsyncRelayCommand(ToggleRecommendationsAsync, () => CanToggleRecommendations);
        ToggleListeningActivityCommand = new AsyncRelayCommand(ToggleListeningActivityAsync, () => CanToggleListeningActivity);
        SyncServerNowCommand = new AsyncRelayCommand(SyncServerNowAsync, () => CanToggleServerSync && ServerSyncEnabled);
        _shell.Services.AuditChanged += OnAuditChanged;
        _shell.Services.ServerFeaturesChanged += OnServerFeaturesChanged;
        _shell.Services.AccountChanged += OnAccountChanged;
        RefreshProxyInfo();
        RefreshCacheInfo();
    }

    private void SetTheme(string theme)
    {
        _shell.Services.ApplyTheme(theme);
        OnPropertiesChanged(nameof(IsThemeSystem), nameof(IsThemeLight), nameof(IsThemeDark), nameof(EffectiveThemeText));
        _shell.ShowToast(theme == "System" ? "Theme follows Windows" : $"{theme} theme applied");
    }

    private void ToggleAutoScroll()
    {
        var settings = _shell.Services.Settings;
        settings.AutoScrollToCurrentTrack = !settings.AutoScrollToCurrentTrack;
        _shell.Services.SaveSettings();
        OnPropertiesChanged(nameof(AutoScrollToCurrentTrack), nameof(AutoScrollSwitchLabel), nameof(AutoScrollStatus));
        _shell.ShowToast(settings.AutoScrollToCurrentTrack
            ? "Auto-scroll to current track is ON"
            : "Auto-scroll to current track is OFF");
    }

    private async Task SetProxyModeAsync(ProxyMode mode)
    {
        if (IsApplyingProxy) return;
        IsApplyingProxy = true;
        try
        {
            _shell.Services.UpdateProxy(mode, mode == ProxyMode.Custom ? CustomProxyText : null);
            _shell.ShowToast(mode == ProxyMode.System ? "Using the Windows system proxy" : "Connected directly — proxy bypassed");
            RefreshProxyInfo();
            await TestConnectionAsync().ConfigureAwait(true);
        }
        catch (ProxyConfigurationException ex)
        {
            ProxyTestSuccess = false;
            ProxyTestMessage = ex.Message;
            ProxyTestMessage = "Proxy configuration problem: " + ex.Message;
            HasProxyTestResult = true;
            _shell.ShowToast("Could not apply that proxy configuration");
        }
        catch (Exception ex)
        {
            ProxyTestMessage = "Could not apply proxy settings: " + ex.Message;
            ProxyTestSuccess = false;
            HasProxyTestResult = true;
        }
        finally
        {
            IsApplyingProxy = false;
            OnPropertiesChanged(nameof(IsProxySystem), nameof(IsProxyDirect), nameof(IsProxyCustom));
            if (SetSystemProxyCommand is AsyncRelayCommand s1) s1.RaiseCanExecuteChanged();
            if (SetDirectProxyCommand is AsyncRelayCommand s2) s2.RaiseCanExecuteChanged();
            if (ApplyCustomProxyCommand is AsyncRelayCommand s3) s3.RaiseCanExecuteChanged();
        }
    }

    private async Task ApplyCustomProxyAsync()
    {
        if (IsApplyingProxy) return;
        var text = (CustomProxyText ?? "").Trim();
        if (text.Length == 0)
        {
            ProxyTestSuccess = false;
            ProxyTestMessage = "Enter a proxy address such as http://127.0.0.1:8080 or socks5://127.0.0.1:1080.";
            HasProxyTestResult = true;
            return;
        }
        await SetProxyModeAsync(ProxyMode.Custom).ConfigureAwait(true);
    }

    public async Task TestConnectionAsync()
    {
        if (IsTesting) return;
        IsTesting = true;
        try
        {
            ProxyTestMessage = "Testing through the current proxy…";
            HasProxyTestResult = true;
            var result = await _shell.Services.Client.TestConnectionAsync().ConfigureAwait(true);
            ProxyTestSuccess = result.Success;
            if (result.Success)
            {
                var auth = result.IsAuthenticated ? " · signed in" : " · anonymous";
                ProxyTestMessage = $"Connection OK · {(int?)result.StatusCode ?? 200} · {result.DurationMs} ms{auth}. Proxy: {DescribeCurrentProxy()}";
            }
            else
            {
                ProxyTestMessage = "Connection failed: " + (result.Error ?? "Unknown error") + ". Proxy: " + DescribeCurrentProxy();
            }
        }
        catch (Exception ex)
        {
            ProxyTestSuccess = false;
            ProxyTestMessage = "Connection test failed: " + ex.Message;
        }
        finally
        {
            IsTesting = false;
            if (TestConnectionCommand is AsyncRelayCommand tc) tc.RaiseCanExecuteChanged();
            if (RefreshCacheInfoCommand is RelayCommand rc) rc.RaiseCanExecuteChanged();
        }
    }

    private string DescribeCurrentProxy()
    {
        var p = _shell.Services.Client.Proxy;
        return string.IsNullOrWhiteSpace(p.Description) ? p.Mode.ToString() : p.Description;
    }

    private void RefreshProxyInfo()
    {
        var settings = _shell.Services.Settings;
        var p = _shell.Services.Client.Proxy;
        OnPropertiesChanged(nameof(IsProxySystem), nameof(IsProxyDirect), nameof(IsProxyCustom));
        ProxyModeText = settings.ProxyMode switch
        {
            ProxyMode.System => "Windows system proxy (WinINET)",
            ProxyMode.Direct => "Direct connection",
            _ => "Custom proxy"
        };
        ProxyDescriptionText = string.IsNullOrWhiteSpace(p.Description) ? ProxyModeText : p.Description;
        var parts = new List<string>();
        if (p.UseProxy) parts.Add("Proxy enabled");
        else parts.Add("No proxy");
        if (!string.IsNullOrWhiteSpace(p.EffectiveProxy)) parts.Add("Effective: " + p.EffectiveProxy);
        if (p.AutoConfigUrl is { Length: > 0 }) parts.Add("PAC: " + p.AutoConfigUrl);
        if (p.BypassList is { Length: > 0 }) parts.Add("Bypass: " + (p.BypassList.Length > 72 ? p.BypassList[..72] + "…" : p.BypassList));
        if (p.IsFailClosed) parts.Add("Fail-closed: no silent direct fallback");
        ProxyTechnicalText = string.Join(" · ", parts);
        var isSystem = settings.ProxyMode == ProxyMode.System;
        OnPropertiesChanged(nameof(IsProxySystem), nameof(IsProxyDirect), nameof(IsProxyCustom));
    }

    private void RefreshCacheInfo()
    {
        try
        {
            long imageBytes = 0, audioBytes = 0;
            int imageFiles = 0, audioFiles = 0;
            if (Directory.Exists(Path.Combine(UiPaths.CacheDirectory, "images")))
            {
                var files = new DirectoryInfo(Path.Combine(UiPaths.CacheDirectory, "images")).GetFiles("*", SearchOption.TopDirectoryOnly);
                imageFiles = files.Length;
                imageBytes = files.Sum(f => f.Length);
            }
            if (Directory.Exists(UiPaths.AudioCacheDirectory))
            {
                var files = new DirectoryInfo(UiPaths.AudioCacheDirectory).GetFiles("track-*", SearchOption.TopDirectoryOnly)
                    .Where(f => !f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase)).ToArray();
                audioFiles = files.Length;
                audioBytes = files.Sum(f => f.Length);
            }
            CacheSizeText = Format.Bytes(imageBytes + audioBytes);
            CacheDetailsText = $"{audioFiles} cached audio file{(audioFiles == 1 ? "" : "s")} ({Format.Bytes(audioBytes)}) · {imageFiles} cached cover{(imageFiles == 1 ? "" : "s")} ({Format.Bytes(imageBytes)})";
        }
        catch
        {
            CacheSizeText = "Unavailable";
            CacheDetailsText = "Could not read the cache directory.";
        }
    }

    private async Task ClearImageCacheAsync()
    {
        await ImageService.Instance.ClearAsync().ConfigureAwait(true);
        RefreshCacheInfo();
        _shell.ShowToast("Cover image cache cleared");
        if (ClearImageCacheCommand is AsyncRelayCommand c) c.RaiseCanExecuteChanged();
    }

    private async Task ClearAudioCacheAsync()
    {
        try
        {
            var current = _shell.Services.Audio.CurrentCachePath;
            foreach (var file in Directory.EnumerateFiles(UiPaths.AudioCacheDirectory, "track-*", SearchOption.TopDirectoryOnly))
            {
                if (string.Equals(file, current, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(file); } catch { }
            }
            RefreshCacheInfo();
            _shell.ShowToast("Audio cache cleared (currently playing file kept)");
        }
        catch
        {
            _shell.ShowToast("Could not clear all audio cache files");
        }
        await Task.CompletedTask;
        if (ClearAudioCacheCommand is AsyncRelayCommand c) c.RaiseCanExecuteChanged();
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(UiPaths.DataDirectory);
            Process.Start(new ProcessStartInfo(UiPaths.DataDirectory) { UseShellExecute = true });
        }
        catch
        {
            _shell.ShowToast("Could not open the data folder");
        }
    }

    // ------------------------------------------------------------------
    // Optional server features
    // ------------------------------------------------------------------

    private void OnServerFeaturesChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(OnServerFeaturesChanged);
            return;
        }
        RefreshFeatureState();
    }

    private void OnAccountChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(OnAccountChanged);
            return;
        }
        RefreshFeatureState();
    }

    private void RefreshFeatureState()
    {
        OnPropertiesChanged(
            nameof(IsSignedIn), nameof(ServerSyncEnabled), nameof(RecommendationsEnabled), nameof(ListeningActivityEnabled),
            nameof(IsFeatureBusy), nameof(CanToggleServerSync), nameof(CanToggleRecommendations), nameof(CanToggleListeningActivity),
            nameof(ServerSyncSwitchLabel), nameof(RecommendationsSwitchLabel), nameof(ListeningActivitySwitchLabel),
            nameof(GoodToKnowText),
            nameof(OptionalFeaturesSummary), nameof(ServerSyncStatus), nameof(RecommendationsStatus), nameof(ListeningActivityStatus),
            nameof(PrivacyModeText), nameof(PrivacyRequestsText));
        if (ToggleServerSyncCommand is AsyncRelayCommand ts) ts.RaiseCanExecuteChanged();
        if (ToggleRecommendationsCommand is AsyncRelayCommand tr) tr.RaiseCanExecuteChanged();
        if (ToggleListeningActivityCommand is AsyncRelayCommand tl) tl.RaiseCanExecuteChanged();
        if (SyncServerNowCommand is AsyncRelayCommand sn) sn.RaiseCanExecuteChanged();
    }

    private void SetFeatureMessage(string message, bool isError = false)
    {
        FeatureMessageIsError = isError;
        FeatureMessage = message;
    }

    private async Task ToggleServerSyncAsync()
    {
        if (_featureBusy) return;
        _featureBusy = true;
        RefreshFeatureState();
        try
        {
            var enable = !ServerSyncEnabled;
            if (enable)
            {
                SetFeatureMessage("Uploading local favorites once, then pulling your Yandex library…");
                var summary = await _shell.Services.SetServerSyncEnabledAsync(true).ConfigureAwait(true);
                SetFeatureMessage(summary is null ? "Server sync enabled." : "Synced with Yandex: " + summary.Describe() + ".");
                _shell.ShowToast("Server sync enabled · library and saved playlists now mirror Yandex");
            }
            else
            {
                await _shell.Services.SetServerSyncEnabledAsync(false).ConfigureAwait(true);
                SetFeatureMessage("Server sync off · favorites and playlists are local-only again.");
                _shell.ShowToast("Server sync disabled · local favorites kept");
            }
        }
        catch (Exception ex)
        {
            SetFeatureMessage("Server sync failed: " + ex.Message, true);
            _shell.ShowToast("Server sync failed · " + ex.Message);
        }
        finally
        {
            _featureBusy = false;
            RefreshFeatureState();
        }
    }

    private async Task ToggleRecommendationsAsync()
    {
        if (_featureBusy) return;
        _featureBusy = true;
        RefreshFeatureState();
        try
        {
            var enable = !RecommendationsEnabled;
            await _shell.Services.SetRecommendationsEnabledAsync(enable).ConfigureAwait(true);
            SetFeatureMessage(enable
                ? "Personalized recommendations on · Home now uses your personal feed and Now Playing can show 'More like this'."
                : "Personalized recommendations off · Home uses the shared non-personalized feed. Listening activity was also turned off.");
            _shell.ShowToast(enable ? "Personalized recommendations enabled" : "Recommendations off · shared feed restored");
        }
        catch (Exception ex)
        {
            SetFeatureMessage("Could not change recommendations: " + ex.Message, true);
        }
        finally
        {
            _featureBusy = false;
            RefreshFeatureState();
        }
    }

    private async Task ToggleListeningActivityAsync()
    {
        if (_featureBusy) return;
        _featureBusy = true;
        RefreshFeatureState();
        try
        {
            var enable = !ListeningActivityEnabled;
            await _shell.Services.SetListeningActivityEnabledAsync(enable).ConfigureAwait(true);
            SetFeatureMessage(enable
                ? "Listening activity on · one compact /play-audio report is sent when a track finishes or is skipped. No continuous progress, no history, no ads."
                : "Listening activity off · no playback reports are sent.");
            _shell.ShowToast(enable ? "Listening activity shared for recommendations" : "Listening activity off · nothing reported");
        }
        catch (Exception ex)
        {
            SetFeatureMessage("Could not change listening activity: " + ex.Message, true);
        }
        finally
        {
            _featureBusy = false;
            RefreshFeatureState();
        }
    }

    private async Task SyncServerNowAsync()
    {
        if (_featureBusy || !ServerSyncEnabled) return;
        _featureBusy = true;
        RefreshFeatureState();
        try
        {
            SetFeatureMessage("Syncing likes, saved playlists and your own playlists with Yandex…");
            var summary = await _shell.Services.SyncServerLibraryAsync(pushLocalFirst: !_shell.Services.Settings.ServerSyncInitialized).ConfigureAwait(true);
            SetFeatureMessage("Synced with Yandex: " + summary.Describe() + ".");
            _shell.ShowToast("Library synced with Yandex");
        }
        catch (Exception ex)
        {
            SetFeatureMessage("Sync failed: " + ex.Message, true);
            _shell.ShowToast("Sync failed · " + ex.Message);
        }
        finally
        {
            _featureBusy = false;
            RefreshFeatureState();
        }
    }

    private void OnAuditChanged()
    {
        OnPropertiesChanged(nameof(PrivacyRequestsText), nameof(PrivacyAllowedCount), nameof(PrivacyBlockedCount));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shell.Services.AuditChanged -= OnAuditChanged;
        _shell.Services.ServerFeaturesChanged -= OnServerFeaturesChanged;
        _shell.Services.AccountChanged -= OnAccountChanged;
    }
}
