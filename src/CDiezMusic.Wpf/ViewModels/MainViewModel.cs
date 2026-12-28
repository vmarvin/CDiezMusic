using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class NavItemViewModel : ObservableObject
{
    private bool _isSelected;
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public Geometry? Icon { get; init; }
    public ICommand SelectCommand { get; init; } = null!;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class MainViewModel : ObservableObject, IShell, IDisposable
{
    private sealed record PageState(object Page, string? NavKey, bool Secondary);

    private static readonly HashSet<string> PersistedTabs = new(StringComparer.Ordinal)
    {
        "home", "stations", "podcasts", "tracks", "albums", "artists", "playlists", "files", "settings", "account"
    };

    private readonly Stack<PageState> _backStack = new();
    private HomeViewModel? _homeVm;
    private bool _homeLoaded;
    private string? _currentNavKey;
    private bool _showBackButton;
    private object? _currentPage;
    private string _searchText = "";
    private string _accountName = "Sign in";
    private string _accountSubtitle = "Anonymous · no account";
    private string _avatarInitial = "?";
    private bool _isSignedIn;
    private string _toastText = "";
    private bool _isToastVisible;
    private CancellationTokenSource? _toastCts;
    private string _windowTitle = "C-Diez Music — Music in C#";
    private bool _disposed;

    public AppServices Services { get; }
    public PlayerViewModel Player { get; }

    public ObservableCollection<NavItemViewModel> PrimaryNavItems { get; } = new();
    public ObservableCollection<NavItemViewModel> LibraryNavItems { get; } = new();
    public ObservableCollection<NavItemViewModel> FooterNavItems { get; } = new();

    public object? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }
    public bool ShowBackButton { get => _showBackButton; private set => SetProperty(ref _showBackButton, value); }
    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) OnPropertyChanged(nameof(HasSearchText)); }
    }
    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);
    public string AccountName { get => _accountName; private set => SetProperty(ref _accountName, value); }
    public string AccountSubtitle { get => _accountSubtitle; private set => SetProperty(ref _accountSubtitle, value); }
    public string AvatarInitial { get => _avatarInitial; private set => SetProperty(ref _avatarInitial, value); }
    public bool IsSignedIn { get => _isSignedIn; private set => SetProperty(ref _isSignedIn, value); }
    public string PrivacySummaryText => Services.AnyOptionalFeatureActive ? "Opt-in features ON" : "Strict privacy";
    /// <summary>Playback option: follow the current track in open virtualized track lists. Bound by views.</summary>
    public bool AutoScrollToCurrentTrack => Services.Settings.AutoScrollToCurrentTrack;
    public string WindowTitle { get => _windowTitle; private set => SetProperty(ref _windowTitle, value); }
    public string ToastText { get => _toastText; private set => SetProperty(ref _toastText, value); }
    public bool IsToastVisible { get => _isToastVisible; private set => SetProperty(ref _isToastVisible, value); }

    public ICommand BackCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand OpenAccountCommand { get; }
    public ICommand OpenPrivacyCommand { get; }
    public ICommand RefreshCurrentPageCommand { get; }
    public ICommand FocusContentCommand { get; }
    public ICommand NavigateHomeCommand { get; }

    public MainViewModel(AppServices services)
    {
        Services = services;
        ImageService.Instance.FetchBytesAsync = (url, size, ct) => Services.Client.GetImageBytesAsync(url, size, ct);
        Player = new PlayerViewModel(this);
        Player.PropertyChanged += OnPlayerPropertyChanged;
        Services.AccountChanged += OnAccountChanged;
        Services.ServerFeaturesChanged += OnServerFeaturesChanged;
        Services.SettingsChanged += OnSettingsChanged;
        BackCommand = new RelayCommand(GoBack);
        SearchCommand = new AsyncRelayCommand(SearchFromSearchBoxAsync);
        ClearSearchCommand = new AsyncRelayCommand(ClearSearchAsync);
        OpenAccountCommand = new RelayCommand(OpenAccount);
        OpenPrivacyCommand = new AsyncRelayCommand(OpenPrivacyAsync);
        RefreshCurrentPageCommand = new AsyncRelayCommand(RefreshCurrentPageAsync);
        FocusContentCommand = new RelayCommand(() => Keyboard.ClearFocus());
        NavigateHomeCommand = new AsyncRelayCommand(NavigateHomeAsync);
        BuildNav();
        UpdateAccountUi();
    }

    private Geometry? Icon(string key) => Application.Current?.TryFindResource(key) as Geometry;

    private void BuildNav()
    {
        PrimaryNavItems.Add(Nav("home", "Home", "IconHome"));
        PrimaryNavItems.Add(Nav("stations", "Stations", "IconStations"));
        PrimaryNavItems.Add(Nav("podcasts", "Podcasts and books", "IconPodcasts"));
        LibraryNavItems.Add(Nav("tracks", "Tracks", "IconTracks"));
        LibraryNavItems.Add(Nav("albums", "Albums", "IconAlbums"));
        LibraryNavItems.Add(Nav("artists", "Artists", "IconArtists"));
        LibraryNavItems.Add(Nav("playlists", "Playlists", "IconPlaylists"));
        LibraryNavItems.Add(Nav("downloads", "Downloads", "IconDownload"));
        LibraryNavItems.Add(Nav("files", "My files", "IconFiles"));
        FooterNavItems.Add(Nav("settings", "Settings", "IconSettings"));
    }

    private NavItemViewModel Nav(string key, string title, string iconKey) => new()
    {
        Key = key,
        Title = title,
        Icon = Icon(iconKey),
        SelectCommand = new RelayCommand(() => _ = NavigateSectionAsync(key))
    };

    public async Task InitializeAsync()
    {
        // Validate a stored token if present, then load the Home feed. Without a token,
        // no account request is made at all (privacy minimisation).
        if (Services.IsSignedIn)
        {
            try { await Services.TryLoadAccountAsync().ConfigureAwait(true); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Account init: " + ex.Message); }
        }
        UpdateAccountUi();

        // Restore the last sidebar tab exactly as it was left. Secondary pages (album, playlist,
        // privacy, queue, now playing) intentionally fall back to their parent sidebar tab.
        // Only fall back to Home on first run or when state.json is missing/corrupt.
        var restoredTab = NormalizeTab(Services.State.LastTab);
        if (restoredTab == "home")
            await NavigateHomeAsync().ConfigureAwait(true);
        else
            await NavigateSectionAsync(restoredTab, pushHistory: false).ConfigureAwait(true);

        // Restore the last queue/track/position in the background (paused, from the local audio
        // cache only) so the window and the restored tab appear immediately.
        _ = Player.RestoreLastPlaybackAsync();
    }

    private static string NormalizeTab(string? key)
        => key is not null && PersistedTabs.Contains(key) ? key : "home";

    private void PersistTab(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || !PersistedTabs.Contains(key)) return;
        if (string.Equals(Services.State.LastTab, key, StringComparison.Ordinal)) return;
        Services.State.LastTab = key;
        Services.SaveState();
    }

    public async Task NavigateHomeAsync()
    {
        _homeVm ??= new HomeViewModel(this);
        NavigateTo(_homeVm, "home", secondary: false);
        if (!_homeLoaded || _homeVm.IsDemo || _homeVm.HasError)
        {
            await _homeVm.LoadAsync().ConfigureAwait(true);
            _homeLoaded = !_homeVm.HasError;
        }
    }

    private async Task NavigateSectionAsync(string key, bool pushHistory = true)
    {
        var perf = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            switch (key)
            {
                case "home":
                    await NavigateHomeAsync().ConfigureAwait(true);
                    break;
                case "stations":
                    NavigateTo(new StationsViewModel(this), "stations", false, pushHistory);
                    break;
                case "podcasts":
                {
                    var vm = new PodcastsViewModel(this);
                    NavigateTo(vm, "podcasts", false, pushHistory);
                    await vm.LoadAsync().ConfigureAwait(true);
                    break;
                }
                case "tracks":
                    NavigateTo(new MyTracksViewModel(this), "tracks", false, pushHistory);
                    break;
                case "albums":
                    NavigateTo(new MyAlbumsViewModel(this), "albums", false, pushHistory);
                    break;
                case "artists":
                    NavigateTo(new MyArtistsViewModel(this), "artists", false, pushHistory);
                    break;
                case "playlists":
                    NavigateTo(new MyPlaylistsViewModel(this), "playlists", false, pushHistory);
                    break;
                case "downloads":
                    NavigateTo(new DownloadsViewModel(this), "downloads", false, pushHistory);
                    break;
                case "files":
                    NavigateTo(new MyFilesViewModel(this), "files", false, pushHistory);
                    break;
                case "settings":
                    NavigateTo(new SettingsViewModel(this), "settings", false, pushHistory);
                    break;
                case "account":
                    NavigateTo(new AccountViewModel(this), "account", false, pushHistory);
                    break;
            }
            if (Application.Current?.Dispatcher is { } dispatcher)
            {
                _ = dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,
                    new Action(() => PerfLog.Write("nav-idle:" + key, perf.Elapsed.TotalMilliseconds)));
            }
        }
        catch (Exception ex)
        {
            ShowToast("Could not open that page: " + ex.Message);
        }
        finally
        {
            PerfLog.Write("nav:" + key, perf.Elapsed.TotalMilliseconds);
        }
    }

    private void NavigateTo(object page, string? navKey, bool secondary, bool pushHistory = true)
    {
        if (pushHistory && CurrentPage is not null)
            _backStack.Push(new PageState(CurrentPage, _currentNavKey, _showBackButton));
        CurrentPage = page;
        _currentNavKey = navKey;
        ShowBackButton = secondary;
        SetNavSelected(navKey);
        if (!secondary) PersistTab(navKey);
    }

    private void SetNavSelected(string? key)
    {
        foreach (var item in PrimaryNavItems.Concat(LibraryNavItems).Concat(FooterNavItems))
            item.IsSelected = key is not null && string.Equals(item.Key, key, StringComparison.Ordinal);
    }

    public void GoBack()
    {
        if (_backStack.Count == 0)
        {
            _ = NavigateHomeAsync();
            return;
        }
        var state = _backStack.Pop();
        CurrentPage = state.Page;
        _currentNavKey = state.NavKey;
        ShowBackButton = state.Secondary;
        SetNavSelected(state.NavKey);
        if (!state.Secondary) PersistTab(state.NavKey);
    }

    public void OpenSettings() => _ = NavigateSectionAsync("settings");

    public void OpenAccount() => _ = NavigateSectionAsync("account");

    public async Task OpenPrivacyAsync()
    {
        if (CurrentPage is PrivacyViewModel) return;
        NavigateTo(new PrivacyViewModel(this), _currentNavKey, secondary: true);
        await Task.CompletedTask;
    }

    public void OpenQueue()
    {
        if (CurrentPage is QueueViewModel) { GoBack(); return; }
        NavigateTo(new QueueViewModel(this), _currentNavKey, secondary: true);
    }

    public void OpenNowPlaying()
    {
        if (CurrentPage is PlayerViewModel) { GoBack(); return; }
        NavigateTo(Player, _currentNavKey, secondary: true);
    }

    public void OpenAlbum(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var vm = new AlbumViewModel(this, id);
        NavigateTo(vm, _currentNavKey, secondary: true);
        _ = LoadAfterNavigateAsync(vm);
    }

    public void OpenArtist(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var vm = new ArtistViewModel(this, id);
        NavigateTo(vm, _currentNavKey, secondary: true);
        _ = LoadAfterNavigateAsync(vm);
    }

    public void OpenPlaylist(Playlist playlist)
    {
        if (playlist is null) return;
        var key = !string.IsNullOrWhiteSpace(playlist.PlaylistUuid) ? playlist.PlaylistUuid! : playlist.Uid + ":" + playlist.Kind;
        var vm = new PlaylistViewModel(this, key, playlist);
        NavigateTo(vm, _currentNavKey, secondary: true);
        _ = LoadAfterNavigateAsync(vm);
    }

    private async Task LoadAfterNavigateAsync(LoadablePageViewModel vm)
    {
        var perf = System.Diagnostics.Stopwatch.StartNew();
        try { await vm.LoadAsync().ConfigureAwait(true); }
        catch (Exception ex) { ShowToast("Could not load the page: " + ex.Message); }
        finally
        {
            PerfLog.Write("page-load:" + vm.GetType().Name, perf.Elapsed.TotalMilliseconds);
            if (Application.Current?.Dispatcher is { } dispatcher)
            {
                _ = dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,
                    new Action(() => PerfLog.Write("page-idle:" + vm.GetType().Name, perf.Elapsed.TotalMilliseconds)));
            }
        }
    }

    private async Task RefreshCurrentPageAsync()
    {
        switch (CurrentPage)
        {
            case HomeViewModel h:
                await h.LoadAsync().ConfigureAwait(true);
                _homeLoaded = !h.HasError;
                break;
            case LoadablePageViewModel l:
                await l.LoadAsync().ConfigureAwait(true);
                break;
            case MyMusicPageViewModel m:
                m.Reload();
                break;
            case SearchViewModel s:
                s.RetryCommand.Execute(null);
                break;
        }
    }

    public void RefreshCurrentPage() => _ = RefreshCurrentPageAsync();

    private async Task SearchFromSearchBoxAsync()
    {
        var query = (SearchText ?? "").Trim();
        if (query.Length == 0)
        {
            await NavigateHomeAsync().ConfigureAwait(true);
            return;
        }
        await SearchFromShellAsync(query).ConfigureAwait(true);
    }

    public async Task SearchFromShellAsync(string query)
    {
        query = (query ?? "").Trim();
        SearchText = query;
        if (query.Length == 0)
        {
            await NavigateHomeAsync().ConfigureAwait(true);
            return;
        }
        if (CurrentPage is SearchViewModel existing)
        {
            await existing.SearchAsync(query).ConfigureAwait(true);
            return;
        }
        var vm = new SearchViewModel(this, query);
        NavigateTo(vm, _currentNavKey, secondary: true);
        await vm.SearchAsync(query).ConfigureAwait(true);
    }

    private async Task ClearSearchAsync()
    {
        SearchText = "";
        if (CurrentPage is SearchViewModel s)
            await s.SearchAsync("").ConfigureAwait(true);
        await Task.CompletedTask;
    }

    public async void ToggleTrackLike(Track track)
    {
        if (track is null) return;
        if (Services.ServerSyncActive)
        {
            try
            {
                var liked = await Services.ToggleTrackLikeAsync(track).ConfigureAwait(true);
                LikeStateBus.NotifyTrack(track.Id);
                ShowToast(liked ? "Added to My Music · synced with Yandex" : "Removed from My Music · synced with Yandex");
            }
            catch (Exception ex)
            {
                LikeStateBus.NotifyTrack(track.Id);
                ShowToast("Yandex sync failed: " + ex.Message);
            }
            return;
        }
        var localLiked = Services.Library.ToggleTrackLike(track);
        LikeStateBus.NotifyTrack(track.Id);
        ShowToast(localLiked ? "Added to My Music · stored locally" : "Removed from My Music");
    }

    public void PlayQueue(IReadOnlyList<Track> tracks, int index, string? contextTitle = null, bool shuffle = false)
    {
        if (tracks.Count == 0) return;
        Player.PlayQueue(tracks, index, contextTitle, shuffle);
    }

    public void PlayFromRow(Track track, IReadOnlyList<Track> queue, int index, string? contextTitle = null) =>
        Player.PlayFromRow(track, queue, index, contextTitle);

    public async Task PlayAlbumAsync(string id)
    {
        try
        {
            var album = await Services.Client.GetAlbumAsync(id).ConfigureAwait(true);
            var tracks = album.Tracks;
            if (tracks.Count == 0) { ShowToast("This album has no playable tracks."); return; }
            Player.PlayQueue(tracks, 0, album.Title);
        }
        catch (Exception ex) { ShowToast(DescribeError(ex, "Could not start this album.")); }
    }

    public async Task PlayArtistAsync(string id)
    {
        try
        {
            var detail = await Services.Client.GetArtistAsync(id).ConfigureAwait(true);
            var tracks = detail.PopularTracks.Count > 0 ? detail.PopularTracks : detail.Tracks;
            if (tracks.Count == 0) { ShowToast("No popular tracks for this artist right now."); return; }
            Player.PlayQueue(tracks, 0, $"{detail.Artist.Name} — popular tracks");
        }
        catch (Exception ex) { ShowToast(DescribeError(ex, "Could not start this artist.")); }
    }

    public async Task PlayPlaylistAsync(Playlist playlist)
    {
        try
        {
            var model = playlist;
            if (model.Tracks.Count == 0)
            {
                var key = !string.IsNullOrWhiteSpace(model.PlaylistUuid) ? model.PlaylistUuid! : model.Uid + ":" + model.Kind;
                model = await Services.Client.GetPlaylistAsync(key).ConfigureAwait(true);
            }
            var tracks = model.Tracks;
            if (tracks.Count == 0) { ShowToast("This playlist has no playable tracks."); return; }
            Player.PlayQueue(tracks, 0, model.Title);
        }
        catch (Exception ex) { ShowToast(DescribeError(ex, "Could not start this playlist.")); }
    }

    public void ShowToast(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(() => ShowToast(message));
            return;
        }
        ToastText = message;
        IsToastVisible = true;
        _toastCts?.Cancel();
        _toastCts?.Dispose();
        var cts = new CancellationTokenSource();
        _toastCts = cts;
        _ = HideToastLaterAsync(cts.Token);
    }

    private async Task HideToastLaterAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(2800, ct).ConfigureAwait(true);
            if (!ct.IsCancellationRequested) IsToastVisible = false;
        }
        catch (OperationCanceledException) { }
    }

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerViewModel.TitleText) or nameof(PlayerViewModel.HasTrack))
        {
            WindowTitle = Player.HasTrack ? $"{Player.TitleText} — C-Diez Music" : "C-Diez Music — Music in C#";
        }
    }

    private void OnAccountChanged() => UpdateAccountUi();

    private void OnServerFeaturesChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(OnServerFeaturesChanged);
            return;
        }
        // Feed personalization, similar tracks and optional sync state changed.
        // Home reloads next time it is opened, using the new effective mode.
        _homeLoaded = false;
        OnPropertyChanged(nameof(PrivacySummaryText));
    }

    private void OnSettingsChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(() => OnSettingsChanged());
            return;
        }
        OnPropertyChanged(nameof(AutoScrollToCurrentTrack));
    }

    private void UpdateAccountUi()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(UpdateAccountUi);
            return;
        }
        var wasSignedIn = IsSignedIn;
        IsSignedIn = Services.IsSignedIn;
        if (wasSignedIn != IsSignedIn)
        {
            // Optional account-bound features are disabled on sign-out; rebuild Home next time it opens.
            _homeVm = null;
            _homeLoaded = false;
        }
        if (IsSignedIn)
        {
            AccountName = string.IsNullOrWhiteSpace(Services.AccountName) ? "Yandex account" : Services.AccountName!;
            AccountSubtitle = Services.AccountStatusKnown
                ? (Services.HasPlus ? "Yandex Plus active" : "Signed in · free account")
                : "Signed in";
            AvatarInitial = Format.Initials(AccountName);
        }
        else
        {
            AccountName = "Sign in";
            AccountSubtitle = "Anonymous · no account";
            AvatarInitial = "?";
        }
        OnPropertiesChanged(nameof(IsSignedIn), nameof(AccountName), nameof(AccountSubtitle), nameof(AvatarInitial));
    }

    private static string DescribeError(Exception ex, string fallback)
    {
        if (ex is ProxyConfigurationException) return "The system proxy configuration cannot be used. Check Settings → Connection.";
        if (ex is EndpointBlockedException) return "Blocked by the privacy allowlist.";
        if (ex is YandexApiException api)
        {
            return api.StatusCode switch
            {
                401 => "Sign in to access this content.",
                403 => "This content is not available for your account or region.",
                404 => "This content was not found.",
                429 => "The music service is rate-limiting requests. Please wait a moment.",
                _ => fallback
            };
        }
        if (ex is TaskCanceledException or TimeoutException) return "The request timed out. Check the system proxy and try again.";
        return fallback;
    }

    public void SaveOnClose()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_currentNavKey) && PersistedTabs.Contains(_currentNavKey))
                Services.State.LastTab = _currentNavKey;
            Player.SavePlaybackState();
            Services.SaveOnClose();
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _toastCts?.Cancel(); } catch { }
        Player.PropertyChanged -= OnPlayerPropertyChanged;
        Services.AccountChanged -= OnAccountChanged;
        Services.SettingsChanged -= OnSettingsChanged;
    }
}
