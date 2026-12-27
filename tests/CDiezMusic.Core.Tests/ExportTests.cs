using CDiezMusic.Core;

namespace CDiezMusic.Core.Tests;

/// <summary>Offline coverage for local music export naming and collision-safe copying.</summary>
internal static class ExportTests
{
    public static Task NamingAndCopy()
    {
        // Invalid Windows characters, path separators and traversal are stripped from file names.
        var track = new Track
        {
            Id = "1",
            Title = "A/B: <C>? \"D\" | E* …",
            Artists = { new Artist { Id = "7", Name = "AC/DC: ..\\evil" } },
        };
        var name = ExportNaming.BuildFileName(track, ".mp3");
        T.Assert(name.EndsWith(".mp3", StringComparison.Ordinal), "extension kept");
        T.Assert(!name.Contains('/') && !name.Contains('\\') && !name.Contains(':') && !name.Contains("..", StringComparison.Ordinal), "no invalid path characters in exported name");
        T.Assert(name.StartsWith("AC DC", StringComparison.Ordinal) && name.Contains(" - ", StringComparison.Ordinal), "artist-title naming with sanitized artist");
        T.Equal(".mp3", ExportNaming.NormalizeExtension("exe"), "unknown extension falls back to .mp3");
        T.Equal(".flac", ExportNaming.NormalizeExtension(".FLAC"), "known extension normalized");
        T.Equal("Unknown artist - Unknown track.mp3", ExportNaming.BuildFileName(new Track { Id = "2" }, ".mp3"), "fallback name");
        T.Equal("Unknown artist - Unknown track.mp3", ExportNaming.BuildFileName(new Track { Id = "3", Title = "   " }, ".exe"), "fallback for empty title/invalid ext");

        // Copy keeps bytes, never overwrites and appends " (2)", " (3)" on collisions.
        var dir = T.Tmp("export-copy");
        var src = Path.Combine(dir, "source.mp3");
        var bytes = Enumerable.Range(0, 5000).Select(i => (byte)(i % 251)).ToArray();
        File.WriteAllBytes(src, bytes);
        var outDir = Path.Combine(dir, "out");
        var first = ExportNaming.CopyToUniqueFile(src, outDir, "Artist - Title.mp3");
        T.Equal("Artist - Title.mp3", Path.GetFileName(first), "first export keeps clean name");
        T.Assert(File.ReadAllBytes(first).SequenceEqual(bytes), "exported bytes are unchanged");
        var second = ExportNaming.CopyToUniqueFile(src, outDir, "Artist - Title.mp3");
        T.Equal("Artist - Title (2).mp3", Path.GetFileName(second), "second export gets (2)");
        T.Assert(File.ReadAllBytes(first).SequenceEqual(bytes), "first exported file untouched after another export");
        var third = ExportNaming.CopyToUniqueFile(src, outDir, "Artist - Title.mp3");
        T.Equal("Artist - Title (3).mp3", Path.GetFileName(third), "third export gets (3)");
        T.Equal(3, Directory.GetFiles(outDir, "*.mp3").Length, "three distinct exported files");

        // Unsafe characters in a caller-supplied name are also neutralized.
        var safe = ExportNaming.CopyToUniqueFile(src, outDir, "..\\..\\escape.mp3");
        T.Equal(outDir, Path.GetDirectoryName(safe), "copy stays in chosen directory");
        T.Assert(!Path.GetFileName(safe).Contains("..", StringComparison.Ordinal), "supplied name sanitized");
        return Task.CompletedTask;
    }
}
