using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

/// <summary>Last-tab and last-playback persistence: roundtrip, atomic write, corrupt/invalid handling.</summary>
internal static class SessionStateTests
{
    public static Task StateStore()
    {
        var dir = Path.Combine(T.TempRoot!, "state-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "state.json");

        var fresh = new AppStateStore(path).Load();
        T.Equal("home", fresh.LastTab, "default last tab");
        T.Assert(fresh.Playback.Queue.Count == 0 && fresh.Playback.Index == -1 && !fresh.Playback.HasQueue, "default playback is empty");

        var state = new AppState
        {
            LastTab = "playlists",
            Playback = new PlaybackSnapshot
            {
                Queue = new List<Track>
                {
                    new() { Id = "101", Title = "First track", Artists = new List<Artist> { new() { Id = "1", Name = "Artist A" } }, DurationMs = 185_000 },
                    new() { Id = "202", Title = "Second track", Artists = new List<Artist> { new() { Id = "2", Name = "Artist B" } }, DurationMs = 210_000 }
                },
                Index = 1,
                Order = new List<int> { 1, 0 },
                OrderPosition = 0,
                Shuffle = true,
                RepeatMode = "All",
                ContextTitle = "Roadtrip",
                CurrentTrackId = "202",
                PositionSeconds = 42.5,
                DurationSeconds = 210,
                SavedAt = new DateTimeOffset(2026, 12, 27, 18, 0, 0, TimeSpan.FromHours(5))
            },
            Window = new WindowPlacement
            {
                HasBounds = true,
                Left = -1200,
                Top = 48,
                Width = 1360,
                Height = 820,
                IsMaximized = true
            }
        };
        new AppStateStore(path).Save(state);
        T.Assert(File.Exists(path), "state file written atomically");
        T.Assert(!Directory.EnumerateFiles(dir, "*.tmp-*").Any(), "no temp files left after atomic write");
        T.Assert(File.ReadAllText(path).Contains("playlists"), "last tab persisted as JSON");

        var loaded = new AppStateStore(path).Load();
        T.Equal("playlists", loaded.LastTab, "last tab roundtrip");
        T.Equal(2, loaded.Playback.Queue.Count, "queue roundtrip");
        T.Equal("101", loaded.Playback.Queue[0].Id, "first queue track id");
        T.Equal("First track", loaded.Playback.Queue[0].Title, "first queue track title");
        T.Equal("Artist B", loaded.Playback.Queue[1].Artists.FirstOrDefault()?.Name, "queue track artists roundtrip");
        T.Equal(1, loaded.Playback.Index, "current queue index roundtrip");
        T.Assert(loaded.Playback.Order.SequenceEqual(new[] { 1, 0 }) && loaded.Playback.OrderPosition == 0, "shuffle order roundtrip");
        T.Assert(loaded.Playback.Shuffle && loaded.Playback.RepeatMode == "All", "shuffle/repeat roundtrip");
        T.Equal("Roadtrip", loaded.Playback.ContextTitle, "queue context roundtrip");
        T.Equal("202", loaded.Playback.CurrentTrackId, "current track id roundtrip");
        T.Assert(Math.Abs(loaded.Playback.PositionSeconds - 42.5) < 0.001, "playback position roundtrip");
        T.Assert(loaded.Playback.HasQueue, "restored snapshot is restorable");
        T.Assert(loaded.Window.HasBounds, "window bounds roundtrip");
        T.Equal(-1200d, loaded.Window.Left, "window left roundtrip (negative multi-monitor coordinate)");
        T.Equal(48d, loaded.Window.Top, "window top roundtrip");
        T.Equal(1360d, loaded.Window.Width, "window width roundtrip");
        T.Equal(820d, loaded.Window.Height, "window height roundtrip");
        T.Assert(loaded.Window.IsMaximized, "window maximized flag roundtrip");

        // Corrupt file: graceful defaults; a later save must recover.
        File.WriteAllText(path, "{ definitely not json");
        var corrupt = new AppStateStore(path).Load();
        T.Equal("home", corrupt.LastTab, "corrupt state falls back to home");
        T.Assert(corrupt.Playback.Queue.Count == 0 && !corrupt.Playback.HasQueue, "corrupt state falls back to empty playback");
        new AppStateStore(path).Save(new AppState { LastTab = "stations" });
        T.Equal("stations", new AppStateStore(path).Load().LastTab, "save after corrupt state recovers");

        // Normalize invalid snapshot: bad index/order/repeat/numbers fall back safely.
        var invalid = new AppState
        {
            LastTab = "  ",
            Playback = new PlaybackSnapshot
            {
                Queue = new List<Track> { new() { Id = "10" }, new() { Id = "20" } },
                Index = 9,
                Order = new List<int> { 0, 0, 7 },
                OrderPosition = 9,
                RepeatMode = "Bogus",
                PositionSeconds = double.NaN,
                DurationSeconds = double.PositiveInfinity
            }
        };
        invalid.Normalize();
        T.Equal("home", invalid.LastTab, "blank last tab normalizes to home");
        T.Equal("Off", invalid.Playback.RepeatMode, "invalid repeat mode normalizes to Off");
        T.Equal(-1, invalid.Playback.Index, "out-of-range index is rejected");
        T.Assert(!invalid.Playback.HasQueue, "invalid index means no restore");
        T.Assert(invalid.Playback.PositionSeconds == 0 && invalid.Playback.DurationSeconds == 0, "NaN/infinity times normalized");
        T.Equal(0, invalid.Playback.Order.Count, "order cleared when queue is invalid");

        // Valid queue with broken order: identity order fallback, position clamped.
        var brokenOrder = new AppState
        {
            LastTab = "tracks",
            Playback = new PlaybackSnapshot
            {
                Queue = new List<Track> { new() { Id = "10" }, new() { Id = "20" } },
                Index = 1,
                Order = new List<int> { 1, 1, 5 },
                OrderPosition = 7,
                Shuffle = true,
                RepeatMode = "One",
                PositionSeconds = 999,
                DurationSeconds = 100
            }
        };
        brokenOrder.Normalize();
        T.Assert(brokenOrder.Playback.Order.SequenceEqual(new[] { 0, 1 }), "broken order falls back to identity order");
        T.Equal(1, brokenOrder.Playback.OrderPosition, "order position recalculated");
        T.Equal("20", brokenOrder.Playback.CurrentTrackId, "current track id derived from queue");
        T.Assert(brokenOrder.Playback.PositionSeconds <= brokenOrder.Playback.DurationSeconds, "position clamped to duration");

        // Invalid window geometry is discarded and must not keep a maximized flag.
        var badWindow = new AppState
        {
            Window = new WindowPlacement { HasBounds = true, Left = double.NaN, Top = 0, Width = 1200, Height = 800, IsMaximized = true }
        };
        badWindow.Normalize();
        T.Assert(!badWindow.Window.HasBounds, "NaN window position is discarded");
        T.Assert(!badWindow.Window.IsMaximized, "discarded window geometry also clears maximized");
        var zeroWindow = new WindowPlacement { HasBounds = true, Left = 10, Top = 10, Width = 0, Height = 700, IsMaximized = true };
        zeroWindow.Normalize();
        T.Assert(!zeroWindow.HasBounds && !zeroWindow.IsMaximized, "zero window width is discarded");
        var defaultWindow = new WindowPlacement();
        T.Assert(!defaultWindow.HasBounds && !defaultWindow.IsMaximized, "default window placement asks for no restore");

        var store = new AppStateStore(path);
        store.Reset();
        T.Assert(!File.Exists(path), "Reset deletes state.json");
        T.Equal("home", store.Current.LastTab, "Reset restores in-memory defaults");
        return Task.CompletedTask;
    }

    /// <summary>Rebrand migration: old YandexMusicWpf data is copied once into CDiezMusic; logs are skipped and nothing is overwritten.</summary>
    public static Task LegacyMigration()
    {
        var root = Path.Combine(T.TempRoot!, "legacy-migration-" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "CDiez");
        var target = Path.Combine(root, "CDiezMusic");
        Directory.CreateDirectory(Path.Combine(legacy, "cache", "audio"));
        Directory.CreateDirectory(Path.Combine(legacy, "logs"));
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"Theme\":\"Light\"}");
        File.WriteAllText(Path.Combine(legacy, "library.json"), "{\"LikedTracks\":[]}");
        File.WriteAllBytes(Path.Combine(legacy, "session.dat"), new byte[] { 1, 2, 3, 4 });
        File.WriteAllText(Path.Combine(legacy, "state.json"), "{\"LastTab\":\"tracks\"}");
        File.WriteAllBytes(Path.Combine(legacy, "cache", "audio", "track.mp3"), new byte[] { 9, 8, 7, 6 });
        File.WriteAllText(Path.Combine(legacy, "logs", "error.log"), "old error");

        var migrated = AppPaths.MigrateLegacyDataIfNeeded(legacy, target);
        T.Assert(migrated, "one-time migration ran for an empty target");
        T.Equal("{\"Theme\":\"Light\"}", File.ReadAllText(Path.Combine(target, "settings.json")), "settings copied");
        T.Equal("{\"LikedTracks\":[]}", File.ReadAllText(Path.Combine(target, "library.json")), "library copied");
        T.Assert(File.ReadAllBytes(Path.Combine(target, "session.dat")).SequenceEqual(new byte[] { 1, 2, 3, 4 }), "encrypted session bytes copied unchanged");
        T.Equal("{\"LastTab\":\"tracks\"}", File.ReadAllText(Path.Combine(target, "state.json")), "state copied");
        T.Assert(File.Exists(Path.Combine(target, "cache", "audio", "track.mp3")), "audio cache copied");
        T.Assert(!File.Exists(Path.Combine(target, "logs", "error.log")), "legacy error log not copied");
        T.Assert(File.Exists(Path.Combine(legacy, "settings.json")), "legacy directory left untouched");

        T.Assert(!AppPaths.MigrateLegacyDataIfNeeded(legacy, target), "migration is skipped when target already has data");
        File.WriteAllText(Path.Combine(target, "settings.json"), "new");
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "legacy2");
        T.Assert(!AppPaths.MigrateLegacyDataIfNeeded(legacy, target), "existing target is never overwritten");
        T.Equal("new", File.ReadAllText(Path.Combine(target, "settings.json")), "existing settings kept after second run");
        T.Assert(AppPaths.FolderName == "CDiezMusic" && AppPaths.PreviousFolderName == "CDiez" && AppPaths.LegacyFolderName == "YandexMusicWpf", "current, previous and legacy folder names are explicit");

        // Fallback: a user upgrading directly from the pre-rebrand build (no CDiez folder) still migrates.
        var oldLegacy = Path.Combine(root, "YandexMusicWpf");
        var oldTarget = Path.Combine(root, "CDiezMusic-from-legacy");
        Directory.CreateDirectory(oldLegacy);
        File.WriteAllText(Path.Combine(oldLegacy, "settings.json"), "{\"Theme\":\"Dark\"}");
        File.WriteAllText(Path.Combine(oldLegacy, "library.json"), "{\"LikedTracks\":[]}");
        File.WriteAllBytes(Path.Combine(oldLegacy, "session.dat"), new byte[] { 5, 6, 7 });
        var migratedOld = AppPaths.MigrateLegacyDataIfNeeded(oldLegacy, oldTarget);
        T.Assert(migratedOld, "legacy YandexMusicWpf source still migrates");
        T.Equal("{\"Theme\":\"Dark\"}", File.ReadAllText(Path.Combine(oldTarget, "settings.json")), "old-legacy settings copied");
        T.Assert(File.ReadAllBytes(Path.Combine(oldTarget, "session.dat")).SequenceEqual(new byte[] { 5, 6, 7 }), "old-legacy session copied unchanged");
        return Task.CompletedTask;
    }
}
