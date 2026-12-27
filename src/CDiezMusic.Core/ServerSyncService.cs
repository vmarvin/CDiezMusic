namespace CDiezMusic.Core;

/// <summary>Outcome of one opt-in server library sync.</summary>
public sealed class ServerSyncSummary
{
    public DateTimeOffset SyncedAt { get; init; } = DateTimeOffset.UtcNow;
    public int PushedTracks { get; init; }
    public int PushedAlbums { get; init; }
    public int PushedArtists { get; init; }
    public int PushedPlaylists { get; init; }
    public int LikedTracks { get; init; }
    public int LikedAlbums { get; init; }
    public int LikedArtists { get; init; }
    public int SavedPlaylists { get; init; }
    public int OwnedPlaylists { get; init; }

    public string Describe() =>
        $"{LikedTracks} liked tracks, {LikedAlbums} albums, {LikedArtists} artists, " +
        $"{SavedPlaylists} saved playlists, {OwnedPlaylists} own playlists";
}

/// <summary>
/// Coordinates the opt-in server features with the local library. It is only invoked by the
/// app while the user has enabled server sync and is signed in. On an initial enable it pushes
/// the local favorites once (so nothing local is lost), then replaces the local favorite sets
/// with the server snapshot. Later syncs pull the server state; individual toggles are sent to
/// the server first and only written locally after the server confirms, so there is no
/// silent divergence or rollback guesswork.
/// </summary>
public sealed class ServerSyncService
{
    private readonly YandexMusicClient _client;

    public ServerSyncService(YandexMusicClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>Run a full sync. <paramref name="pushLocalFirst"/> is true only for the first sync after enabling.</summary>
    public async Task<ServerSyncSummary> SyncAsync(string uid, LocalLibrary library, bool pushLocalFirst, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) throw new ArgumentException("A signed-in account uid is required.", nameof(uid));
        ArgumentNullException.ThrowIfNull(library);

        int pushedTracks = 0, pushedAlbums = 0, pushedArtists = 0, pushedPlaylists = 0;
        if (pushLocalFirst)
            (pushedTracks, pushedAlbums, pushedArtists, pushedPlaylists) = await PushLocalFavoritesAsync(uid, library, ct).ConfigureAwait(false);

        var snapshot = await _client.GetServerLibraryAsync(uid, ct).ConfigureAwait(false);
        library.ReplaceFavorites(snapshot.LikedTracks, snapshot.LikedAlbums, snapshot.LikedArtists, snapshot.SavedPlaylists, snapshot.OwnedPlaylists);

        return new ServerSyncSummary
        {
            SyncedAt = DateTimeOffset.UtcNow,
            PushedTracks = pushedTracks,
            PushedAlbums = pushedAlbums,
            PushedArtists = pushedArtists,
            PushedPlaylists = pushedPlaylists,
            LikedTracks = snapshot.LikedTracks.Count,
            LikedAlbums = snapshot.LikedAlbums.Count,
            LikedArtists = snapshot.LikedArtists.Count,
            SavedPlaylists = snapshot.SavedPlaylists.Count,
            OwnedPlaylists = snapshot.OwnedPlaylists.Count,
        };
    }

    /// <summary>Push local-only favorites to the server (idempotent add-multiple). Used on first enable.</summary>
    private async Task<(int Tracks, int Albums, int Artists, int Playlists)> PushLocalFavoritesAsync(string uid, LocalLibrary library, CancellationToken ct)
    {
        var tracks = library.LikedTracks.Select(TrackLikeId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        var albums = library.SavedAlbums.Select(a => a.Id).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        var artists = library.SavedArtists.Select(a => a.Id).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        var playlists = library.SavedPlaylists.Select(p => PlaylistLikeId(p, uid)).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();

        if (tracks.Count > 0) await _client.SetLikedAsync(uid, "track", tracks, liked: true, ct).ConfigureAwait(false);
        if (albums.Count > 0) await _client.SetLikedAsync(uid, "album", albums, liked: true, ct).ConfigureAwait(false);
        if (artists.Count > 0) await _client.SetLikedAsync(uid, "artist", artists, liked: true, ct).ConfigureAwait(false);
        if (playlists.Count > 0) await _client.SetLikedAsync(uid, "playlist", playlists, liked: true, ct).ConfigureAwait(false);
        return (tracks.Count, albums.Count, artists.Count, playlists.Count);
    }

    // ------------------------------------------------------------------
    // Server-first toggles. Local state changes only after the server confirms.
    // ------------------------------------------------------------------

    public async Task<bool> ToggleTrackSavedAsync(string uid, LocalLibrary library, Track track, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(track);
        var target = !library.IsTrackLiked(track.Id);
        await _client.SetTrackLikedAsync(uid, track.Id, target, track.Albums.FirstOrDefault()?.Id, ct).ConfigureAwait(false);
        if (target) library.AddLikedTrack(track); else library.RemoveLikedTrack(track.Id);
        return target;
    }

    public async Task<bool> ToggleAlbumSavedAsync(string uid, LocalLibrary library, Album album, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(album);
        var target = !library.IsAlbumSaved(album.Id);
        await _client.SetLikedAsync(uid, "album", new[] { album.Id }, target, ct).ConfigureAwait(false);
        if (target) library.AddAlbum(album); else library.RemoveAlbum(album.Id);
        return target;
    }

    public async Task<bool> ToggleArtistSavedAsync(string uid, LocalLibrary library, Artist artist, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(artist);
        var target = !library.IsArtistSaved(artist.Id);
        await _client.SetLikedAsync(uid, "artist", new[] { artist.Id }, target, ct).ConfigureAwait(false);
        if (target) library.AddArtist(artist); else library.RemoveArtist(artist.Id);
        return target;
    }

    public async Task<bool> TogglePlaylistSavedAsync(string uid, LocalLibrary library, Playlist playlist, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        var likeId = PlaylistLikeId(playlist, uid);
        if (string.IsNullOrWhiteSpace(likeId))
            throw new InvalidOperationException("This playlist has no owner/kind identifier, so it cannot be synced as a Yandex like.");

        var currentlySaved = library.IsPlaylistSaved(playlist.PlaylistUuid ?? "") || library.IsPlaylistSaved(playlist.Key) || library.IsPlaylistSaved(likeId);
        var target = !currentlySaved;
        await _client.SetLikedAsync(uid, "playlist", new[] { likeId }, target, ct).ConfigureAwait(false);
        if (target)
        {
            library.AddPlaylist(playlist);
        }
        else
        {
            library.RemovePlaylist(playlist.PlaylistUuid ?? "");
            library.RemovePlaylist(playlist.Key);
            library.RemovePlaylist(likeId);
        }
        return target;
    }

    /// <summary>Build the composite playlist-like id required by the Yandex likes API.</summary>
    public static string PlaylistLikeId(Playlist playlist, string fallbackOwnerUid = "")
    {
        if (playlist is null || string.IsNullOrWhiteSpace(playlist.Kind)) return "";
        var owner = !string.IsNullOrWhiteSpace(playlist.OwnerUid) ? playlist.OwnerUid : fallbackOwnerUid;
        return string.IsNullOrWhiteSpace(owner) ? "" : owner.Trim() + ":" + playlist.Kind.Trim();
    }

    /// <summary>Track likes prefer the composite "trackId:albumId" id used by the reference client.</summary>
    public static string TrackLikeId(Track track)
    {
        if (track is null || string.IsNullOrWhiteSpace(track.Id)) return "";
        var album = track.Albums.FirstOrDefault()?.Id;
        return string.IsNullOrWhiteSpace(album) ? track.Id.Trim() : track.Id.Trim() + ":" + album.Trim();
    }

    // ------------------------------------------------------------------
    // Own-playlist editing (two-way sync when the server-sync opt-in is on).
    // Every mutation is server-first; the local library is updated only after
    // the server confirmed it. Track adds/removes re-read the playlist for a
    // fresh revision and retry once on HTTP 412 (stale revision).
    // ------------------------------------------------------------------

    private static void RequireOwnedPlaylist(LocalLibrary library, Playlist playlist)
    {
        if (playlist is null) throw new ArgumentNullException(nameof(playlist));
        if (string.IsNullOrWhiteSpace(playlist.Kind) || !library.IsOwnedPlaylist(playlist.Key))
            throw new InvalidOperationException("Only your own Yandex playlists can be edited while server sync is on.");
    }

    /// <summary>Create an own playlist on the server, then add it to the local My Music list.</summary>
    public async Task<Playlist> CreateOwnedPlaylistAsync(string uid, LocalLibrary library, string title, string visibility = "private", CancellationToken ct = default)
    {
        var created = await _client.CreatePlaylistAsync(uid, title, visibility, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(created.Kind))
            throw new InvalidOperationException("The server did not return a playlist kind for the new playlist.");
        if (string.IsNullOrWhiteSpace(created.Uid)) created.Uid = uid;
        if (string.IsNullOrWhiteSpace(created.Title)) created.Title = (title ?? "").Trim();
        if (string.IsNullOrWhiteSpace(created.Visibility)) created.Visibility = string.Equals(visibility, "public", StringComparison.OrdinalIgnoreCase) ? "public" : "private";
        library.UpsertOwnedPlaylist(created);
        return created;
    }

    /// <summary>Rename an own playlist on the server first, then in the local library.</summary>
    public async Task<bool> RenameOwnedPlaylistAsync(string uid, LocalLibrary library, Playlist playlist, string title, CancellationToken ct = default)
    {
        RequireOwnedPlaylist(library, playlist);
        var trimmed = (title ?? "").Trim();
        if (trimmed.Length == 0) throw new ArgumentException("Playlist title is required.", nameof(title));
        await _client.RenamePlaylistAsync(uid, playlist.Kind, trimmed, ct).ConfigureAwait(false);
        return library.RenameOwnedPlaylist(playlist.Key, trimmed);
    }

    /// <summary>Delete an own playlist on the server first, then remove it locally.</summary>
    public async Task<bool> DeleteOwnedPlaylistAsync(string uid, LocalLibrary library, Playlist playlist, CancellationToken ct = default)
    {
        RequireOwnedPlaylist(library, playlist);
        await _client.DeletePlaylistAsync(uid, playlist.Kind, ct).ConfigureAwait(false);
        return library.RemoveOwnedPlaylist(playlist.Key);
    }

    /// <summary>
    /// Append a track to an own playlist. Reads a fresh revision first; a duplicate returns
    /// false without sending a change. A 412 (another client changed the playlist) triggers one
    /// fresh re-read and retry with recomputed indices; the local detail is refreshed afterwards.
    /// </summary>
    public async Task<bool> AddTrackToOwnedPlaylistAsync(string uid, LocalLibrary library, Playlist playlist, Track track, CancellationToken ct = default)
    {
        RequireOwnedPlaylist(library, playlist);
        if (track is null || string.IsNullOrWhiteSpace(track.Id)) throw new ArgumentException("Track is required.", nameof(track));
        var albumId = track.Albums.FirstOrDefault()?.Id;
        if (string.IsNullOrWhiteSpace(albumId))
            throw new InvalidOperationException("This track has no album id, so it cannot be added to a Yandex playlist.");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var fresh = await _client.GetUserPlaylistAsync(uid, playlist.Kind, ct).ConfigureAwait(false);
            var exists = fresh.TrackEntries.Any(e => string.Equals(e.Track?.Id, track.Id, StringComparison.Ordinal) ||
                                                     string.Equals(e.Id, track.Id, StringComparison.Ordinal));
            if (exists) return false;
            try
            {
                await _client.InsertPlaylistTrackAsync(uid, playlist.Kind, track.Id, albumId!, fresh.TrackEntries.Count,
                    fresh.Revision ?? 1, ct).ConfigureAwait(false);
            }
            catch (YandexApiException ex) when (ex.StatusCode == 412 && attempt == 0)
            {
                continue; // stale revision: re-read and recompute
            }
            var updated = await _client.GetUserPlaylistAsync(uid, playlist.Kind, ct).ConfigureAwait(false);
            library.UpsertOwnedPlaylist(updated);
            return true;
        }
        throw new InvalidOperationException("The playlist changed on the server. Reopen it and try again.");
    }

    /// <summary>Remove the first occurrence of a track from an own playlist (fresh revision, one 412 retry).</summary>
    public async Task<bool> RemoveTrackFromOwnedPlaylistAsync(string uid, LocalLibrary library, Playlist playlist, Track track, CancellationToken ct = default)
    {
        RequireOwnedPlaylist(library, playlist);
        if (track is null || string.IsNullOrWhiteSpace(track.Id)) throw new ArgumentException("Track is required.", nameof(track));

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var fresh = await _client.GetUserPlaylistAsync(uid, playlist.Kind, ct).ConfigureAwait(false);
            var index = fresh.TrackEntries.FindIndex(e => string.Equals(e.Track?.Id, track.Id, StringComparison.Ordinal) ||
                                                          string.Equals(e.Id, track.Id, StringComparison.Ordinal));
            if (index < 0) return false;
            try
            {
                await _client.DeletePlaylistTrackAsync(uid, playlist.Kind, index, index, fresh.Revision ?? 1, ct).ConfigureAwait(false);
            }
            catch (YandexApiException ex) when (ex.StatusCode == 412 && attempt == 0)
            {
                continue; // stale revision: re-read and recompute the index
            }
            var updated = await _client.GetUserPlaylistAsync(uid, playlist.Kind, ct).ConfigureAwait(false);
            library.UpsertOwnedPlaylist(updated);
            return true;
        }
        throw new InvalidOperationException("The playlist changed on the server. Reopen it and try again.");
    }
}
