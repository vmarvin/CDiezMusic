using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.ViewModels;

/// <summary>
/// One bindable row for a track. Created per page; keeps the row generic while
/// queue context stays inside the page list.
/// </summary>
public sealed class TrackItemViewModel : ObservableObject
{
    private readonly IShell _shell;
    private readonly IReadOnlyList<Track> _queue;
    private readonly int _queueIndex;
    private readonly string? _contextTitle;
    private string _indexText = "";
    private Playlist? _editablePlaylist;

    public Track Track { get; }
    public string Id => Track.Id;
    public string TitleText => string.IsNullOrWhiteSpace(Track.TitleWithVersion) ? "Unknown track" : Track.TitleWithVersion;
    public string ArtistText => string.IsNullOrWhiteSpace(Track.ArtistsText) ? "Unknown artist" : Track.ArtistsText;
    public string? CoverUrl => Track.CoverUrlFor(200);
    public string DurationText => Format.Duration(Track.DurationMs ?? Track.PreviewDurationMs);
    public bool IsExplicit => Track.Disclaimers.Any(d => d.Contains("explicit", StringComparison.OrdinalIgnoreCase));
    public bool HasArtist => Track.Artists.Count > 0;
    public bool CanManagePlaylists => _shell.Services.ServerSyncActive;
    public IReadOnlyList<Playlist> OwnedPlaylists => _shell.Services.Library.OwnedPlaylists;
    public bool CanRemoveFromPlaylist => _editablePlaylist is not null && _shell.Services.ServerSyncActive;
    public bool IsLiked => _shell.Services.Library.IsTrackLiked(Id);
    public bool IsCurrent => string.Equals(PlaybackStateBus.CurrentId, Id, StringComparison.Ordinal);
    public bool IsPlaying => IsCurrent && PlaybackStateBus.IsPlaying;
    public string LikeTooltip => IsLiked ? "Remove from my music" : "Add to my music";
    public string IndexText
    {
        get => _indexText;
        set => SetProperty(ref _indexText, value);
    }

    public ICommand PlayCommand { get; }
    public ICommand ToggleLikeCommand { get; }
    public ICommand OpenArtistCommand { get; }
    public ICommand OpenAlbumCommand { get; }
    public ICommand RemoveFromPlaylistCommand { get; }

    public TrackItemViewModel(Track track, IReadOnlyList<Track> queue, int queueIndex, IShell shell, string? contextTitle = null)
    {
        Track = track;
        _queue = queue;
        _queueIndex = queueIndex;
        _shell = shell;
        _contextTitle = contextTitle;
        PlayCommand = new RelayCommand(() => _shell.PlayFromRow(Track, _queue, _queueIndex, _contextTitle));
        ToggleLikeCommand = new RelayCommand(() => _shell.ToggleTrackLike(Track));
        OpenArtistCommand = new RelayCommand(() =>
        {
            var artist = Track.Artists.FirstOrDefault();
            if (artist is not null) _shell.OpenArtist(artist.Id);
        });
        OpenAlbumCommand = new RelayCommand(() =>
        {
            var album = Track.Albums.FirstOrDefault();
                if (album is not null) _shell.OpenAlbum(album.Id);
        });
        RemoveFromPlaylistCommand = new AsyncRelayCommand(RemoveFromPlaylistAsync, () => CanRemoveFromPlaylist);
        LikeStateBus.Register(this);
        PlaybackStateBus.Register(this);
    }

    internal void SetEditablePlaylist(Playlist? playlist)
    {
        _editablePlaylist = playlist;
        OnPropertiesChanged(nameof(CanRemoveFromPlaylist));
        if (RemoveFromPlaylistCommand is AsyncRelayCommand command) command.RaiseCanExecuteChanged();
    }

    /// <summary>Add this track to an own playlist (server-first when sync is on). Invoked from the row's + menu.</summary>
    public async Task AddToPlaylistAsync(Playlist playlist)
    {
        if (!CanManagePlaylists)
        {
            _shell.ShowToast("Enable Server library & playlist sync in Settings to add tracks to playlists.");
            return;
        }
        try
        {
            var added = await _shell.Services.AddTrackToServerPlaylistAsync(playlist, Track).ConfigureAwait(true);
            _shell.ShowToast(added ? $"Added to {playlist.Title} · synced with Yandex" : $"Already in {playlist.Title}");
            if (added) _shell.RefreshCurrentPage();
        }
        catch (Exception ex)
        {
            _shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

    private async Task RemoveFromPlaylistAsync()
    {
        if (_editablePlaylist is null) return;
        try
        {
            var removed = await _shell.Services.RemoveTrackFromServerPlaylistAsync(_editablePlaylist, Track).ConfigureAwait(true);
            _shell.ShowToast(removed ? "Removed from playlist · synced with Yandex" : "Track was not found in the playlist");
            if (removed) _shell.RefreshCurrentPage();
        }
        catch (Exception ex)
        {
            _shell.ShowToast("Yandex sync failed: " + ex.Message);
        }
    }

    internal void RefreshLike() => OnPropertiesChanged(nameof(IsLiked), nameof(LikeTooltip));
    internal void RefreshPlayback() => OnPropertiesChanged(nameof(IsCurrent), nameof(IsPlaying));
}

public static class LikeStateBus
{
    private static readonly object Gate = new();
    private static readonly List<WeakReference<TrackItemViewModel>> Items = new();
    private static readonly List<WeakReference<AlbumCardViewModel>> Albums = new();
    private static readonly List<WeakReference<ArtistCardViewModel>> Artists = new();
    private static readonly List<WeakReference<PlaylistCardViewModel>> Playlists = new();

    public static void Register(TrackItemViewModel vm) => Add(Items, vm);
    public static void Register(AlbumCardViewModel vm) => Add(Albums, vm);
    public static void Register(ArtistCardViewModel vm) => Add(Artists, vm);
    public static void Register(PlaylistCardViewModel vm) => Add(Playlists, vm);

    public static void NotifyTrack(string id)
    {
        foreach (var vm in Snapshot(Items)) vm.RefreshLike();
    }

    public static void NotifyAll()
    {
        foreach (var vm in Snapshot(Items)) vm.RefreshLike();
        foreach (var vm in Snapshot(Albums)) vm.RefreshSaved();
        foreach (var vm in Snapshot(Artists)) vm.RefreshSaved();
        foreach (var vm in Snapshot(Playlists)) vm.RefreshSaved();
    }

    private static void Add<T>(List<WeakReference<T>> list, T item) where T : class
    {
        lock (Gate)
        {
            list.RemoveAll(w => !w.TryGetTarget(out _));
            list.Add(new WeakReference<T>(item));
        }
    }

    private static List<T> Snapshot<T>(List<WeakReference<T>> list) where T : class
    {
        var result = new List<T>();
        lock (Gate)
        {
            foreach (var weak in list)
                if (weak.TryGetTarget(out var item)) result.Add(item);
        }
        return result;
    }
}

public static class PlaybackStateBus
{
    private static readonly object Gate = new();
    private static readonly List<WeakReference<TrackItemViewModel>> Items = new();
    public static string? CurrentId { get; private set; }
    public static bool IsPlaying { get; private set; }

    public static void Register(TrackItemViewModel vm)
    {
        lock (Gate)
        {
            Items.RemoveAll(w => !w.TryGetTarget(out _));
            Items.Add(new WeakReference<TrackItemViewModel>(vm));
        }
        vm.RefreshPlayback();
    }

    public static void Notify(string? currentId, bool isPlaying)
    {
        CurrentId = currentId;
        IsPlaying = isPlaying;
        List<TrackItemViewModel> snapshot;
        lock (Gate)
        {
            Items.RemoveAll(w => !w.TryGetTarget(out _));
            snapshot = Items.Select(w => w.TryGetTarget(out var t) ? t : null).Where(t => t is not null).Cast<TrackItemViewModel>().ToList();
        }
        foreach (var vm in snapshot) vm.RefreshPlayback();
    }
}
