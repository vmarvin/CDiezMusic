using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>A local audio file registered in the offline "My files" list.</summary>
public sealed class LocalAudioFile
{
    public string FilePath { get; set; } = "";
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public long? DurationMs { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore] public string Id => FilePath;
    [JsonIgnore] public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? Path.GetFileNameWithoutExtension(FilePath) : Title!;
    [JsonIgnore] public bool Exists => !string.IsNullOrEmpty(FilePath) && File.Exists(FilePath);
}

/// <summary>On-disk shape of library.json. Public so callers can inspect a snapshot via <see cref="LocalLibrary.Export"/>.</summary>
public sealed class LocalLibraryData
{
    public int Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public List<Track> LikedTracks { get; set; } = new();
    public List<Album> SavedAlbums { get; set; } = new();
    public List<Artist> SavedArtists { get; set; } = new();
    public List<Playlist> SavedPlaylists { get; set; } = new();
    public List<Playlist> OwnedPlaylists { get; set; } = new();
    public List<LocalAudioFile> LocalAudioFiles { get; set; } = new();
}

/// <summary>
/// Local-only library persisted as JSON at <c>%LocalAppData%/CDiezMusic/library.json</c>
/// (or an explicit path). Holds full liked-track/album/artist/playlist objects and local
/// audio file registrations. Every mutation is atomic and raises <see cref="Changed"/>.
/// No server calls are made by this class.
/// </summary>
public sealed class LocalLibrary
{
    private readonly object _gate = new();
    private readonly string _path;
    private LocalLibraryData _data = new();

    public LocalLibrary(string? path = null, bool autoSave = true)
    {
        _path = string.IsNullOrWhiteSpace(path) ? AppPaths.LibraryFile : Path.GetFullPath(path);
        AutoSave = autoSave;
        LoadFromDisk();
    }

    public string FilePath => _path;
    public bool AutoSave { get; set; }

    /// <summary>Raised after any mutation or reload (never while the internal lock is held).</summary>
    public event EventHandler? Changed;

    // ------------------------------------------------------------------ snapshots

    public IReadOnlyList<Track> LikedTracks { get { lock (_gate) return _data.LikedTracks.ToArray(); } }
    public IReadOnlyList<Album> SavedAlbums { get { lock (_gate) return _data.SavedAlbums.ToArray(); } }
    public IReadOnlyList<Artist> SavedArtists { get { lock (_gate) return _data.SavedArtists.ToArray(); } }
    public IReadOnlyList<Playlist> SavedPlaylists { get { lock (_gate) return _data.SavedPlaylists.ToArray(); } }
    public IReadOnlyList<Playlist> OwnedPlaylists { get { lock (_gate) return _data.OwnedPlaylists.ToArray(); } }
    public IReadOnlyList<LocalAudioFile> LocalAudioFiles { get { lock (_gate) return _data.LocalAudioFiles.ToArray(); } }

    public int LikedTrackCount { get { lock (_gate) return _data.LikedTracks.Count; } }
    public int SavedAlbumCount { get { lock (_gate) return _data.SavedAlbums.Count; } }
    public int SavedArtistCount { get { lock (_gate) return _data.SavedArtists.Count; } }
    public int SavedPlaylistCount { get { lock (_gate) return _data.SavedPlaylists.Count; } }
    public int OwnedPlaylistCount { get { lock (_gate) return _data.OwnedPlaylists.Count; } }
    public int LocalAudioFileCount { get { lock (_gate) return _data.LocalAudioFiles.Count; } }
    public DateTimeOffset UpdatedAt { get { lock (_gate) return _data.UpdatedAt; } }

    /// <summary>Deep-ish snapshot of everything currently stored.</summary>
    public LocalLibraryData Export()
    {
        lock (_gate)
        {
            return new LocalLibraryData
            {
                Version = _data.Version,
                UpdatedAt = _data.UpdatedAt,
                LikedTracks = _data.LikedTracks.ToList(),
                SavedAlbums = _data.SavedAlbums.ToList(),
                SavedArtists = _data.SavedArtists.ToList(),
                SavedPlaylists = _data.SavedPlaylists.ToList(),
                OwnedPlaylists = _data.OwnedPlaylists.ToList(),
                LocalAudioFiles = _data.LocalAudioFiles.ToList(),
            };
        }
    }

    // ------------------------------------------------------------------ tracks

    private static string TrackKey(Track t) => string.IsNullOrWhiteSpace(t.Id) ? "title:" + t.Title + "|" + t.ArtistsText : t.Id;

    public bool IsTrackLiked(string? trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return false;
        lock (_gate) return _data.LikedTracks.Any(t => string.Equals(TrackKey(t), trackId, StringComparison.Ordinal));
    }

    public Track? FindLikedTrack(string? trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return null;
        lock (_gate) return _data.LikedTracks.FirstOrDefault(t => string.Equals(TrackKey(t), trackId, StringComparison.Ordinal));
    }

    /// <summary>Adds (or refreshes) a liked track as a full object. Returns true when newly added.</summary>
    public bool AddLikedTrack(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var key = TrackKey(track);
        bool added;
        lock (_gate)
        {
            var idx = _data.LikedTracks.FindIndex(t => string.Equals(TrackKey(t), key, StringComparison.Ordinal));
            if (idx >= 0) { _data.LikedTracks[idx] = track; added = false; }
            else { _data.LikedTracks.Insert(0, track); added = true; }
        }
        AfterChange();
        return added;
    }

    public bool RemoveLikedTrack(string? trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return false;
        bool removed;
        lock (_gate) removed = _data.LikedTracks.RemoveAll(t => string.Equals(TrackKey(t), trackId, StringComparison.Ordinal)) > 0;
        if (removed) AfterChange();
        return removed;
    }

    /// <summary>Toggle like state. Returns the new state (true = liked).</summary>
    public bool ToggleTrackLike(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var key = TrackKey(track);
        bool nowLiked;
        lock (_gate)
        {
            var idx = _data.LikedTracks.FindIndex(t => string.Equals(TrackKey(t), key, StringComparison.Ordinal));
            if (idx >= 0) { _data.LikedTracks.RemoveAt(idx); nowLiked = false; }
            else { _data.LikedTracks.Insert(0, track); nowLiked = true; }
        }
        AfterChange();
        return nowLiked;
    }

    // ------------------------------------------------------------------ albums

    public bool IsAlbumSaved(string? albumId)
    {
        if (string.IsNullOrWhiteSpace(albumId)) return false;
        lock (_gate) return _data.SavedAlbums.Any(a => string.Equals(a.Id, albumId, StringComparison.Ordinal));
    }

    public Album? FindAlbum(string? albumId)
    {
        if (string.IsNullOrWhiteSpace(albumId)) return null;
        lock (_gate) return _data.SavedAlbums.FirstOrDefault(a => string.Equals(a.Id, albumId, StringComparison.Ordinal));
    }

    public bool AddAlbum(Album album)
    {
        ArgumentNullException.ThrowIfNull(album);
        bool added;
        lock (_gate)
        {
            var idx = _data.SavedAlbums.FindIndex(a => string.Equals(a.Id, album.Id, StringComparison.Ordinal));
            if (idx >= 0) { _data.SavedAlbums[idx] = album; added = false; }
            else { _data.SavedAlbums.Insert(0, album); added = true; }
        }
        AfterChange();
        return added;
    }

    public bool RemoveAlbum(string? albumId)
    {
        if (string.IsNullOrWhiteSpace(albumId)) return false;
        bool removed;
        lock (_gate) removed = _data.SavedAlbums.RemoveAll(a => string.Equals(a.Id, albumId, StringComparison.Ordinal)) > 0;
        if (removed) AfterChange();
        return removed;
    }

    public bool ToggleAlbum(Album album)
    {
        ArgumentNullException.ThrowIfNull(album);
        bool nowSaved;
        lock (_gate)
        {
            var idx = _data.SavedAlbums.FindIndex(a => string.Equals(a.Id, album.Id, StringComparison.Ordinal));
            if (idx >= 0) { _data.SavedAlbums.RemoveAt(idx); nowSaved = false; }
            else { _data.SavedAlbums.Insert(0, album); nowSaved = true; }
        }
        AfterChange();
        return nowSaved;
    }

    // ------------------------------------------------------------------ artists

    public bool IsArtistSaved(string? artistId)
    {
        if (string.IsNullOrWhiteSpace(artistId)) return false;
        lock (_gate) return _data.SavedArtists.Any(a => string.Equals(a.Id, artistId, StringComparison.Ordinal));
    }

    public Artist? FindArtist(string? artistId)
    {
        if (string.IsNullOrWhiteSpace(artistId)) return null;
        lock (_gate) return _data.SavedArtists.FirstOrDefault(a => string.Equals(a.Id, artistId, StringComparison.Ordinal));
    }

    public bool AddArtist(Artist artist)
    {
        ArgumentNullException.ThrowIfNull(artist);
        bool added;
        lock (_gate)
        {
            var idx = _data.SavedArtists.FindIndex(a => string.Equals(a.Id, artist.Id, StringComparison.Ordinal));
            if (idx >= 0) { _data.SavedArtists[idx] = artist; added = false; }
            else { _data.SavedArtists.Insert(0, artist); added = true; }
        }
        AfterChange();
        return added;
    }

    public bool RemoveArtist(string? artistId)
    {
        if (string.IsNullOrWhiteSpace(artistId)) return false;
        bool removed;
        lock (_gate) removed = _data.SavedArtists.RemoveAll(a => string.Equals(a.Id, artistId, StringComparison.Ordinal)) > 0;
        if (removed) AfterChange();
        return removed;
    }

    public bool ToggleArtist(Artist artist)
    {
        ArgumentNullException.ThrowIfNull(artist);
        bool nowSaved;
        lock (_gate)
        {
            var idx = _data.SavedArtists.FindIndex(a => string.Equals(a.Id, artist.Id, StringComparison.Ordinal));
            if (idx >= 0) { _data.SavedArtists.RemoveAt(idx); nowSaved = false; }
            else { _data.SavedArtists.Insert(0, artist); nowSaved = true; }
        }
        AfterChange();
        return nowSaved;
    }

    // ------------------------------------------------------------------ playlists

    private static string PlaylistKey(Playlist p) =>
        !string.IsNullOrWhiteSpace(p.PlaylistUuid) ? p.PlaylistUuid! : p.Uid + ":" + p.Kind;

    private static bool PlaylistMatches(Playlist p, string key) =>
        string.Equals(p.PlaylistUuid, key, StringComparison.Ordinal) ||
        string.Equals(p.Uid + ":" + p.Kind, key, StringComparison.Ordinal) ||
        string.Equals(PlaylistKey(p), key, StringComparison.Ordinal);

    public bool IsPlaylistSaved(string? playlistKey)
    {
        if (string.IsNullOrWhiteSpace(playlistKey)) return false;
        lock (_gate) return _data.SavedPlaylists.Any(p => PlaylistMatches(p, playlistKey!));
    }

    public Playlist? FindPlaylist(string? playlistKey)
    {
        if (string.IsNullOrWhiteSpace(playlistKey)) return null;
        lock (_gate) return _data.SavedPlaylists.FirstOrDefault(p => PlaylistMatches(p, playlistKey!));
    }

    public bool AddPlaylist(Playlist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        var key = PlaylistKey(playlist);
        bool added;
        lock (_gate)
        {
            var idx = _data.SavedPlaylists.FindIndex(p => PlaylistMatches(p, key));
            if (idx >= 0) { _data.SavedPlaylists[idx] = playlist; added = false; }
            else { _data.SavedPlaylists.Insert(0, playlist); added = true; }
        }
        AfterChange();
        return added;
    }

    public bool RemovePlaylist(string? playlistKey)
    {
        if (string.IsNullOrWhiteSpace(playlistKey)) return false;
        bool removed;
        lock (_gate) removed = _data.SavedPlaylists.RemoveAll(p => PlaylistMatches(p, playlistKey!)) > 0;
        if (removed) AfterChange();
        return removed;
    }

    public bool TogglePlaylist(Playlist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        var key = PlaylistKey(playlist);
        bool nowSaved;
        lock (_gate)
        {
            var idx = _data.SavedPlaylists.FindIndex(p => PlaylistMatches(p, key));
            if (idx >= 0) { _data.SavedPlaylists.RemoveAt(idx); nowSaved = false; }
            else { _data.SavedPlaylists.Insert(0, playlist); nowSaved = true; }
        }
        AfterChange();
        return nowSaved;
    }

    // ---------------------------------------------------- own playlists (edited via opt-in sync)

    /// <summary>True when the key belongs to an own (server-backed, editable) playlist in the local library.</summary>
    public bool IsOwnedPlaylist(string? playlistKey)
    {
        if (string.IsNullOrWhiteSpace(playlistKey)) return false;
        lock (_gate) return _data.OwnedPlaylists.Any(p => PlaylistMatches(p, playlistKey!));
    }

    /// <summary>Insert or replace an own playlist (metadata + tracks when the caller has the full detail).</summary>
    public bool UpsertOwnedPlaylist(Playlist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        var key = PlaylistKey(playlist);
        bool added;
        lock (_gate)
        {
            var idx = _data.OwnedPlaylists.FindIndex(p => PlaylistMatches(p, key));
            if (idx >= 0) { _data.OwnedPlaylists[idx] = playlist; added = false; }
            else { _data.OwnedPlaylists.Insert(0, playlist); added = true; }
            _data.UpdatedAt = DateTimeOffset.UtcNow;
        }
        AfterChange();
        return added;
    }

    /// <summary>Rename the local copy after the server confirmed the rename. Returns false when the playlist is not owned.</summary>
    public bool RenameOwnedPlaylist(string? playlistKey, string title)
    {
        if (string.IsNullOrWhiteSpace(playlistKey) || string.IsNullOrWhiteSpace(title)) return false;
        bool changed;
        lock (_gate)
        {
            var playlist = _data.OwnedPlaylists.FirstOrDefault(p => PlaylistMatches(p, playlistKey!));
            changed = playlist is not null;
            if (changed)
            {
                playlist!.Title = title;
                _data.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }
        if (changed) AfterChange();
        return changed;
    }

    /// <summary>Remove the local copy after the server confirmed deletion. Returns false when the playlist is not owned.</summary>
    public bool RemoveOwnedPlaylist(string? playlistKey)
    {
        if (string.IsNullOrWhiteSpace(playlistKey)) return false;
        bool removed;
        lock (_gate)
        {
            removed = _data.OwnedPlaylists.RemoveAll(p => PlaylistMatches(p, playlistKey!)) > 0;
            if (removed) _data.UpdatedAt = DateTimeOffset.Now;
        }
        if (removed) AfterChange();
        return removed;
    }

    /// <summary>
    /// Atomically replace the favorite sets with a server library snapshot (used only while
    /// opt-in server sync is active). Local audio files are never touched. Raises Changed once.
    /// </summary>
    public void ReplaceFavorites(
        IEnumerable<Track> likedTracks,
        IEnumerable<Album> savedAlbums,
        IEnumerable<Artist> savedArtists,
        IEnumerable<Playlist> savedPlaylists,
        IEnumerable<Playlist> ownedPlaylists)
    {
        var tracks = Deduplicate(likedTracks, TrackKey);
        var albums = Deduplicate(savedAlbums, a => a.Id);
        var artists = Deduplicate(savedArtists, a => a.Id);
        var saved = Deduplicate(savedPlaylists, PlaylistKey);
        var owned = Deduplicate(ownedPlaylists, PlaylistKey);
        lock (_gate)
        {
            _data.LikedTracks = tracks;
            _data.SavedAlbums = albums;
            _data.SavedArtists = artists;
            _data.SavedPlaylists = saved;
            _data.OwnedPlaylists = owned;
            _data.UpdatedAt = DateTimeOffset.UtcNow;
        }
        if (AutoSave) Save();
        RaiseChanged();
    }

    private static List<T> Deduplicate<T>(IEnumerable<T> items, Func<T, string> keySelector)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<T>();
        foreach (var item in items)
        {
            if (item is null) continue;
            var key = keySelector(item);
            if (string.IsNullOrWhiteSpace(key) || seen.Add(key)) result.Add(item);
        }
        return result;
    }

    // ------------------------------------------------------------------ local audio files

    public bool IsLocalAudioFileAdded(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var full = SafeFullPath(path);
        lock (_gate) return _data.LocalAudioFiles.Any(f => string.Equals(f.FilePath, full, StringComparison.OrdinalIgnoreCase));
    }

    public LocalAudioFile? FindLocalAudioFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var full = SafeFullPath(path);
        lock (_gate) return _data.LocalAudioFiles.FirstOrDefault(f => string.Equals(f.FilePath, full, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Register a local audio file. Returns the stored entry; refreshes metadata when already present.</summary>
    public LocalAudioFile AddLocalAudioFile(string path, string? title = null, string? artist = null, string? album = null, long? durationMs = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.", nameof(path));
        var full = SafeFullPath(path);
        var entry = new LocalAudioFile
        {
            FilePath = full,
            Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(full) : title,
            Artist = artist,
            Album = album,
            DurationMs = durationMs,
            AddedAt = DateTimeOffset.Now,
        };
        return AddLocalAudioFile(entry);
    }

    public LocalAudioFile AddLocalAudioFile(LocalAudioFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (string.IsNullOrWhiteSpace(file.FilePath)) throw new ArgumentException("A file path is required.", nameof(file));
        file.FilePath = SafeFullPath(file.FilePath);
        lock (_gate)
        {
            var idx = _data.LocalAudioFiles.FindIndex(f => string.Equals(f.FilePath, file.FilePath, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                if (file.AddedAt == default) file.AddedAt = _data.LocalAudioFiles[idx].AddedAt;
                _data.LocalAudioFiles[idx] = file;
            }
            else
            {
                if (file.AddedAt == default) file.AddedAt = DateTimeOffset.Now;
                _data.LocalAudioFiles.Insert(0, file);
            }
        }
        AfterChange();
        return file;
    }

    public bool RemoveLocalAudioFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var full = SafeFullPath(path);
        bool removed;
        lock (_gate) removed = _data.LocalAudioFiles.RemoveAll(f => string.Equals(f.FilePath, full, StringComparison.OrdinalIgnoreCase)) > 0;
        if (removed) AfterChange();
        return removed;
    }

    private static string SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); } catch { return path; }
    }

    // ------------------------------------------------------------------ persistence

    /// <summary>Remove every stored item (does not delete audio files from disk).</summary>
    public void ClearAll()
    {
        lock (_gate) _data = new LocalLibraryData { UpdatedAt = DateTimeOffset.Now };
        AfterChange();
    }

    /// <summary>Re-read library.json from disk. A missing or corrupt file yields an empty library.</summary>
    public void Reload()
    {
        LoadFromDisk();
        RaiseChanged();
    }

    /// <summary>Atomically write the current snapshot. Throws on IO errors.</summary>
    public void Save()
    {
        string json;
        lock (_gate)
        {
            _data.UpdatedAt = DateTimeOffset.Now;
            json = JsonSerializer.Serialize(_data, YandexJson.WriteOptions);
        }
        AtomicFile.WriteAllText(_path, json);
    }

    private void AfterChange()
    {
        if (AutoSave) Save();
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); } catch { /* never let a UI subscriber break a mutation */ }
    }

    private void LoadFromDisk()
    {
        LocalLibraryData loaded;
        try
        {
            if (!File.Exists(_path))
            {
                loaded = new LocalLibraryData();
            }
            else
            {
                var json = File.ReadAllText(_path);
                loaded = string.IsNullOrWhiteSpace(json)
                    ? new LocalLibraryData()
                    : JsonSerializer.Deserialize<LocalLibraryData>(json, YandexJson.Options) ?? new LocalLibraryData();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Corrupt/unreadable library must not crash startup: start empty (file left untouched until next save).
            loaded = new LocalLibraryData();
        }

        loaded.LikedTracks ??= new();
        loaded.SavedAlbums ??= new();
        loaded.SavedArtists ??= new();
        loaded.SavedPlaylists ??= new();
        loaded.LocalAudioFiles ??= new();
        loaded.LikedTracks.RemoveAll(t => t == null);
        loaded.SavedAlbums.RemoveAll(a => a == null);
        loaded.SavedArtists.RemoveAll(a => a == null);
        loaded.SavedPlaylists.RemoveAll(p => p == null);
        loaded.LocalAudioFiles.RemoveAll(f => f == null);
        lock (_gate) _data = loaded;
    }
}
