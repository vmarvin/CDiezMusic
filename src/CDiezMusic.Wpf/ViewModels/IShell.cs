using CDiezMusic.Core;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.ViewModels;

/// <summary>Small surface through which page/view-model items can drive shell navigation and playback.</summary>
public interface IShell
{
    AppServices Services { get; }
    PlayerViewModel Player { get; }
    bool IsSignedIn { get; }
    void PlayQueue(IReadOnlyList<Track> tracks, int index, string? contextTitle = null, bool shuffle = false);
    /// <summary>Row click: play the selected track (or resume it if paused); never pauses a playing track.</summary>
    void PlayFromRow(Track track, IReadOnlyList<Track> queue, int index, string? contextTitle = null);
    Task PlayAlbumAsync(string id);
    Task PlayArtistAsync(string id);
    Task PlayPlaylistAsync(Playlist playlist);
    void ToggleTrackLike(Track track);
    void OpenAlbum(string id);
    void OpenArtist(string id);
    void OpenPlaylist(Playlist playlist);
    void ShowToast(string message);
    void OpenAccount();
    Task OpenPrivacyAsync();
    void OpenQueue();
    void OpenNowPlaying();
    Task SearchFromShellAsync(string query);
    void RefreshCurrentPage();
    void OpenSettings();
    void GoBack();
    Task NavigateHomeAsync();
}
