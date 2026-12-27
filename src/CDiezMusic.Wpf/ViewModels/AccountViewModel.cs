using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class AccountViewModel : ObservableObject, IDisposable
{
    private readonly IShell _shell;
    private CancellationTokenSource? _deviceCts;
    private bool _isBusy;
    private bool _isDeviceFlowActive;
    private string _userCode = "";
    private string _verificationUrl = "https://ya.ru/device";
    private string _deviceStatus = "";
    private string _statusMessage = "";
    private bool _statusIsError;
    private bool _disposed;

    public bool IsSignedIn => _shell.Services.IsSignedIn;
    public bool IsAnonymous => !IsSignedIn;
    public bool IsServerSynced => _shell.Services.ServerSyncActive;
    public string FavoritesCardTitle => IsServerSynced ? "Favorites are synced with Yandex" : "Local favorites stay local";
    public string FavoritesCardText => IsServerSynced
        ? "Liked tracks, saved albums, artists and playlists, plus your own playlists, are kept in %LocalAppData%\\CDiezMusic\\library.json and mirrored with your Yandex account while Server library & playlist sync is on. Turn it off in Settings to return to local-only favorites. Telemetry, listening history and the playback queue still never leave this computer."
        : "Everything you save with the heart or Save buttons is stored only in %LocalAppData%\\CDiezMusic\\library.json. In this mode the app does not call the like, playlist-sync, play-count or listening-history endpoints, so your favorites and listening habits never leave this computer.";
    public bool HasPlus => _shell.Services.HasPlus;
    public string AccountName => _shell.Services.AccountName ?? "Yandex account";
    public string AccountLogin => string.IsNullOrWhiteSpace(_shell.Services.AccountLogin) ? "" : "@" + _shell.Services.AccountLogin;
    public string AccountUid => string.IsNullOrWhiteSpace(_shell.Services.AccountUid) ? "" : "ID " + _shell.Services.AccountUid;
    public string AvatarInitial => Format.Initials(AccountName);
    public string SubscriptionText => HasPlus ? "Yandex Plus active" : "Free account";
    public string SubscriptionHint => HasPlus
        ? "Your subscription is managed on Yandex; this client never touches your payment details."
        : "Full-length playback and personalised picks may be limited to a Plus subscription.";
    public string AccountStatusError => _shell.Services.AccountStatusError ?? "";
    public bool HasAccountStatusError => !string.IsNullOrEmpty(AccountStatusError);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
                OnPropertiesChanged(nameof(IsNotBusy), nameof(ShowStartButton), nameof(ShowDeviceBusy));
        }
    }
    public bool IsNotBusy => !IsBusy;
    public bool IsDeviceFlowActive
    {
        get => _isDeviceFlowActive;
        private set
        {
            if (SetProperty(ref _isDeviceFlowActive, value))
                OnPropertiesChanged(nameof(ShowStartButton), nameof(ShowDeviceCodePanel), nameof(CanOpenVerification));
        }
    }
    public bool ShowStartButton => IsAnonymous && !IsDeviceFlowActive && !IsBusy;
    public bool ShowDeviceCodePanel => IsDeviceFlowActive;
    public bool ShowDeviceBusy => IsBusy && IsAnonymous;
    public string UserCode { get => _userCode; private set => SetProperty(ref _userCode, value); }
    public string VerificationUrl { get => _verificationUrl; private set => SetProperty(ref _verificationUrl, value); }
    public string DeviceStatus { get => _deviceStatus; private set => SetProperty(ref _deviceStatus, value); }
    public string StatusMessage { get => _statusMessage; private set { if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(HasStatusMessage)); } }
    public bool StatusIsError { get => _statusIsError; private set => SetProperty(ref _statusIsError, value); }
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public ICommand StartDeviceFlowCommand { get; }
    public ICommand CancelDeviceFlowCommand { get; }
    public ICommand CopyCodeCommand { get; }
    public ICommand OpenVerificationUrlCommand { get; }
    public ICommand SignOutCommand { get; }
    public ICommand RefreshAccountCommand { get; }
    public ICommand NavigateHomeCommand { get; }
    public ICommand StartTokenHelpCommand { get; }

    public AccountViewModel(IShell shell)
    {
        _shell = shell;
        _shell.Services.AccountChanged += OnAccountChanged;
        _shell.Services.ServerFeaturesChanged += OnServerFeaturesChanged;
        StartDeviceFlowCommand = new AsyncRelayCommand(StartDeviceFlowAsync);
        CancelDeviceFlowCommand = new RelayCommand(CancelDeviceFlow);
        CopyCodeCommand = new RelayCommand(CopyCode);
        OpenVerificationUrlCommand = new RelayCommand(OpenVerificationUrl);
        SignOutCommand = new AsyncRelayCommand(SignOutAsync, () => IsSignedIn);
        RefreshAccountCommand = new AsyncRelayCommand(RefreshAsync, () => IsSignedIn && IsNotBusy);
        NavigateHomeCommand = new AsyncRelayCommand(() => _shell.NavigateHomeAsync(), () => true);
        StartTokenHelpCommand = new RelayCommand(() => SetStatus("Paste a Yandex Music OAuth token below. We validate it once with /account/status and store it encrypted with Windows DPAPI.", false));
    }

    private void OnAccountChanged()
    {
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(RaiseAllAccountProperties);
            return;
        }
        RaiseAllAccountProperties();
    }

    private void OnServerFeaturesChanged()
    {
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => OnPropertiesChanged(nameof(IsServerSynced), nameof(FavoritesCardTitle), nameof(FavoritesCardText)));
            return;
        }
        OnPropertiesChanged(nameof(IsServerSynced), nameof(FavoritesCardTitle), nameof(FavoritesCardText));
    }

    private void RaiseAllAccountProperties()
    {
        OnPropertiesChanged(nameof(IsSignedIn), nameof(IsAnonymous), nameof(HasPlus), nameof(AccountName),
            nameof(AccountLogin), nameof(AccountUid), nameof(AvatarInitial), nameof(SubscriptionText),
            nameof(SubscriptionHint), nameof(AccountStatusError), nameof(HasAccountStatusError),
            nameof(IsServerSynced), nameof(FavoritesCardTitle), nameof(FavoritesCardText),
            nameof(ShowStartButton), nameof(ShowDeviceCodePanel), nameof(ShowDeviceBusy));
        if (SignOutCommand is AsyncRelayCommand so) so.RaiseCanExecuteChanged();
        if (RefreshAccountCommand is AsyncRelayCommand ra) ra.RaiseCanExecuteChanged();
        if (StartDeviceFlowCommand is AsyncRelayCommand sd) sd.RaiseCanExecuteChanged();
    }

    private async Task StartDeviceFlowAsync()
    {
        if (IsBusy) return;
        CancelDeviceFlow();
        _deviceCts = new CancellationTokenSource();
        var ct = _deviceCts.Token;
        IsBusy = true;
        StatusIsError = false;
        StatusMessage = "";
        DeviceStatus = "Requesting a one-time code from Yandex…";
        try
        {
            var code = await _shell.Services.Client.RequestDeviceCodeAsync(ct).ConfigureAwait(true);
            UserCode = code.UserCode;
            VerificationUrl = string.IsNullOrWhiteSpace(code.VerificationUrl) ? "https://ya.ru/device" : code.VerificationUrl;
            IsDeviceFlowActive = true;
            DeviceStatus = $"Open {DisplayHost(VerificationUrl)} in your browser, enter the code, and approve access. This code expires in {Math.Max(1, code.ExpiresIn / 60)} minutes.";
            OnPropertiesChanged(nameof(CanOpenVerification), nameof(VerificationHost));
            IsBusy = false;
            await PollDeviceAsync(code, ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            DeviceStatus = "Sign-in was cancelled.";
        }
        catch (Exception ex)
        {
            IsDeviceFlowActive = false;
            DeviceStatus = HumanizeDeviceError(ex);
        }
        finally
        {
            IsBusy = false;
            RaiseAllAccountProperties();
        }
    }

    private async Task PollDeviceAsync(DeviceCodeResponse code, CancellationToken ct)
    {
        var interval = Math.Clamp(code.Interval <= 0 ? 5 : code.Interval, 2, 15);
        var deadline = DateTime.Now.AddSeconds(Math.Clamp(code.ExpiresIn <= 0 ? 300 : code.ExpiresIn, 30, 900));
        while (!ct.IsCancellationRequested && DateTime.Now < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), ct).ConfigureAwait(true);
            if (ct.IsCancellationRequested) break;
            OAuthToken? token;
            try
            {
                token = await _shell.Services.Client.PollDeviceTokenAsync(code.DeviceCode, ct).ConfigureAwait(true);
            }
            catch (YandexAuthException ex)
            {
                IsDeviceFlowActive = false;
                DeviceStatus = ex.ErrorCode switch
                {
                    "access_denied" => "Access was declined. You can try again whenever you like.",
                    "expired_token" => "The code has expired. Request a new one to continue.",
                    "invalid_grant" => "The code expired or was already used. Request a new one.",
                    _ => "Sign-in did not complete. Request a new code and try again."
                };
                return;
            }
            if (token is null)
            {
                DeviceStatus = $"Waiting for confirmation… Keep this window open. Code {UserCode} · {DisplayHost(VerificationUrl)}";
                continue;
            }
            IsDeviceFlowActive = false; // pending poll loop may still be running; polling stops below
            await _shell.Services.CompleteDeviceLoginAsync(token, ct).ConfigureAwait(true);
            SetStatus($"Signed in as {_shell.Services.AccountName ?? "Yandex account"}.", false);
            _shell.ShowToast("Signed in to Yandex Music");
            _shell.Services.SaveSettings();
            CancelDeviceFlow();
            return;
        }
        if (!ct.IsCancellationRequested)
        {
            IsDeviceFlowActive = false;
            DeviceStatus = "The sign-in code expired. Request a new one to continue.";
        }
    }

    private void CancelDeviceFlow()
    {
        try { _deviceCts?.Cancel(); } catch { }
        _deviceCts?.Dispose();
        _deviceCts = null;
        IsDeviceFlowActive = false;
    }

    public async Task<bool> SubmitTokenAsync(string token)
    {
        if (IsBusy) return false;
        IsBusy = true;
        StatusIsError = false;
        StatusMessage = "Checking the token with Yandex Music…";
        try
        {
            var error = await _shell.Services.ValidateAndStoreTokenAsync(token).ConfigureAwait(true);
            if (error is not null)
            {
                StatusIsError = true;
                StatusMessage = error;
                return false;
            }
            SetStatus($"Signed in as {_shell.Services.AccountName ?? "Yandex account"}.", false);
            _shell.ShowToast("Signed in to Yandex Music");
            return true;
        }
        catch (Exception ex)
        {
            StatusIsError = true;
            StatusMessage = ex is TaskCanceledException or TimeoutException
                ? "The request timed out. Check the system proxy and try again."
                : "Could not validate the token. Check the connection and try again.";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SignOutAsync()
    {
        CancelDeviceFlow();
        await _shell.Services.SignOutAsync().ConfigureAwait(true);
        SetStatus("Signed out. Your local favorites stay on this PC; the encrypted token was deleted.", false);
        _shell.ShowToast("Signed out");
    }

    private async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var ok = await _shell.Services.TryLoadAccountAsync().ConfigureAwait(true);
            SetStatus(ok ? "Account refreshed." : "Could not refresh the account status. Check the connection.", !ok);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void CopyCode()
    {
        if (string.IsNullOrWhiteSpace(UserCode)) return;
        try
        {
            Clipboard.SetText(UserCode);
            _shell.ShowToast("Code copied");
        }
        catch
        {
            _shell.ShowToast("Could not access the clipboard. Select the code and copy it manually.");
        }
    }

    private void OpenVerificationUrl()
    {
        try
        {
            var url = string.IsNullOrWhiteSpace(VerificationUrl) ? "https://ya.ru/device" : VerificationUrl;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                _shell.ShowToast("The sign-in provider returned an unsafe verification URL.");
                return;
            }
            var host = uri.Host;
            if (!(host.Equals("ya.ru", StringComparison.OrdinalIgnoreCase) ||
                  host.EndsWith(".yandex.ru", StringComparison.OrdinalIgnoreCase) ||
                  host.Equals("yandex.ru", StringComparison.OrdinalIgnoreCase)))
            {
                _shell.ShowToast("The sign-in provider returned an unexpected verification host.");
                return;
            }
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            _shell.ShowToast("Could not open the browser. Copy the address manually.");
        }
    }

    private void SetStatus(string message, bool error)
    {
        StatusIsError = error;
        StatusMessage = message;
    }

    private static string DisplayHost(string url)
    {
        try { return new Uri(url).Host; } catch { return "ya.ru/device"; }
    }

    public string VerificationHost => DisplayHost(VerificationUrl);
    public bool CanOpenVerification => IsDeviceFlowActive;

    private static string HumanizeDeviceError(Exception ex)
    {
        if (ex is ProxyConfigurationException) return "The system proxy configuration cannot be used. Check Settings → Connection.";
        if (ex is TaskCanceledException or TimeoutException) return "The sign-in service timed out. Check the system proxy and try again.";
        if (ex is YandexAuthException auth) return "Yandex rejected the sign-in request: " + (auth.ErrorDescription ?? auth.ErrorCode ?? auth.Message);
        if (ex is YandexApiException api) return api.StatusCode == 401
            ? "Yandex rejected the sign-in request. Request a new code and try again."
            : "The sign-in service returned an error. Please try again.";
        return "Could not start sign-in. Check the connection and try again.";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shell.Services.AccountChanged -= OnAccountChanged;
        _shell.Services.ServerFeaturesChanged -= OnServerFeaturesChanged;
        CancelDeviceFlow();
    }
}
