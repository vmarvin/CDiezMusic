using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

/// <summary>Offline downloads index: roundtrip, dedupe, removal, missing files and corrupt index.</summary>
internal static class OfflineStoreTests
{
    public static Task Roundtrip()
    {
        var dir = T.Tmp("offline-store");
        var store = new OfflineStore(dir);
        T.Equal(0, store.Count, "new store is empty");
        var track = new Track { Id = "92314502", Title = "Parallax" };
        var audio = Path.Combine(dir, "track-92314502.mp3");
        File.WriteAllBytes(audio, Enumerable.Repeat((byte)7, 5000).ToArray());
        var entry = store.Add(track, "../../track-92314502.mp3", 5000);
        T.Equal("track-92314502.mp3", entry.FileName, "unsafe index file name reduced to basename");
        T.Assert(store.Contains("92314502"), "entry present");
        T.Equal(1, store.Count, "one offline entry");
        T.Equal(5000L, store.TotalSizeBytes, "total size");
        T.Assert(File.Exists(store.IndexPath), "index persisted");

        var reloaded = new OfflineStore(dir);
        T.Equal(1, reloaded.Count, "index reloaded");
        T.Equal("Parallax", reloaded.Entries[0].Track.Title, "track metadata roundtrip");
        T.Equal(audio, reloaded.FullPath(reloaded.Entries[0]), "entry resolves to offline file");
        reloaded.Add(track, "track-92314502.mp3", 5000);
        T.Equal(1, reloaded.Count, "re-adding same track deduplicates");
        T.Assert(reloaded.Remove("92314502"), "remove reports true");
        T.Equal(0, new OfflineStore(dir).Count, "removal persisted");

        // Missing audio is not offered for offline playback; corrupt index becomes an empty store.
        File.WriteAllBytes(Path.Combine(dir, "ghost.mp3"), new byte[] { 1, 2, 3 });
        var ghostStore = new OfflineStore(dir);
        ghostStore.Add(new Track { Id = "ghost", Title = "Ghost" }, "ghost.mp3", 3);
        File.Delete(Path.Combine(dir, "ghost.mp3"));
        T.Equal(0, new OfflineStore(dir).Count, "missing file hidden from offline list");
        File.WriteAllText(new OfflineStore(dir).IndexPath, "{not json");
        var recovered = new OfflineStore(dir);
        T.Equal(0, recovered.Count, "corrupt index yields empty offline store");
        return Task.CompletedTask;
    }
}
