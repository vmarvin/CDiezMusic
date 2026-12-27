using System.Text;

namespace CDiezMusic.Core;

/// <summary>Result of exporting one track's available audio bytes to a user-chosen folder.</summary>
public sealed class TrackExportResult
{
    public string FilePath { get; init; } = "";
    /// <summary>True when only the ~30 s preview was available (anonymous / no full stream).</summary>
    public bool Preview { get; init; }
}

/// <summary>
/// Pure helpers for local music export: safe "Artist - Title.ext" file names, collision-free names
/// and a copy that never overwrites an existing file. Audio bytes are exported unchanged.
/// </summary>
public static class ExportNaming
{
    private const int MaxBaseNameLength = 120;
    private static readonly char[] Invalid = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".m4a", ".flac", ".mp4", ".ogg", ".wav" };

    public static string SanitizeComponent(string? value, int maxLength = 100)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var sb = new StringBuilder();
        var lastSpace = false;
        foreach (var raw in value.Trim())
        {
            var c = raw;
            if (char.IsControl(c) || Array.IndexOf(Invalid, c) >= 0) c = ' ';
            if (char.IsWhiteSpace(c))
            {
                if (!lastSpace && sb.Length > 0) sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(c);
                lastSpace = false;
            }
        }
        var result = sb.ToString().Trim();
        while (result.Contains("..", StringComparison.Ordinal)) result = result.Replace("..", ".", StringComparison.Ordinal);
        result = result.Trim().TrimEnd('.');
        if (result.Length > maxLength) result = result[..maxLength].TrimEnd().TrimEnd('.');
        return result;
    }

    public static string NormalizeExtension(string? extension)
    {
        var ext = (extension ?? "").Trim().ToLowerInvariant();
        if (!ext.StartsWith('.')) ext = "." + ext;
        return AllowedExtensions.Contains(ext) ? ext : ".mp3";
    }

    /// <summary>Build a Windows-safe file name: "Artist - Title.ext" with fallbacks and length limit.</summary>
    public static string BuildFileName(Track track, string? extension)
    {
        var ext = NormalizeExtension(extension);
        var artist = SanitizeComponent(track.ArtistsText, 70);
        var title = SanitizeComponent(track.TitleWithVersion, 100);
        if (string.IsNullOrWhiteSpace(artist)) artist = "Unknown artist";
        if (string.IsNullOrWhiteSpace(title)) title = "Unknown track";
        var name = artist + " - " + title;
        name = SanitizeComponent(name, MaxBaseNameLength);
        if (string.IsNullOrWhiteSpace(name)) name = "Unknown artist - Unknown track";
        return name + ext;
    }

    /// <summary>
    /// Copy <paramref name="sourcePath"/> into <paramref name="directory"/> without overwriting an
    /// existing file: collisions become "Name (2).ext", "Name (3).ext", … Returns the final path.
    /// </summary>
    public static string CopyToUniqueFile(string sourcePath, string directory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("Source path is required.", nameof(sourcePath));
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Destination folder is required.", nameof(directory));
        if (string.IsNullOrWhiteSpace(fileName)) fileName = "track.mp3";
        var safeName = SanitizeComponent(Path.GetFileNameWithoutExtension(fileName), MaxBaseNameLength);
        var ext = NormalizeExtension(Path.GetExtension(fileName));
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "track";
        fileName = safeName + ext;
        Directory.CreateDirectory(directory);
        for (var i = 1; i < 10000; i++)
        {
            var candidateName = i == 1 ? fileName : $"{safeName} ({i}){ext}";
            var candidate = Path.Combine(directory, candidateName);
            try
            {
                using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var destination = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                source.CopyTo(destination);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Name already taken (including by another export) — try the next suffix.
            }
        }
        throw new IOException("Could not find a free file name for the export.");
    }
}
