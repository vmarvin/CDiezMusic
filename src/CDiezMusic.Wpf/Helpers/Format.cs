using System.Globalization;
using System.Text.RegularExpressions;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.Helpers;

public static class Format
{
    public static string Duration(long? ms)
    {
        if (ms is null or < 0) return "";
        var span = TimeSpan.FromMilliseconds(ms.Value);
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}";
        return $"{span.Minutes}:{span.Seconds:00}";
    }

    public static string Duration(double ms) => Duration((long?)Math.Max(0, ms));

    public static string DurationLong(long? ms)
    {
        if (ms is null or < 0) return "";
        var span = TimeSpan.FromMilliseconds(ms.Value);
        if (span.TotalHours >= 1) return $"{(int)span.TotalHours} h {span.Minutes} min";
        if (span.TotalMinutes >= 1) return $"{Math.Max(1, (int)Math.Round(span.TotalMinutes))} min";
        return $"{Math.Max(1, span.Seconds)} sec";
    }

    public static string Tracks(int? count)
    {
        if (count is null or < 0) return "";
        return count.Value == 1 ? "1 track" : $"{count.Value} tracks";
    }

    public static string Tracks(long? count)
    {
        if (count is null or < 0) return "";
        return count.Value == 1 ? "1 track" : $"{count.Value} tracks";
    }

    public static string AlbumMeta(Album album)
    {
        var parts = new List<string>();
        if (album.Year is > 0) parts.Add(album.Year.Value.ToString(CultureInfo.InvariantCulture));
        var type = album.Type switch
        {
            "single" => "Single",
            "ep" => "EP",
            "compilation" => "Compilation",
            "podcast" => "Podcast",
            "audiobook" => "Audiobook",
            _ => null
        };
        if (type is not null) parts.Add(type);
        if (album.TrackCount is > 0) parts.Add(Tracks(album.TrackCount));
        return string.Join(" · ", parts);
    }

    public static string PlaylistMeta(Playlist playlist)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(playlist.OwnerName)) parts.Add(playlist.OwnerName);
        if (playlist.TrackCount is > 0) parts.Add(Tracks(playlist.TrackCount));
        return string.Join(" · ", parts);
    }

    public static string Initials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Y";
        var parts = name.Trim().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "Y";
        if (parts.Length == 1) return char.ToUpperInvariant(parts[0][0]).ToString();
        return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[^1][0]));
    }

    public static string StripHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var decoded = System.Net.WebUtility.HtmlDecode(html);
        decoded = Regex.Replace(decoded, "<[^>]+>", " ");
        decoded = Regex.Replace(decoded, @"\s+", " ");
        return decoded.Trim();
    }

    public static string Bytes(long bytes)
    {
        var mb = bytes / (1024.0 * 1024.0);
        return mb >= 1024 ? $"{mb / 1024.0:0.0} GB" : $"{mb:0.0} MB";
    }
}
