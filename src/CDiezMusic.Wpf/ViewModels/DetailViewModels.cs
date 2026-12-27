using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class AlbumViewModel : LoadablePageViewModel
{
    private readonly string _albumId;
    private Album? _album;
    private string _title = "Album";
    private string _kicker = "ALBUM";
    private string _artistsText = "";
    private string _metaText = "";
    private string _labelsText = "";
    private string? _coverUrl;
    private string? _artistId;

    public ObservableCollection<TrackItemViewModel> Tracks { get; } = new();
    public string Title { get => _title; private set => SetProperty(ref _title, value); }
    public string Kicker { get => _kicker; private set => SetProperty(ref _kicker, value); }
    public string ArtistsText { get => _artistsText; private set => SetProperty(ref _artistsText, value); }
    public string MetaText { get => _metaText; private set => SetProperty(ref _metaText, value); }
    public string LabelsText { get => _labelsText; private set => SetProperty(ref _labelsText, value); }
    public string? CoverUrl { get => _coverUrl; private set => SetProperty(ref _coverUrl, value); }
    public bool HasArtist => !string.IsNullOrEmpty(_artistId);
    public bool HasTracks => Tracks.Count > 0;
    public bool IsSaved => _album is not null && Shell.Services.Library.IsAlbumSaved(_album.Id);
    public string SaveTooltip => IsSaved ? "Remove from My Music" : "Save to My Music";
    public string SaveButtonText => IsSaved ? "Saved" : "Save";
    public string PlayButtonText => "Play album";

    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ToggleSaveCommand { get; }
    public ICommand OpenArtistCommand { get; }

    public AlbumViewModel(IShell shell, string albumId) : base(shell)
    {
        _albumId = albumId;
        PlayCommand = new RelayCommand(Play, () => Tracks.Count > 0);
        ShuffleCommand = new RelayCommand(Shuffle, () => Tracks.Count > 0);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => Tracks.Count > 0);
        ToggleSaveCommand = new AsyncRelayCommand(ToggleSaveAsync, () => _album is not null);
        OpenArtistCommand = new RelayCommand(OpenArtist, () => HasArtist);
    }

    public override async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        HasError = false;
        ErrorMessage = null;
        BannerText = null;
        IsDemo = false;
        try
        {
            _album = await Shell.Services.Client.GetAlbumAsync(_albumId).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            try
            {
                _album = DemoData.Album();
                IsDemo = true;
                BannerText = "Offline demo: showing a bundled album sample. " + ex.Message;
            }
            catch
            {
                HasError = true;
                ErrorMessage = ex.Message;
                IsLoading = false;
                return;
            }
        }
        Apply();
        IsLoading = false;
        HasError = false;
    }

    private void Apply()
    {
        Tracks.Clear();
        if (_album is null) return;
        Title = string.IsNullOrWhiteSpace(_album.Title) ? "Untitled album" : _album.Title + (string.IsNullOrWhiteSpace(_album.Version) ? "" : " (" + _album.Version + ")");
        Kicker = (_album.MetaType == "podcast" ? "PODCAST" : _album.Type) switch
        {
            "single" => "SINGLE",
            "ep" => "EP",
            "compilation" => "COMPILATION",
            "podcast" => "PODCAST",
            "audiobook" => "AUDIOBOOK",
            _ => "ALBUM"
        };
        ArtistsText = _album.ArtistsText;
        _artistId = _album.Artists.FirstOrDefault()?.Id;
        var meta = new List<string>();
        if (_album.Year is > 0) meta.Add(_album.Year.Value.ToString());
        if (_album.TrackCount is > 0) meta.Add(Format.Tracks(_album.TrackCount));
        MetaText = string.Join(" · ", meta);
        LabelsText = _album.Labels.Count > 0 ? string.Join(", ", _album.Labels.Where(n => !string.IsNullOrWhiteSpace(n))) : "";
        CoverUrl = _album.CoverUrlFor(800);
        var tracks = _album.Tracks;
        for (int i = 0; i < tracks.Count; i++)
        {
            var vm = new TrackItemViewModel(tracks[i], tracks, i, Shell, Title);
            vm.IndexText = (i + 1).ToString("00");
            Tracks.Add(vm);
        }
        OnPropertiesChanged(nameof(HasTracks), nameof(HasArtist), nameof(IsSaved), nameof(SaveTooltip), nameof(SaveButtonText));
        if (PlayCommand is RelayCommand pc) pc.RaiseCanExecuteChanged();
        if (ShuffleCommand is RelayCommand sc) sc.RaiseCanExecuteChanged();
        if (ExportCommand is AsyncRelayCommand ec) ec.RaiseCanExecuteChanged();
        if (ToggleSaveCommand is AsyncRelayCommand ts) ts.RaiseCanExecuteChanged();
        if (OpenArtistCommand is RelayCommand oa) oa.RaiseCanExecuteChanged();
    }

    private void Play()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, 0, Title);
    }

    private void Shuffle()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), Title, shuffle: true);
    }

    private async Task ExportAsync()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) await ExportBatchRunner.ExportAsync(Shell, tracks).ConfigureAwait(true);
    }

    private async Task ToggleSaveAsync()
    {
        if (_album is null) return;
        try
        {
            var synced = Shell.Services.ServerSyncActive;
            var saved = await Shell.Services.ToggleAlbumSaveAsync(_album).ConfigureAwait(true);
            LikeStateBus.NotifyAll();
            OnPropertiesChanged(nameof(IsSaved), nameof(SaveTooltip), nameof(SaveButtonText));
            Shell.ShowToast(saved
                ? (synced ? "Album saved · synced with Yandex" : "Album saved to My Music")
                : (synced ? "Album removed · synced with Yandex" : "Album removed from My Music"));
        }
        catch (Exception ex)
        {
            Shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

    private void OpenArtist()
    {
        if (!string.IsNullOrEmpty(_artistId)) Shell.OpenArtist(_artistId);
    }
}

public sealed class ArtistViewModel : LoadablePageViewModel
{
    private readonly string _artistId;
    private ArtistDetail? _detail;
    private string _name = "Artist";
    private string? _coverUrl;
    private string _genresText = "";
    private string _metaText = "";
    private string _kicker = "ARTIST";

    public ObservableCollection<TrackItemViewModel> Tracks { get; } = new();
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = new();
    public ObservableCollection<ArtistCardViewModel> SimilarArtists { get; } = new();
    public string Name { get => _name; private set => SetProperty(ref _name, value); }
    public string? CoverUrl { get => _coverUrl; private set => SetProperty(ref _coverUrl, value); }
    public string GenresText { get => _genresText; private set => SetProperty(ref _genresText, value); }
    public string MetaText { get => _metaText; private set => SetProperty(ref _metaText, value); }
    public string Kicker { get => _kicker; private set => SetProperty(ref _kicker, value); }
    public bool HasTracks => Tracks.Count > 0;
    public bool HasAlbums => Albums.Count > 0;
    public bool HasSimilar => SimilarArtists.Count > 0;
    public bool IsSaved => _detail is not null && Shell.Services.Library.IsArtistSaved(_detail.Artist.Id);
    public string SaveTooltip => IsSaved ? "Remove from My Music" : "Save to My Music";
    public string SaveButtonText => IsSaved ? "Saved" : "Save";
    public string TracksTitle => "Popular tracks";

    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand ToggleSaveCommand { get; }

    public ArtistViewModel(IShell shell, string artistId) : base(shell)
    {
        _artistId = artistId;
        PlayCommand = new RelayCommand(Play, () => Tracks.Count > 0);
        ShuffleCommand = new RelayCommand(Shuffle, () => Tracks.Count > 0);
        ToggleSaveCommand = new AsyncRelayCommand(ToggleSaveAsync, () => _detail is not null);
    }

    public override async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        HasError = false;
        ErrorMessage = null;
        BannerText = null;
        IsDemo = false;
        try
        {
            _detail = await Shell.Services.Client.GetArtistAsync(_artistId).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            try
            {
                _detail = DemoData.Artist();
                IsDemo = true;
                BannerText = "Offline demo: showing a bundled artist sample. " + ex.Message;
            }
            catch
            {
                HasError = true;
                ErrorMessage = ex.Message;
                IsLoading = false;
                return;
            }
        }
        Apply();
        IsLoading = false;
        HasError = false;
    }

    private void Apply()
    {
        Tracks.Clear();
        Albums.Clear();
        SimilarArtists.Clear();
        if (_detail is null) return;
        var a = _detail.Artist;
        Name = string.IsNullOrWhiteSpace(a.Name) ? "Unknown artist" : a.Name;
        CoverUrl = ImageUrl.Resolve(a.Cover?.Uri ?? a.OgImage, a.OgImage, 800);
        GenresText = a.Genres.Count > 0 ? string.Join(" · ", a.Genres.Select(g => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(g.Replace('_', ' ')))) : "Artist";
        var meta = new List<string>();
        if (a.LikesCount is > 0) meta.Add($"{a.LikesCount:N0} likes");
        if (_detail.PopularTracks.Count > 0) meta.Add($"{_detail.PopularTracks.Count} popular tracks");
        MetaText = string.Join(" · ", meta);
        var popular = _detail.PopularTracks.Count > 0 ? _detail.PopularTracks : _detail.Tracks;
        for (int i = 0; i < popular.Count; i++)
            Tracks.Add(new TrackItemViewModel(popular[i], popular, i, Shell, $"{Name} — popular tracks"));
        var seen = new HashSet<string>();
        foreach (var album in _detail.Albums.Concat(_detail.AlsoAlbums))
        {
            if (album is null || string.IsNullOrWhiteSpace(album.Id) || !seen.Add(album.Id)) continue;
            Albums.Add(new AlbumCardViewModel(album, Shell));
            if (Albums.Count >= 8) break;
        }
        foreach (var artist in _detail.SimilarArtists.Take(6))
            if (artist is not null && !string.IsNullOrWhiteSpace(artist.Id)) SimilarArtists.Add(new ArtistCardViewModel(artist, Shell));
        OnPropertiesChanged(nameof(HasTracks), nameof(HasAlbums), nameof(HasSimilar), nameof(IsSaved), nameof(SaveTooltip), nameof(SaveButtonText));
        if (PlayCommand is RelayCommand pc) pc.RaiseCanExecuteChanged();
        if (ShuffleCommand is RelayCommand sc) sc.RaiseCanExecuteChanged();
        if (ToggleSaveCommand is AsyncRelayCommand ts) ts.RaiseCanExecuteChanged();
    }

    private void Play()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, 0, $"{Name} — popular tracks");
    }

    private void Shuffle()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), $"{Name} — popular tracks", shuffle: true);
    }

    private async Task ToggleSaveAsync()
    {
        if (_detail is null) return;
        try
        {
            var synced = Shell.Services.ServerSyncActive;
            var saved = await Shell.Services.ToggleArtistSaveAsync(_detail.Artist).ConfigureAwait(true);
            LikeStateBus.NotifyAll();
            OnPropertiesChanged(nameof(IsSaved), nameof(SaveTooltip), nameof(SaveButtonText));
            Shell.ShowToast(saved
                ? (synced ? "Artist saved · synced with Yandex" : "Artist saved to My Music")
                : (synced ? "Artist removed · synced with Yandex" : "Artist removed from My Music"));
        }
        catch (Exception ex)
        {
            Shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

}

public sealed class PlaylistViewModel : LoadablePageViewModel
{
    private readonly string _id;
    private Playlist? _playlist;
    private string _title = "Playlist";
    private string _kicker = "PLAYLIST";
    private string _ownerName = "";
    private string _metaText = "";
    private string _description = "";
    private string? _coverUrl;
    private readonly Playlist? _preview;
    private bool _isEditingTitle;
    private string _renameTitle = "";

    public ObservableCollection<TrackItemViewModel> Tracks { get; } = new();
    public string Title { get => _title; private set => SetProperty(ref _title, value); }
    public string Kicker { get => _kicker; private set => SetProperty(ref _kicker, value); }
    public string OwnerName { get => _ownerName; private set => SetProperty(ref _ownerName, value); }
    public string MetaText { get => _metaText; private set => SetProperty(ref _metaText, value); }
    public string Description { get => _description; private set { if (SetProperty(ref _description, value)) OnPropertyChanged(nameof(HasDescription)); } }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public string? CoverUrl { get => _coverUrl; private set => SetProperty(ref _coverUrl, value); }
    public bool HasTracks => Tracks.Count > 0;
    public bool IsOwnedPlaylist
    {
        get
        {
            if (_playlist is null || !Shell.Services.ServerSyncActive) return false;
            return Shell.Services.Library.OwnedPlaylists.Any(p =>
                (!string.IsNullOrWhiteSpace(p.PlaylistUuid) && string.Equals(p.PlaylistUuid, _playlist.PlaylistUuid, StringComparison.Ordinal)) ||
                string.Equals(p.Key, _playlist.Key, StringComparison.Ordinal));
        }
    }
    public bool IsEditingTitle
    {
        get => _isEditingTitle;
        private set { if (SetProperty(ref _isEditingTitle, value)) OnPropertiesChanged(nameof(ShowOwnedActions), nameof(IsOwnedPlaylist)); }
    }
    public bool ShowOwnedActions => IsOwnedPlaylist && !IsEditingTitle;
    public string RenameTitle { get => _renameTitle; set => SetProperty(ref _renameTitle, value); }
    public bool IsSaved => _playlist is not null && (Shell.Services.Library.IsPlaylistSaved(_id) || Shell.Services.Library.IsPlaylistSaved(_playlist.PlaylistUuid ?? ""));
    public string SaveTooltip => IsSaved ? "Remove from My Music" : "Save to My Music";
    public string SaveButtonText => IsSaved ? "Saved" : "Save";

    public ICommand PlayCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand DownloadCommand { get; }
    public ICommand ToggleSaveCommand { get; }
    public ICommand BeginRenameCommand { get; }
    public ICommand SaveRenameCommand { get; }
    public ICommand CancelRenameCommand { get; }
    public ICommand DeleteCommand { get; }

    public PlaylistViewModel(IShell shell, string id, Playlist? preview = null) : base(shell)
    {
        _id = id;
        _preview = preview;
        PlayCommand = new RelayCommand(Play, () => Tracks.Count > 0);
        ShuffleCommand = new RelayCommand(Shuffle, () => Tracks.Count > 0);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => Tracks.Count > 0);
        DownloadCommand = new AsyncRelayCommand(DownloadAsync, () => Tracks.Count > 0);
        ToggleSaveCommand = new AsyncRelayCommand(ToggleSaveAsync, () => _playlist is not null);
        BeginRenameCommand = new RelayCommand(BeginRename, () => IsOwnedPlaylist);
        SaveRenameCommand = new AsyncRelayCommand(SaveRenameAsync, () => IsOwnedPlaylist);
        CancelRenameCommand = new RelayCommand(() => IsEditingTitle = false);
        DeleteCommand = new AsyncRelayCommand(DeleteAsync, () => IsOwnedPlaylist);
        if (preview is not null)
        {
            _playlist = preview;
            Apply(preview);
        }
    }

    public override async Task LoadAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        HasError = false;
        ErrorMessage = null;
        IsDemo = false;
        BannerText = null;
        try
        {
            var loaded = await Shell.Services.Client.GetPlaylistAsync(_id).ConfigureAwait(true);
            _playlist = loaded;
            Apply(loaded);
        }
        catch (Exception ex)
        {
            if (_preview is not null && _preview.Tracks.Count > 0)
            {
                _playlist = _preview;
                Apply(_preview);
                BannerText = "Live playlist data unavailable; showing the metadata already loaded in this session.";
            }
            else
            {
                try
                {
                    _playlist = DemoData.Playlist();
                    IsDemo = true;
                    Apply(_playlist);
                    BannerText = "Offline demo: showing a bundled playlist sample. " + ex.Message;
                }
                catch
                {
                    HasError = true;
                    ErrorMessage = ex.Message;
                    IsLoading = false;
                    return;
                }
            }
        }
        IsLoading = false;
        HasError = false;
    }

    private void Apply(Playlist playlist)
        => PerfLog.Measure("playlist:apply", () => ApplyCore(playlist));

    private void ApplyCore(Playlist playlist)
    {
        Tracks.Clear();
        Title = string.IsNullOrWhiteSpace(playlist.Title) ? "Untitled playlist" : playlist.Title;
        Kicker = _id.StartsWith("ch.", StringComparison.OrdinalIgnoreCase) || playlist.Kind == "1076" ? "CHART" : "PLAYLIST";
        OwnerName = playlist.OwnerName;
        Description = Format.StripHtml(playlist.DescriptionFormatted ?? playlist.Description);
        CoverUrl = playlist.CoverUrlFor(800);
        var tracks = playlist.Tracks;
        long totalMs = 0;
        for (int i = 0; i < tracks.Count; i++)
        {
            var t = tracks[i];
            totalMs += t.DurationMs ?? t.PreviewDurationMs ?? 0;
            var vm = new TrackItemViewModel(t, tracks, i, Shell, Title);
            vm.IndexText = (i + 1).ToString("00");
            vm.SetEditablePlaylist(IsOwnedPlaylist ? playlist : null);
            Tracks.Add(vm);
        }
        var meta = new List<string>();
        var count = playlist.TrackCount ?? tracks.Count;
        if (count > 0) meta.Add(Format.Tracks(count));
        if (totalMs > 0) meta.Add(Format.DurationLong(totalMs));
        MetaText = string.Join(" · ", meta);
        OnPropertiesChanged(nameof(HasTracks), nameof(HasDescription), nameof(IsSaved), nameof(SaveTooltip), nameof(SaveButtonText),
            nameof(IsOwnedPlaylist), nameof(ShowOwnedActions));
        if (PlayCommand is RelayCommand pc) pc.RaiseCanExecuteChanged();
        if (ShuffleCommand is RelayCommand sc) sc.RaiseCanExecuteChanged();
        if (ExportCommand is AsyncRelayCommand ec) ec.RaiseCanExecuteChanged();
        if (DownloadCommand is AsyncRelayCommand dc) dc.RaiseCanExecuteChanged();
        if (ToggleSaveCommand is AsyncRelayCommand ts) ts.RaiseCanExecuteChanged();
        if (BeginRenameCommand is RelayCommand br) br.RaiseCanExecuteChanged();
        if (SaveRenameCommand is AsyncRelayCommand sr) sr.RaiseCanExecuteChanged();
        if (DeleteCommand is AsyncRelayCommand del) del.RaiseCanExecuteChanged();
    }

    private void Play()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, 0, Title);
    }

    private void Shuffle()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), Title, shuffle: true);
    }

    private async Task ExportAsync()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) await ExportBatchRunner.ExportAsync(Shell, tracks).ConfigureAwait(true);
    }

    private async Task DownloadAsync()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) await OfflineDownloadRunner.DownloadAsync(Shell, tracks).ConfigureAwait(true);
    }

    private async Task ToggleSaveAsync()
    {
        if (_playlist is null) return;
        try
        {
            var synced = Shell.Services.ServerSyncActive;
            var saved = await Shell.Services.TogglePlaylistSaveAsync(_playlist).ConfigureAwait(true);
            LikeStateBus.NotifyAll();
            OnPropertiesChanged(nameof(IsSaved), nameof(SaveTooltip), nameof(SaveButtonText));
            Shell.ShowToast(saved
                ? (synced ? "Playlist saved · synced with Yandex" : "Playlist saved to My Music")
                : (synced ? "Playlist removed · synced with Yandex" : "Playlist removed from My Music"));
        }
        catch (Exception ex)
        {
            Shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

    private void BeginRename()
    {
        if (!IsOwnedPlaylist) return;
        RenameTitle = Title;
        IsEditingTitle = true;
    }

    private async Task SaveRenameAsync()
    {
        if (_playlist is null || !IsOwnedPlaylist) return;
        var title = (RenameTitle ?? "").Trim();
        if (title.Length == 0)
        {
            Shell.ShowToast("Playlist name cannot be empty.");
            return;
        }
        if (string.Equals(title, Title, StringComparison.Ordinal))
        {
            IsEditingTitle = false;
            return;
        }
        try
        {
            await Shell.Services.RenameServerPlaylistAsync(_playlist, title).ConfigureAwait(true);
            _playlist.Title = title;
            Title = title;
            IsEditingTitle = false;
            OnPropertiesChanged(nameof(IsOwnedPlaylist), nameof(ShowOwnedActions));
            Shell.ShowToast("Playlist renamed В· synced with Yandex");
        }
        catch (Exception ex)
        {
            Shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

    private async Task DeleteAsync()
    {
        if (_playlist is null || !IsOwnedPlaylist) return;
        var answer = MessageBox.Show(
            $"Delete вЂњ{Title}вЂќ from Yandex?\n\nIt will be removed from your account and from My Music. This cannot be undone here.",
            "Delete playlist", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            await Shell.Services.DeleteServerPlaylistAsync(_playlist).ConfigureAwait(true);
            Shell.ShowToast("Playlist deleted В· synced with Yandex");
            Shell.GoBack();
        }
        catch (Exception ex)
        {
            Shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }
}
