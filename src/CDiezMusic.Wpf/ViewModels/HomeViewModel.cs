using System.Collections.ObjectModel;
using System.Windows.Input;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class HomeViewModel : ObservableObject
{
    private readonly IShell _shell;
    private HomeData? _data;
    private bool _isLoading;
    private bool _hasError;
    private string? _errorMessage;
    private bool _isDemo;
    private string _heroTitle = "C-Diez Music";
    private string _heroSubtitle = "";
    private string _heroDescription = "";
    private string? _heroCoverUrl;
    private string _greeting = "Good evening";
    private string _popularTitle = "Popular right now";
    private string _newReleasesTitle = "New releases";
    private string _newReleasesSubtitle = "Fresh albums and singles";
    private string _popularBadgeText = "TOP 10";

    public ObservableCollection<AlbumCardViewModel> NewReleases { get; } = new();
    public ObservableCollection<TrackItemViewModel> PopularTracks { get; } = new();
    public ObservableCollection<TrackItemViewModel> ChartTracks { get; } = new();
    public ObservableCollection<AlbumCardViewModel> ChartAlbums { get; } = new();
    public ObservableCollection<PlaylistCardViewModel> Playlists { get; } = new();

    public bool IsLoading { get => _isLoading; private set { if (SetProperty(ref _isLoading, value)) OnPropertyChanged(nameof(ShowContent)); } }
    public bool HasError { get => _hasError; private set { if (SetProperty(ref _hasError, value)) OnPropertyChanged(nameof(ShowContent)); } }
    public bool IsDemo { get => _isDemo; private set { if (SetProperty(ref _isDemo, value)) OnPropertyChanged(nameof(ShowContent)); } }
    public string? ErrorMessage { get => _errorMessage; private set => SetProperty(ref _errorMessage, value); }
    public bool ShowContent => !IsLoading && !HasError;
    public bool ShowDemoBanner => IsDemo && ShowContent;

    public string Greeting { get => _greeting; private set => SetProperty(ref _greeting, value); }
    public string HeroTitle { get => _heroTitle; private set => SetProperty(ref _heroTitle, value); }
    public string HeroSubtitle { get => _heroSubtitle; private set => SetProperty(ref _heroSubtitle, value); }
    public string HeroDescription { get => _heroDescription; private set => SetProperty(ref _heroDescription, value); }
    public string? HeroCoverUrl { get => _heroCoverUrl; private set => SetProperty(ref _heroCoverUrl, value); }
    public string PopularTitle { get => _popularTitle; private set => SetProperty(ref _popularTitle, value); }
    public string NewReleasesTitle { get => _newReleasesTitle; private set => SetProperty(ref _newReleasesTitle, value); }
    public string NewReleasesSubtitle { get => _newReleasesSubtitle; private set => SetProperty(ref _newReleasesSubtitle, value); }
    public string PopularBadgeText { get => _popularBadgeText; private set => SetProperty(ref _popularBadgeText, value); }
    public bool IsSignedIn => _shell.IsSignedIn;
    public bool RecommendationsActive => _shell.Services.RecommendationsActive;
    public string FeedModeText => RecommendationsActive ? "Personalized for you" : "Shared discovery feed (non-personalized)";
    public bool HasNewReleases => NewReleases.Count > 0;
    public bool HasPopular => PopularTracks.Count > 0;
    public bool HasChart => ChartTracks.Count > 0;
    public bool HasChartAlbums => ChartAlbums.Count > 0;
    public bool HasPlaylists => Playlists.Count > 0;
    public bool HasHero => !string.IsNullOrWhiteSpace(HeroCoverUrl);

    public ICommand RetryCommand { get; }
    public ICommand PlayHeroCommand { get; }
    public ICommand ShuffleHeroCommand { get; }
    public ICommand OpenHeroCommand { get; }
    public ICommand PlayPopularCommand { get; }
    public ICommand ShufflePopularCommand { get; }
    public ICommand PlayChartCommand { get; }
    public ICommand ShuffleChartCommand { get; }
    public ICommand OpenAccountCommand { get; }

    public HomeViewModel(IShell shell)
    {
        _shell = shell;
        RetryCommand = new AsyncRelayCommand(LoadAsync);
        PlayHeroCommand = new RelayCommand(PlayHero, () => ChartTracks.Count > 0);
        ShuffleHeroCommand = new RelayCommand(ShuffleHero, () => ChartTracks.Count > 0);
        OpenHeroCommand = new RelayCommand(OpenHero, () => _data?.Chart?.ChartPlaylist is not null);
        PlayPopularCommand = new RelayCommand(PlayPopular, () => PopularTracks.Count > 0);
        ShufflePopularCommand = new RelayCommand(ShufflePopular, () => PopularTracks.Count > 0);
        PlayChartCommand = new RelayCommand(PlayChart, () => ChartTracks.Count > 0);
        ShuffleChartCommand = new RelayCommand(ShuffleChart, () => ChartTracks.Count > 0);
        OpenAccountCommand = new RelayCommand(() => _shell.OpenAccount());
        Greeting = GreetingForNow();
    }

    public async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        HasError = false;
        ErrorMessage = null;
        IsDemo = false;
        Greeting = GreetingForNow();
        try
        {
            _data = await _shell.Services.Client.GetHomeAsync(_shell.Services.RecommendationsActive).ConfigureAwait(true);
            if (_data.IsEmpty) throw new InvalidOperationException("The music service returned an empty home feed.");
        }
        catch (Exception ex)
        {
            try
            {
                _data = DemoData.Home;
                IsDemo = true;
                ErrorMessage = ex.Message;
            }
            catch
            {
                HasError = true;
                ErrorMessage = ex.Message;
                IsLoading = false;
                OnPropertyChanged(nameof(ShowContent));
                return;
            }
        }
        Apply(_data);
        IsLoading = false;
        HasError = false;
    }

    private void Apply(HomeData data)
    {
        var personalized = _shell.Services.RecommendationsActive;
        NewReleases.Clear();
        PopularTracks.Clear();
        ChartTracks.Clear();
        ChartAlbums.Clear();
        Playlists.Clear();

        var albumShelf = data.Shelves.FirstOrDefault(s => s.Kind == "albums" && s.Albums.Count > 0);
        if (albumShelf is not null)
            foreach (var album in albumShelf.Albums.Take(8))
                NewReleases.Add(new AlbumCardViewModel(album, _shell));
        NewReleasesTitle = personalized && albumShelf is not null && !string.IsNullOrWhiteSpace(albumShelf.Title)
            ? albumShelf.Title
            : "New releases";
        NewReleasesSubtitle = personalized && albumShelf is not null
            ? "Picked for you from your listening"
            : "Fresh albums and singles";

        var trackShelf = data.Shelves.FirstOrDefault(s => s.Kind == "tracks" && s.Tracks.Count > 0);
        if (trackShelf is null && data.Feed is not null && data.Feed.TracksToPlay.Count > 0)
            trackShelf = new HomeShelf { Title = "Popular right now", Tracks = data.Feed.TracksToPlay.Take(10).ToList() };
        if (trackShelf is not null)
        {
            PopularTitle = string.IsNullOrWhiteSpace(trackShelf.Title) ? "Popular right now" : trackShelf.Title;
            PopularBadgeText = personalized ? "FOR YOU" : "TOP 10";
            var tracks = trackShelf.Tracks.Take(10).ToList();
            for (int i = 0; i < tracks.Count; i++)
                PopularTracks.Add(new TrackItemViewModel(tracks[i], tracks, i, _shell, PopularTitle));
        }
        else
        {
            PopularBadgeText = "TOP 10";
        }

        // Personal "generatedPlaylists" (recent tracks, never heard, rewind, playlist of the day)
        // are the core of the authenticated Yandex feed. Only fall back to event playlists when
        // the feed does not provide generated ones.
        foreach (var playlist in data.GeneratedPlaylists.Take(8))
            Playlists.Add(new PlaylistCardViewModel(playlist, _shell));
        if (Playlists.Count == 0 && personalized)
        {
            var playlistShelf = data.Shelves.FirstOrDefault(s => s.Kind == "playlists" && s.Playlists.Count > 0);
            if (playlistShelf is not null)
                foreach (var playlist in playlistShelf.Playlists.Take(8))
                    Playlists.Add(new PlaylistCardViewModel(playlist, _shell));
        }

        var chart = data.Chart;
        if (chart is not null && chart.Tracks.Count > 0)
        {
            var tracks = chart.Tracks.Take(12).ToList();
            for (int i = 0; i < tracks.Count; i++)
            {
                var vm = new TrackItemViewModel(tracks[i], chart.Tracks, i, _shell, "Yandex Music Chart");
                vm.IndexText = (i + 1).ToString("00");
                ChartTracks.Add(vm);
            }
            HeroTitle = "Yandex Music Chart";
            HeroSubtitle = string.IsNullOrWhiteSpace(chart.ChartPlaylist?.Title) ? chart.Title : chart.ChartPlaylist!.Title;
            HeroDescription = chart.ChartDescription ?? "";
            HeroCoverUrl = chart.CoverUrlFor(800);
        }
        else if (NewReleases.Count > 0)
        {
            var first = NewReleases[0].Model;
            HeroTitle = first.Title;
            HeroSubtitle = first.ArtistsText;
            HeroDescription = "New releases picked for you";
            HeroCoverUrl = first.CoverUrlFor(800);
        }

        if (data.ChartAlbums is not null)
            foreach (var album in data.ChartAlbums.Albums.Take(8))
                ChartAlbums.Add(new AlbumCardViewModel(album, _shell));

        OnPropertiesChanged(nameof(HasNewReleases), nameof(HasPopular), nameof(HasChart), nameof(HasChartAlbums),
            nameof(HasPlaylists), nameof(HasHero), nameof(IsSignedIn), nameof(FeedModeText), nameof(FeedModeText),
            nameof(NewReleasesTitle), nameof(NewReleasesSubtitle), nameof(PopularBadgeText),
            nameof(ShowDemoBanner), nameof(ShowContent));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        foreach (var c in new ICommand[] { PlayHeroCommand, ShuffleHeroCommand, OpenHeroCommand, PlayPopularCommand,
                     ShufflePopularCommand, PlayChartCommand, ShuffleChartCommand })
            if (c is RelayCommand rc) rc.RaiseCanExecuteChanged();
    }

    private void PlayHero()
    {
        var tracks = ChartTracks.Select(t => t.Track).ToList();
        if (tracks.Count == 0) return;
        _shell.PlayQueue(tracks, 0, "Yandex Music Chart");
    }

    private void ShuffleHero()
    {
        var tracks = ChartTracks.Select(t => t.Track).ToList();
        if (tracks.Count == 0) return;
        _shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), "Yandex Music Chart", shuffle: true);
    }

    private void OpenHero()
    {
        var playlist = _data?.Chart?.ChartPlaylist;
        if (playlist is not null) _shell.OpenPlaylist(playlist);
    }

    private void PlayPopular()
    {
        var tracks = PopularTracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, 0, PopularTitle);
    }

    private void ShufflePopular()
    {
        var tracks = PopularTracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), PopularTitle, shuffle: true);
    }

    private void PlayChart()
    {
        var tracks = ChartTracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, 0, "Yandex Music Chart");
    }

    private void ShuffleChart()
    {
        var tracks = ChartTracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), "Yandex Music Chart", shuffle: true);
    }

    private static string GreetingForNow()
    {
        var hour = DateTime.Now.Hour;
        return hour switch
        {
            < 5 => "Good night",
            < 12 => "Good morning",
            < 18 => "Good afternoon",
            _ => "Good evening"
        };
    }
}
