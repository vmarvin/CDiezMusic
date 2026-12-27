using System.Collections.ObjectModel;
using System.Windows.Input;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class SearchViewModel : ObservableObject
{
    private readonly IShell _shell;
    private string _query;
    private string _activeTab = "all";
    private bool _isLoading;
    private bool _hasError;
    private string? _errorMessage;
    private bool _isDemo;
    private bool _hasSearched;
    private string _summary = "";
    private int _requestVersion;

    public ObservableCollection<TrackItemViewModel> Tracks { get; } = new();
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = new();
    public ObservableCollection<ArtistCardViewModel> Artists { get; } = new();
    public ObservableCollection<PlaylistCardViewModel> Playlists { get; } = new();
    public ObservableCollection<AlbumCardViewModel> Podcasts { get; } = new();

    public string Query { get => _query; private set => SetProperty(ref _query, value); }
    public bool IsLoading { get => _isLoading; private set { if (SetProperty(ref _isLoading, value)) OnPropertiesChanged(nameof(ShowResults), nameof(ShowEmpty), nameof(ShowWelcome)); } }
    public bool HasError { get => _hasError; private set { if (SetProperty(ref _hasError, value)) OnPropertiesChanged(nameof(ShowResults), nameof(ShowEmpty), nameof(ShowWelcome)); } }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public bool IsDemo { get => _isDemo; private set { if (SetProperty(ref _isDemo, value)) OnPropertyChanged(nameof(ShowDemoBanner)); } }
    public bool HasSearched { get => _hasSearched; private set { if (SetProperty(ref _hasSearched, value)) OnPropertiesChanged(nameof(ShowResults), nameof(ShowEmpty), nameof(ShowWelcome)); } }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

    public bool HasTracks => Tracks.Count > 0;
    public bool HasAlbums => Albums.Count > 0;
    public bool HasArtists => Artists.Count > 0;
    public bool HasPlaylists => Playlists.Count > 0;
    public bool HasPodcasts => Podcasts.Count > 0;
    public bool HasAnyResults => HasTracks || HasAlbums || HasArtists || HasPlaylists || HasPodcasts;
    public bool ShowResults => !IsLoading && !HasError && HasSearched && HasAnyResults;
    public bool ShowEmpty => !IsLoading && !HasError && HasSearched && !HasAnyResults;
    public bool ShowWelcome => !IsLoading && !HasError && !HasSearched;
    public bool ShowDemoBanner => IsDemo && HasSearched;
    public bool ShowError => !IsLoading && HasError;

    public bool IsAllTab => _activeTab == "all";
    public bool IsTracksTab => _activeTab == "track";
    public bool IsAlbumsTab => _activeTab == "album";
    public bool IsArtistsTab => _activeTab == "artist";
    public bool IsPlaylistsTab => _activeTab == "playlist";
    public bool IsPodcastsTab => _activeTab == "podcast";
    public string QueryDisplay => $"“{Query}”";

    public IReadOnlyList<string> Examples { get; } = new[]
    {
        "test", "Billie Eilish", "Tame Impala", "Кино", "Miyagi & Andy Panda", "Imagine Dragons"
    };

    public ICommand SetTabCommand { get; }
    public ICommand RetryCommand { get; }
    public ICommand ExampleCommand { get; }
    public ICommand PlayTracksCommand { get; }
    public ICommand ShuffleTracksCommand { get; }

    public SearchViewModel(IShell shell, string query = "")
    {
        _shell = shell;
        _query = query;
        SetTabCommand = new AsyncRelayCommand(async p => await SetTabAsync(p as string ?? "all"));
        RetryCommand = new AsyncRelayCommand(() => RunAsync(_query, _activeTab));
        ExampleCommand = new AsyncRelayCommand(async p => await _shell.SearchFromShellAsync(p as string ?? ""));
        PlayTracksCommand = new RelayCommand(PlayTracks, () => Tracks.Count > 0);
        ShuffleTracksCommand = new RelayCommand(ShuffleTracks, () => Tracks.Count > 0);
    }

    public async Task SearchAsync(string query)
    {
        query = (query ?? "").Trim();
        Query = query;
        OnPropertyChanged(nameof(QueryDisplay));
        if (query.Length == 0)
        {
            HasSearched = false;
            IsLoading = false;
            HasError = false;
            IsDemo = false;
            ClearResults();
            RaiseResultFlags();
            return;
        }
        await RunAsync(query, _activeTab).ConfigureAwait(true);
    }

    private async Task SetTabAsync(string tab)
    {
        if (tab == _activeTab) return;
        _activeTab = tab;
        OnPropertiesChanged(nameof(IsAllTab), nameof(IsTracksTab), nameof(IsAlbumsTab), nameof(IsArtistsTab), nameof(IsPlaylistsTab), nameof(IsPodcastsTab));
        if (!string.IsNullOrWhiteSpace(Query)) await RunAsync(Query, _activeTab).ConfigureAwait(true);
    }

    private async Task RunAsync(string query, string tab)
    {
        var version = ++_requestVersion;
        IsLoading = true;
        HasError = false;
        ErrorMessage = null;
        IsDemo = false;
        ClearResults();
        RaiseResultFlags();
        OnPropertyChanged(nameof(ShowError));
        SearchResult? result = null;
        Exception? liveError = null;
        try
        {
            result = await _shell.Services.Client.SearchAsync(query, tab, 0).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            liveError = ex;
            try
            {
                result = DemoData.Search(query);
                if (result is not null) IsDemo = true;
            }
            catch { result = null; }
        }
        if (version != _requestVersion) return;
        if (result is null || result.IsEmpty)
        {
            if (liveError is not null && !IsDemo)
            {
                HasError = true;
                ErrorMessage = liveError.Message;
                HasSearched = true;
                IsLoading = false;
                RaiseResultFlags();
                return;
            }
            HasSearched = true;
            IsLoading = false;
            Summary = BuildSummary(query, tab, 0);
            RaiseResultFlags();
            return;
        }
        ApplyResult(result, tab);
        HasSearched = true;
        IsLoading = false;
        HasError = false;
        RaiseResultFlags();
    }

    private void ApplyResult(SearchResult result, string tab)
    {
        ClearResults();
        var trackList = result.Tracks?.Results ?? new List<Track>();
        var trackLimit = tab == "all" ? 6 : 30;
        var queue = trackList;
        for (int i = 0; i < trackList.Count && i < trackLimit; i++)
        {
            var t = trackList[i];
            Tracks.Add(new TrackItemViewModel(t, queue, i, _shell, $"Search: {Query}"));
        }
        var albumList = result.Albums?.Results ?? new List<Album>();
        foreach (var a in albumList.Take(tab == "all" ? 5 : 24)) Albums.Add(new AlbumCardViewModel(a, _shell));
        var podcastAlbums = result.Podcasts?.Results ?? new List<Album>();
        foreach (var p in podcastAlbums.Take(tab == "all" ? 5 : 24)) Podcasts.Add(new AlbumCardViewModel(p, _shell));
        foreach (var a in result.Artists?.Results ?? new List<Artist>())
            if (Artists.Count < (tab == "all" ? 5 : 24)) Artists.Add(new ArtistCardViewModel(a, _shell));
        foreach (var p in result.Playlists?.Results ?? new List<Playlist>())
            if (Playlists.Count < (tab == "all" ? 5 : 24)) Playlists.Add(new PlaylistCardViewModel(p, _shell));
        var total = 0;
        if (tab is "all" or "track") total += result.Tracks?.Results.Count ?? 0;
        if (tab is "all" or "album") total += result.Albums?.Results.Count ?? 0;
        if (tab is "all" or "artist") total += result.Artists?.Results.Count ?? 0;
        if (tab is "all" or "playlist") total += result.Playlists?.Results.Count ?? 0;
        if (tab is "all" or "podcast") total += result.Podcasts?.Results.Count ?? 0;
        Summary = BuildSummary(Query, tab, total);
        OnPropertyChanged(nameof(QueryDisplay));
    }

    private void ClearResults()
    {
        Tracks.Clear();
        Albums.Clear();
        Artists.Clear();
        Playlists.Clear();
        Podcasts.Clear();
    }

    private void RaiseResultFlags()
    {
        OnPropertiesChanged(nameof(HasTracks), nameof(HasAlbums), nameof(HasArtists), nameof(HasPlaylists),
            nameof(HasPodcasts), nameof(HasAnyResults), nameof(ShowResults), nameof(ShowEmpty),
            nameof(ShowWelcome), nameof(ShowDemoBanner), nameof(ShowError));
        if (PlayTracksCommand is RelayCommand rc) rc.RaiseCanExecuteChanged();
        if (ShuffleTracksCommand is RelayCommand sc) sc.RaiseCanExecuteChanged();
    }

    private string BuildSummary(string query, string tab, int shown)
    {
        var label = tab switch
        {
            "track" => shown == 1 ? "track" : "tracks",
            "album" => shown == 1 ? "album" : "albums",
            "artist" => shown == 1 ? "artist" : "artists",
            "playlist" => shown == 1 ? "playlist" : "playlists",
            "podcast" => shown == 1 ? "podcast" : "podcasts",
            _ => "results"
        };
        return shown > 0 ? $"{shown} {label} for “{query}”" : $"No {label} for “{query}”";
    }

    private void PlayTracks()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, 0, $"Search: {Query}");
    }

    private void ShuffleTracks()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), $"Search: {Query}", shuffle: true);
    }
}
