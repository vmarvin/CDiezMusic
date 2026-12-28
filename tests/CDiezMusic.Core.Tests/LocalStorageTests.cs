using System.Text;
using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

internal static class LocalStorageTests
{
    public static Task LocalLibraryRoundtrip()
    {
        var dir = T.Tmp("library");
        var path = Path.Combine(dir, "library.json");
        var lib = new LocalLibrary(path);
        var events = 0;
        lib.Changed += (_, _) => Interlocked.Increment(ref events);

        T.Assert(!File.Exists(path), "no file before first mutation");
        T.Equal(0, lib.LikedTracks.Count, "fresh library empty");

        var track = new Track
        {
            Id = "101",
            Title = "Demo Track",
            DurationMs = 1234,
            CoverUri = "avatars.yandex.net/get-music-content/1/t/%%",
            Artists = new List<Artist> { new() { Id = "1", Name = "Artist One" } },
        };
        T.Assert(lib.ToggleTrackLike(track), "toggle on -> liked");
        T.Assert(lib.IsTrackLiked("101"), "lookup liked by id");
        T.Assert(events == 1, "Changed raised once after toggle");
        T.Assert(File.Exists(path), "library.json written atomically on mutation");
        T.Equal(0, Directory.GetFiles(dir, "*.tmp-*").Length, "no atomic temp files left");

        var lib2 = new LocalLibrary(path);
        T.Equal(1, lib2.LikedTracks.Count, "new instance loads liked track");
        T.Equal("Demo Track", lib2.LikedTracks[0].Title, "full track object persisted (title)");
        T.Equal("101", lib2.LikedTracks[0].Id, "full track object persisted (id)");
        T.Equal(1, lib2.LikedTracks[0].Artists.Count, "nested artist persisted");
        T.Assert(lib2.LikedTracks[0].Artists[0].Name == "Artist One", "nested artist name persisted");
        T.Assert(lib2.FindLikedTrack("101") != null, "FindLikedTrack");
        T.Assert(lib2.ToggleTrackLike(track) == false, "toggle off -> unliked");
        T.Assert(!lib2.IsTrackLiked("101"), "removed from liked");
        T.Equal(0, new LocalLibrary(path).LikedTracks.Count, "removal persisted");

        // Albums.
        var album = DemoData.Album();
        T.Assert(!lib.IsAlbumSaved(album.Id), "album not saved initially");
        T.Assert(lib.ToggleAlbum(album), "toggle album on");
        T.Assert(lib.IsAlbumSaved(album.Id), "album saved lookup");
        T.Assert(lib.FindAlbum(album.Id) != null, "FindAlbum");
        var lib3 = new LocalLibrary(path);
        T.Equal(1, lib3.SavedAlbums.Count, "saved album persisted");
        T.Equal(album.Tracks.Count, lib3.SavedAlbums[0].Tracks.Count, "saved album full volumes/tracks persisted");
        T.Assert(lib3.ToggleAlbum(album) == false, "toggle album off");
        T.Assert(!lib3.IsAlbumSaved(album.Id), "album removed");

        // Artists.
        var artist = new Artist { Id = "77", Name = "The Artist", Genres = new List<string> { "rock" } };
        T.Assert(lib.AddArtist(artist), "AddArtist newly added");
        T.Assert(!lib.AddArtist(artist), "AddArtist existing refreshed");
        T.Assert(lib.IsArtistSaved("77"), "artist saved lookup");
        T.Assert(lib.RemoveArtist("77"), "RemoveArtist");
        T.Assert(!lib.RemoveArtist("77"), "RemoveArtist missing returns false");
        T.Assert(lib.AddArtist(artist), "re-add artist");
        T.Assert(new LocalLibrary(path).SavedArtists.Count == 1, "artist persisted");

        // Playlists (uuid or uid:kind keys).
        var playlist = new Playlist { Uid = "5", Kind = "9", Title = "Mix", PlaylistUuid = "uuid-xyz" };
        T.Assert(lib.AddPlaylist(playlist), "AddPlaylist");
        T.Assert(lib.IsPlaylistSaved("uuid-xyz"), "playlist lookup by uuid");
        T.Assert(lib.IsPlaylistSaved("5:9"), "playlist lookup by uid:kind");
        T.Assert(lib.FindPlaylist("5:9") != null, "FindPlaylist");
        T.Assert(new LocalLibrary(path).IsPlaylistSaved("uuid-xyz"), "playlist persisted");
        T.Assert(lib.TogglePlaylist(playlist) == false, "TogglePlaylist removes");
        T.Assert(!lib.IsPlaylistSaved("5:9"), "playlist removed");

        // Local audio files.
        var audioPath = Path.Combine(dir, "sample.mp3");
        File.WriteAllBytes(audioPath, new byte[] { 1, 2, 3, 4 });
        var audio = lib.AddLocalAudioFile(audioPath);
        T.Assert(lib.IsLocalAudioFileAdded(audioPath), "local audio registered");
        T.Equal(Path.GetFullPath(audioPath), audio.FilePath, "local audio full path");
        T.Equal("sample", audio.Title, "local audio default title from filename");
        T.Assert(audio.AddedAt > DateTimeOffset.UtcNow.AddMinutes(-5), "local audio AddedAt");
        var lib4 = new LocalLibrary(path);
        T.Equal(1, lib4.LocalAudioFiles.Count, "local audio persisted");
        T.Assert(lib4.RemoveLocalAudioFile(audioPath), "RemoveLocalAudioFile");
        T.Assert(!lib4.IsLocalAudioFileAdded(audioPath), "local audio removed");
        T.Equal(0, new LocalLibrary(path).LocalAudioFiles.Count, "local audio removal persisted");

        // Corrupt file -> empty library, no crash.
        var corruptDir = T.Tmp("library-corrupt");
        var corruptPath = Path.Combine(corruptDir, "library.json");
        File.WriteAllText(corruptPath, "{ this is not json");
        var corrupt = new LocalLibrary(corruptPath);
        T.Equal(0, corrupt.LikedTracks.Count, "corrupt library loads empty");
        corrupt.Reload();
        T.Equal(0, corrupt.LikedTracks.Count, "Reload on corrupt stays empty");

        // ClearAll.
        lib.AddLikedTrack(track);
        lib.ClearAll();
        T.Equal(0, new LocalLibrary(path).LikedTracks.Count, "ClearAll persisted");

        // Default path contract (unless YM_DATA_DIR is set).
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YM_DATA_DIR")))
        {
            T.Assert(AppPaths.LibraryFile.EndsWith(Path.Combine("CDiezMusic", "library.json"), StringComparison.OrdinalIgnoreCase), "default library path under CDiezMusic");
            T.Assert(AppPaths.SettingsFile.EndsWith("settings.json", StringComparison.OrdinalIgnoreCase), "default settings file name");
            T.Assert(AppPaths.TokenFile.EndsWith("session.dat", StringComparison.OrdinalIgnoreCase), "default token file name");
        }
        return Task.CompletedTask;
    }

    public static Task SettingsRoundtrip()
    {
        var dir = T.Tmp("settings");
        var path = Path.Combine(dir, "settings.json");
        var store = new SettingsStore(path);
        var s = store.Current;
        T.Equal("Dark", s.Theme, "default theme");
        T.Equal(ProxyMode.System, s.ProxyMode, "default proxy mode");
        T.Assert(s.CustomProxy == null, "default custom proxy null");
        T.Assert(Math.Abs(s.Volume - 0.8) < 0.0001, "default volume 0.8");
        T.Equal(512, s.CacheLimitMb, "default cache limit");
        T.Assert(s.AutoScrollToCurrentTrack, "auto-scroll to current track is on by default");

        var changed = 0;
        store.Changed += (_, _) => changed++;
        s.Theme = "Light";
        s.ProxyMode = ProxyMode.Custom;
        s.CustomProxy = "http://127.0.0.1:10808";
        s.Volume = 0.42;
        s.CacheLimitMb = 256;
        s.AutoScrollToCurrentTrack = false;
        store.Save();
        T.Assert(changed >= 1, "Changed raised on Save");
        T.Assert(File.Exists(path), "settings.json written");
        T.Equal(0, Directory.GetFiles(dir, "*.tmp-*").Length, "no atomic temp files left");
        var raw = File.ReadAllText(path);
        T.Assert(raw.Contains("\"Custom\"", StringComparison.Ordinal), "enum serialized as readable string: " + raw);
        T.Assert(raw.Contains("\"Theme\": \"Light\"", StringComparison.Ordinal), "settings JSON readable");

        var store2 = new SettingsStore(path);
        var loaded = store2.Load();
        T.Equal("Light", loaded.Theme, "theme roundtrip");
        T.Equal(ProxyMode.Custom, loaded.ProxyMode, "proxy mode roundtrip");
        T.Equal("http://127.0.0.1:10808", loaded.CustomProxy, "custom proxy roundtrip");
        T.Assert(Math.Abs(loaded.Volume - 0.42) < 0.0001, "volume roundtrip");
        T.Equal(256, loaded.CacheLimitMb, "cache limit roundtrip");
        T.Assert(!loaded.AutoScrollToCurrentTrack, "auto-scroll setting roundtrip");

        // Normalization clamps invalid values.
        store.Save(new AppSettings { Theme = "", Volume = 5.0, CacheLimitMb = -3, ProxyMode = (ProxyMode)999 });
        var fixedUp = store.Load();
        T.Equal("Dark", fixedUp.Theme, "blank theme normalized");
        T.Assert(Math.Abs(fixedUp.Volume - 1.0) < 0.0001, "volume clamped to 1.0");
        T.Equal(512, fixedUp.CacheLimitMb, "invalid cache limit reset to default");
        T.Equal(ProxyMode.System, fixedUp.ProxyMode, "invalid enum reset to System");

        // Corrupt / missing.
        var corruptPath = Path.Combine(dir, "corrupt.json");
        File.WriteAllText(corruptPath, "not json");
        T.Equal("Dark", new SettingsStore(corruptPath).Current.Theme, "corrupt settings -> defaults");
        T.Equal("Dark", new SettingsStore(Path.Combine(dir, "missing.json")).Current.Theme, "missing settings -> defaults");

        // Reset.
        store.Reset();
        T.Equal("Dark", store.Load().Theme, "Reset restores defaults");
        T.Equal(ProxyMode.System, store.Load().ProxyMode, "Reset proxy mode");
        T.Assert(store.Load().AutoScrollToCurrentTrack, "Reset restores auto-scroll ON");
        T.Assert(!File.Exists(Path.Combine(dir, "missing.json")), "loading defaults does not create a file");
        return Task.CompletedTask;
    }

    public static Task TokenStoreRoundtrip()
    {
        var dir = T.Tmp("token");
        var path = Path.Combine(dir, "session.dat");
        var store = new TokenStore(path);
        const string token = "unit-test-token-9f3a7c1e";
        T.Assert(!store.HasToken, "no token initially");
        T.Assert(store.LoadToken() == null, "LoadToken null when absent");

        store.SaveToken(token);
        T.Assert(File.Exists(path), "session.dat written");
        T.Assert(store.HasToken, "HasToken true after save");
        var bytes = File.ReadAllBytes(path);
        T.Assert(!T.ContainsBytes(bytes, Encoding.UTF8.GetBytes(token)), "token NOT present in plaintext (UTF-8)");
        T.Assert(!T.ContainsBytes(bytes, Encoding.Unicode.GetBytes(token)), "token NOT present in plaintext (UTF-16)");
        T.Assert(!Encoding.UTF8.GetString(bytes).Contains(token, StringComparison.Ordinal), "token not readable in file text");
        var kind = bytes[4];
        T.Assert(kind is 1 or 2, "token file has DPAPI(1) or AES-GCM(2) marker, got " + kind);
        T.Info("token store protection: " + (kind == 1 ? "Windows DPAPI (CurrentUser)" : "AES-256-GCM fallback"));
        T.Equal(token, store.LoadToken(), "token decrypts roundtrip");
        T.Equal(0, Directory.GetFiles(dir, "*.tmp-*").Length, "no atomic temp files left");

        var store2 = new TokenStore(path);
        T.Equal(token, store2.LoadToken(), "second instance decrypts token");

        // Tamper detection: flipping a payload byte must fail closed to null (no exception, no garbage token).
        store.SaveToken(token);
        var tampered = File.ReadAllBytes(path);
        tampered[^1] ^= 0x5A;
        File.WriteAllBytes(path, tampered);
        T.Assert(store.LoadToken() == null, "tampered token file rejected");

        // Garbage / missing file.
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes("garbage-data"));
        T.Assert(store.LoadToken() == null, "garbage token file rejected");
        File.Delete(path);
        T.Assert(store.LoadToken() == null, "deleted token file -> null");

        // Clear and empty-save semantics.
        store.SaveToken(token);
        T.Equal(token, store.LoadToken(), "re-save works");
        store.Clear();
        T.Assert(!File.Exists(path), "Clear deletes session.dat");
        T.Assert(store.LoadToken() == null, "LoadToken after Clear -> null");
        store.SaveToken(token);
        store.SaveToken("   ");
        T.Assert(!File.Exists(path), "blank token clears store");
        return Task.CompletedTask;
    }
}
