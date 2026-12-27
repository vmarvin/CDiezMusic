namespace CDiezMusic.Core;

/// <summary>A full snapshot of the signed-in user's Yandex Music library (opt-in sync only).</summary>
public sealed class ServerLibrarySnapshot
{
    public List<Track> LikedTracks { get; set; } = new();
    public List<Album> LikedAlbums { get; set; } = new();
    public List<Artist> LikedArtists { get; set; } = new();
    public List<Playlist> SavedPlaylists { get; set; } = new();
    public List<Playlist> OwnedPlaylists { get; set; } = new();

    public int TotalTracks => LikedTracks.Count;
    public int TotalAlbums => LikedAlbums.Count;
    public int TotalArtists => LikedArtists.Count;
    public int TotalSavedPlaylists => SavedPlaylists.Count;
    public int TotalOwnedPlaylists => OwnedPlaylists.Count;
}

/// <summary>
/// One compact playback report for the opt-in listening-activity switch. Only the fields
/// below are sent to POST /play-audio; no device identifiers, IP hints or continuous progress.
/// </summary>
public sealed class PlaybackReport
{
    public string TrackId { get; set; } = "";
    public string AlbumId { get; set; } = "";
    public string? PlaylistId { get; set; }
    public string? Uid { get; set; }
    public string From { get; set; } = "yandex-music-wpf";
    public string PlayId { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public int TrackLengthSeconds { get; set; }
    public double TotalPlayedSeconds { get; set; }
    public double EndPositionSeconds { get; set; }
    public bool FromCache { get; set; } = true;
}
