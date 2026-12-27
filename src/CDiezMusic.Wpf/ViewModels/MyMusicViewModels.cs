using System.Collections.ObjectModel;
using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;

namespace CDiezMusic.Wpf.ViewModels;

public abstract class MyMusicPageViewModel : ObservableObject
{
    protected readonly IShell Shell;

    protected MyMusicPageViewModel(IShell shell)
    {
        Shell = shell;
        Shell.Services.Library.Changed += OnLibraryChanged;
        Shell.Services.ServerFeaturesChanged += OnServerFeaturesChanged;
    }

    public abstract void Reload();
    /// <summary>True when server sync is ON and a session exists; all "stored locally only" claims bind to this.</summary>
    public bool IsServerSynced => Shell.Services.ServerSyncActive;

    protected virtual void OnLibraryChanged(object? sender, EventArgs e)
    {
        OnPropertiesChanged(nameof(IsServerSynced));
        Reload();
    }

    private void OnServerFeaturesChanged()
    {
        OnPropertiesChanged(nameof(IsServerSynced));
        Reload();
    }
}

public sealed class MyTracksViewModel : MyMusicPageViewModel
{
    public ObservableCollection<TrackItemViewModel> Tracks { get; } = new();
    public bool IsEmpty => Tracks.Count == 0;
    public bool HasTracks => Tracks.Count > 0;
    public string Summary => Tracks.Count == 0
        ? (IsServerSynced ? "Your saved tracks live here and sync with your Yandex account." : "Your saved tracks live here, privately on this device.")
        : $"{Tracks.Count} saved {(Tracks.Count == 1 ? "track" : "tracks")} · {(IsServerSynced ? "synced with Yandex" : "stored locally")}";
    public string FavoritesBannerText => IsServerSynced
        ? "Server sync is ON · favorites, saved playlists and your own playlists are synced with Yandex"
        : "Local favorites · stored only on this computer · never uploaded or synced to Yandex";
    public string FavoritesEmptyHint => IsServerSynced
        ? "Favorites are stored here and mirrored with your Yandex account while server sync is on. The original app's telemetry is still never sent."
        : "Your favorites stay on this device. The original app uploaded telemetry about your library; this reconstruction never does.";
    public ICommand PlayAllCommand { get; }
    public ICommand ShuffleCommand { get; }

    public MyTracksViewModel(IShell shell) : base(shell)
    {
        PlayAllCommand = new RelayCommand(PlayAll, () => Tracks.Count > 0);
        ShuffleCommand = new RelayCommand(Shuffle, () => Tracks.Count > 0);
        Reload();
    }

    public override void Reload()
    {
        PerfLog.Measure("my-tracks:reload", () =>
        {
            Tracks.Clear();
            var tracks = Shell.Services.Library.LikedTracks.ToList();
            for (int i = 0; i < tracks.Count; i++)
                Tracks.Add(new TrackItemViewModel(tracks[i], tracks, i, Shell, "My Music — Tracks"));
            OnPropertiesChanged(nameof(IsEmpty), nameof(HasTracks), nameof(Summary), nameof(FavoritesBannerText), nameof(FavoritesEmptyHint));
            if (PlayAllCommand is RelayCommand p) p.RaiseCanExecuteChanged();
            if (ShuffleCommand is RelayCommand s) s.RaiseCanExecuteChanged();
        });
    }

    private void PlayAll()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, 0, "My Music — Tracks");
    }

    private void Shuffle()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) Shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), "My Music — Tracks", shuffle: true);
    }
}

public sealed class MyAlbumsViewModel : MyMusicPageViewModel
{
    public ObservableCollection<AlbumCardViewModel> Albums { get; } = new();
    public bool IsEmpty => Albums.Count == 0;
    public bool HasAlbums => Albums.Count > 0;
    public string Summary => Albums.Count == 0 ? "Save albums to find them here." : $"{Albums.Count} saved {(Albums.Count == 1 ? "album" : "albums")} · {(IsServerSynced ? "synced with Yandex" : "stored locally")}";

    public MyAlbumsViewModel(IShell shell) : base(shell) { Reload(); }

    public override void Reload()
    {
        Albums.Clear();
        foreach (var album in Shell.Services.Library.SavedAlbums)
            Albums.Add(new AlbumCardViewModel(album, Shell));
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasAlbums), nameof(Summary));
    }
}

public sealed class MyArtistsViewModel : MyMusicPageViewModel
{
    public ObservableCollection<ArtistCardViewModel> Artists { get; } = new();
    public bool IsEmpty => Artists.Count == 0;
    public bool HasArtists => Artists.Count > 0;
    public string Summary => Artists.Count == 0 ? "Save artists to find them here." : $"{Artists.Count} saved {(Artists.Count == 1 ? "artist" : "artists")} · {(IsServerSynced ? "synced with Yandex" : "stored locally")}";

    public MyArtistsViewModel(IShell shell) : base(shell) { Reload(); }

    public override void Reload()
    {
        Artists.Clear();
        foreach (var artist in Shell.Services.Library.SavedArtists)
            Artists.Add(new ArtistCardViewModel(artist, Shell));
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasArtists), nameof(Summary));
    }
}

public sealed class MyPlaylistsViewModel : MyMusicPageViewModel
{
    public ObservableCollection<PlaylistCardViewModel> Playlists { get; } = new();
    public ObservableCollection<PlaylistCardViewModel> OwnedPlaylists { get; } = new();
    public bool IsEmpty => Playlists.Count == 0 && OwnedPlaylists.Count == 0;
    public bool HasPlaylists => Playlists.Count > 0;
    public bool HasOwnedPlaylists => OwnedPlaylists.Count > 0;
    public bool CanEditPlaylists => Shell.Services.ServerSyncActive;
    private string _newPlaylistTitle = "";
    private bool _newPlaylistIsPublic;
    public string NewPlaylistTitle
    {
        get => _newPlaylistTitle;
        set => SetProperty(ref _newPlaylistTitle, value);
    }
    public bool NewPlaylistIsPublic
    {
        get => _newPlaylistIsPublic;
        set => SetProperty(ref _newPlaylistIsPublic, value);
    }
    public ICommand CreatePlaylistCommand { get; }
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (OwnedPlaylists.Count > 0) parts.Add($"{OwnedPlaylists.Count} own");
            if (Playlists.Count > 0) parts.Add($"{Playlists.Count} saved");
            if (parts.Count == 0) return CanEditPlaylists
                ? "No playlists yet. Create your first playlist above; changes sync with Yandex while server sync is on."
                : "Own playlists and saved playlists appear here. Enable optional server sync to mirror them with Yandex.";
            return string.Join(" + ", parts) + " · " + (Shell.Services.ServerSyncActive ? "synced with Yandex" : "stored locally");
        }
    }

    public MyPlaylistsViewModel(IShell shell) : base(shell)
    {
        CreatePlaylistCommand = new AsyncRelayCommand(CreatePlaylistAsync);
        Reload();
    }

    private async Task CreatePlaylistAsync()
    {
        var title = (NewPlaylistTitle ?? "").Trim();
        if (title.Length == 0)
        {
            Shell.ShowToast("Enter a playlist name first.");
            return;
        }
        try
        {
            var created = await Shell.Services.CreateServerPlaylistAsync(title, NewPlaylistIsPublic ? "public" : "private").ConfigureAwait(true);
            NewPlaylistTitle = "";
            NewPlaylistIsPublic = false;
            Reload();
            Shell.ShowToast("Playlist created · synced with Yandex");
            Shell.OpenPlaylist(created);
        }
        catch (Exception ex)
        {
            Shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

    public override void Reload()
    {
        Playlists.Clear();
        OwnedPlaylists.Clear();
        foreach (var playlist in Shell.Services.Library.OwnedPlaylists)
            OwnedPlaylists.Add(new PlaylistCardViewModel(playlist, Shell));
        foreach (var playlist in Shell.Services.Library.SavedPlaylists)
            Playlists.Add(new PlaylistCardViewModel(playlist, Shell));
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasPlaylists), nameof(HasOwnedPlaylists), nameof(CanEditPlaylists), nameof(Summary));
    }
}
