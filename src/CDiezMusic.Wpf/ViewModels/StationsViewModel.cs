using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class MixCardViewModel : ObservableObject
{
    private readonly StationsViewModel _owner;
    public string Title { get; }
    public string Subtitle { get; }
    public string Query { get; }
    public Brush BackgroundBrush { get; }
    public ICommand PlayCommand { get; }

    public MixCardViewModel(StationsViewModel owner, string title, string subtitle, string query, string from, string to)
    {
        _owner = owner;
        Title = title;
        Subtitle = subtitle;
        Query = query;
        BackgroundBrush = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(from),
            (Color)ColorConverter.ConvertFromString(to),
            new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
        PlayCommand = new AsyncRelayCommand(() => owner.PlayMixAsync(this));
    }
}

/// <summary>
/// Anonymous "Stations" screen. Official Rotor station generation requires an
/// authenticated session and its feedback endpoints are telemetry; instead this
/// page builds local curated mixes on demand from the read-only search endpoint.
/// </summary>
public sealed class StationsViewModel : ObservableObject
{
    private readonly IShell _shell;
    private bool _isLoading;
    private string _loadingText = "";

    public ObservableCollection<MixCardViewModel> Mixes { get; } = new();
    public bool IsLoading { get => _isLoading; private set => SetProperty(ref _isLoading, value); }
    public string LoadingText { get => _loadingText; private set => SetProperty(ref _loadingText, value); }

    public StationsViewModel(IShell shell)
    {
        _shell = shell;
        Mixes.Add(new MixCardViewModel(this, "Pop", "Bright hooks and chart energy", "поп музыка", "#FFB800", "#FF6A00"));
        Mixes.Add(new MixCardViewModel(this, "Rock", "Guitars turned all the way up", "рок музыка", "#5B3CF5", "#A02FD8"));
        Mixes.Add(new MixCardViewModel(this, "Hip-hop", "Heavy 808s and sharp flows", "хип-хоп", "#1C64F2", "#17B8E8"));
        Mixes.Add(new MixCardViewModel(this, "Electronic", "Synths, house and late-night drive", "электронная музыка", "#0C9A8A", "#0B6E99"));
        Mixes.Add(new MixCardViewModel(this, "Chill", "Slow down and breathe out", "chill", "#2C8E62", "#185D72"));
        Mixes.Add(new MixCardViewModel(this, "Jazz", "Warm brass and late-evening swing", "джаз", "#9A5B2D", "#5D2A60"));
        Mixes.Add(new MixCardViewModel(this, "Indie", "New voices and bedroom anthems", "инди", "#D23A6E", "#7A2BB5"));
        Mixes.Add(new MixCardViewModel(this, "Russian hits", "The tracks everyone is singing", "русские хиты", "#B8860B", "#8B2F1A"));
    }

    public async Task PlayMixAsync(MixCardViewModel mix)
    {
        if (IsLoading) return;
        IsLoading = true;
        LoadingText = $"Tuning “{mix.Title}”…";
        try
        {
            var result = await _shell.Services.Client.SearchAsync(mix.Query, "track", 0).ConfigureAwait(true);
            var tracks = result.Tracks?.Results.Take(20).ToList() ?? new List<Core.Track>();
            if (tracks.Count == 0)
            {
                _shell.ShowToast("This mix returned no tracks right now. Try another one.");
                return;
            }
            _shell.PlayQueue(tracks, 0, $"{mix.Title} mix", shuffle: true);
            _shell.ShowToast($"{mix.Title} mix is playing · 30-second previews unless signed in");
        }
        catch (Exception)
        {
            _shell.ShowToast("Could not tune this mix. Check the connection and try again.");
        }
        finally
        {
            IsLoading = false;
            LoadingText = "";
        }
    }
}

public sealed class PodcastShelfViewModel : ObservableObject
{
    public string Title { get; }
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = new();
    public ObservableCollection<PlaylistCardViewModel> Playlists { get; } = new();
    public bool HasAlbums => Albums.Count > 0;
    public bool HasPlaylists => Playlists.Count > 0;

    public PodcastShelfViewModel(PodcastShelf shelf, IShell shell)
    {
        Title = string.IsNullOrWhiteSpace(shelf.Title) ? "Podcasts & books" : shelf.Title;
        foreach (var playlist in shelf.Playlists.Take(12))
            Playlists.Add(new PlaylistCardViewModel(playlist, shell));
        foreach (var album in shelf.Albums.Take(12))
            Albums.Add(new AlbumCardViewModel(album, shell));
    }
}

public sealed class PodcastsViewModel : LoadablePageViewModel
{
    public ObservableCollection<PodcastShelfViewModel> Shelves { get; } = new();
    public bool HasShelves => Shelves.Count > 0;

    public PodcastsViewModel(IShell shell) : base(shell) { }

    public override async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        HasError = false;
        ErrorMessage = null;
        BannerText = null;
        IsDemo = false;
        Core.PodcastsData? data;
        try
        {
            data = await Shell.Services.Client.GetPodcastsAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            try
            {
                data = DemoData.Podcasts;
                IsDemo = true;
                BannerText = "Offline demo: showing bundled podcast and audiobook samples. " + ex.Message;
            }
            catch
            {
                HasError = true;
                ErrorMessage = ex.Message;
                IsLoading = false;
                return;
            }
        }
        Shelves.Clear();
        foreach (var shelf in data.Shelves.Take(10))
        {
            var vm = new PodcastShelfViewModel(shelf, Shell);
            if (vm.HasAlbums || vm.HasPlaylists) Shelves.Add(vm);
        }
        OnPropertyChanged(nameof(HasShelves));
        IsLoading = false;
        HasError = false;
    }
}
