using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>Avatar/cover image template as delivered by the API (<c>{uri,color}</c>).</summary>
public sealed class Cover
{
    public string? Uri { get; set; }
    public string? Color { get; set; }
}

/// <summary>Small paging object used by albums, artist tracks, playlists and search.</summary>
public sealed class Pager
{
    public int? Page { get; set; }
    public int? PerPage { get; set; }
    public long? Total { get; set; }
}

/// <summary>Playlist/owner reference.</summary>
public sealed class Owner
{
    public string Uid { get; set; } = "";
    public string? Login { get; set; }
    public string? Name { get; set; }
    public string? Sex { get; set; }
    public bool? Verified { get; set; }
}

/// <summary>Generic major/label-ish object: <c>{id,name}</c>.</summary>
public sealed class NamedRef
{
    public string? Id { get; set; }
    public string? Name { get; set; }
}

/// <summary>Lyrics availability flags from a track (<c>lyricsInfo</c>).</summary>
public sealed class LyricsInfo
{
    public bool? HasAvailableSyncLyrics { get; set; }
    public bool? HasAvailableTextLyrics { get; set; }
}

/// <summary>
/// Cover URL helper. Builds <c>https://{coverUri with %% replaced by {size}x{size}}</c>,
/// falling back to <c>ogImage</c> / <c>cover.uri</c>. Returns null when nothing is known.
/// The privacy handler still enforces the image-host allowlist when downloading.
/// </summary>
public static class ImageUrl
{
    public const int DefaultSize = 400;

    public static string? Resolve(string? coverUri, string? ogImage = null, int size = DefaultSize)
    {
        var url = BuildOne(coverUri, size) ?? BuildOne(ogImage, size);
        return url;
    }

    private static string? BuildOne(string? template, int size)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var t = template.Trim();
        if (size <= 0) size = DefaultSize;
        t = t.Replace("%%", size + "x" + size);
        // Some API variants use {size} placeholders instead of %%.
        t = t.Replace("{size}", size + "x" + size);
        if (t.StartsWith("//", StringComparison.Ordinal)) return "https:" + t;
        if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return t;
        return "https://" + t.TrimStart('/');
    }
}

/// <summary>Artist object (brief form used inside tracks/albums, full form from brief-info).</summary>
public sealed class Artist
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool? Various { get; set; }
    public bool? Composer { get; set; }
    public Cover? Cover { get; set; }
    public string? OgImage { get; set; }
    public List<string> Genres { get; set; } = new();
    public bool? Available { get; set; }
    public List<string> Disclaimers { get; set; } = new();
    public long? LikesCount { get; set; }
    public Dictionary<string, long>? Counts { get; set; }
    public JsonElement? Ratings { get; set; }
    public JsonElement? Links { get; set; }
    public string? Description { get; set; }

    [JsonIgnore] public string? CoverUrl => ImageUrl.Resolve(Cover?.Uri ?? OgImage, OgImage, 400);
    [JsonIgnore] public string? CoverUrlSmall => ImageUrl.Resolve(Cover?.Uri ?? OgImage, OgImage, 200);
}

/// <summary>Track object. All optional fields are nullable / defaulted so truncated variants parse.</summary>
public sealed class Track
{
    public string Id { get; set; } = "";
    public string? RealId { get; set; }
    public string Title { get; set; } = "";
    public string? Version { get; set; }
    public NamedRef? Major { get; set; }
    public bool? Available { get; set; }
    public bool? AvailableForPremiumUsers { get; set; }
    public bool? AvailableFullWithoutPermission { get; set; }
    public List<string> AvailableForOptions { get; set; } = new();
    public List<string> Disclaimers { get; set; } = new();
    public string? StorageDir { get; set; }
    public long? DurationMs { get; set; }
    public long? FileSize { get; set; }
    public long? PreviewDurationMs { get; set; }
    public List<Artist> Artists { get; set; } = new();
    public List<Album> Albums { get; set; } = new();
    public string? CoverUri { get; set; }
    public string? OgImage { get; set; }
    public bool? LyricsAvailable { get; set; }
    public LyricsInfo? LyricsInfo { get; set; }
    public string? Type { get; set; }
    public string? TrackSource { get; set; }
    public string? TrackSharingFlag { get; set; }
    public bool? RememberPosition { get; set; }
    public List<string> Regions { get; set; } = new();

    /// <summary>Effective duration in ms (may be null on truncated objects).</summary>
    [JsonIgnore] public long? Duration => DurationMs;

    /// <summary>Artists joined for compact labels.</summary>
    [JsonIgnore] public string ArtistsText => Artists.Count == 0 ? "" : string.Join(", ", Artists.Select(a => a.Name));

    /// <summary>Title + version for display, e.g. "Song (Flume Edit)".</summary>
    [JsonIgnore] public string TitleWithVersion => string.IsNullOrWhiteSpace(Version) ? Title : Title + " (" + Version + ")";

    /// <summary>400x400 cover, falling back to the first album cover.</summary>
    [JsonIgnore] public string? CoverUrl => ImageUrl.Resolve(CoverUri, OgImage, 400) ?? Albums.FirstOrDefault()?.CoverUrl;
    public string? CoverUrlFor(int size) => ImageUrl.Resolve(CoverUri, OgImage, size) ?? Albums.FirstOrDefault()?.CoverUrlFor(size);

    /// <summary>True when the track is not obviously unavailable; null availability is treated as playable.</summary>
    [JsonIgnore] public bool IsPlayable => Available != false;
}

/// <summary>Album object. <see cref="Tracks"/> flattens the 2-D <see cref="Volumes"/>.</summary>
public class Album
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Type { get; set; }
    public string? MetaType { get; set; }
    public string? Version { get; set; }
    public int? Year { get; set; }
    public string? ReleaseDate { get; set; }
    public string? CoverUri { get; set; }
    public Cover? Cover { get; set; }
    public string? OgImage { get; set; }
    public string? Genre { get; set; }
    public string? MetaTagId { get; set; }
    public int? TrackCount { get; set; }
    public long? LikesCount { get; set; }
    public bool? Recent { get; set; }
    public bool? VeryImportant { get; set; }
    /// <summary>May be a string/bool/array in the wild; kept as tolerant text (UI can treat non-empty as a warning).</summary>
    public string? ContentWarning { get; set; }
    public List<Artist> Artists { get; set; } = new();
    /// <summary>Label names; the API mixes plain strings and {id,name} objects, both normalized to text.</summary>
    public List<string> Labels { get; set; } = new();
    public bool? Available { get; set; }
    public bool? AvailableForPremiumUsers { get; set; }
    public List<string> AvailableForOptions { get; set; } = new();
    public List<string> Disclaimers { get; set; } = new();
    public List<List<Track>> Volumes { get; set; } = new();
    public Pager? Pager { get; set; }
    public List<string> Regions { get; set; } = new();

    [JsonIgnore] public string ArtistsText => Artists.Count == 0 ? "" : string.Join(", ", Artists.Select(a => a.Name));
    [JsonIgnore] public string? CoverUrl => ImageUrl.Resolve(CoverUri ?? Cover?.Uri ?? OgImage, OgImage, 400);
    public string? CoverUrlFor(int size) => ImageUrl.Resolve(CoverUri ?? Cover?.Uri ?? OgImage, OgImage, size);

    /// <summary>All tracks flattened from <see cref="Volumes"/> (kept in disc order).</summary>
    [JsonIgnore]
    public List<Track> Tracks
    {
        get
        {
            var list = new List<Track>();
            if (Volumes == null) return list;
            foreach (var vol in Volumes)
                if (vol != null) list.AddRange(vol);
            return list;
        }
    }

    [JsonIgnore] public bool IsPlayable => Available != false;
}

/// <summary>Album page model. Inherits all album fields and adds nothing but its type identity.</summary>
public sealed class AlbumDetail : Album
{
}

/// <summary>One entry of a playlist's <c>tracks[]</c>: metadata wrapper around a full track.</summary>
public sealed class PlaylistTrackEntry
{
    public string? Id { get; set; }
    public int? OriginalIndex { get; set; }
    public string? Timestamp { get; set; }
    public Track? Track { get; set; }
    public bool? Recent { get; set; }
    public int? OriginalShuffleIndex { get; set; }
    public string? PlaylistId { get; set; }
}

/// <summary>Playlist object (public or own). <see cref="Tracks"/> exposes full tracks.</summary>
public class Playlist
{
    public Owner? Owner { get; set; }
    public string? PlaylistUuid { get; set; }
    public bool? Available { get; set; }
    public string Uid { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? DescriptionFormatted { get; set; }
    public long? Revision { get; set; }
    public string? Snapshot { get; set; }
    public int? TrackCount { get; set; }
    public string? Visibility { get; set; }
    public bool? Collective { get; set; }
    public string? Created { get; set; }
    public string? Modified { get; set; }
    public string? BackgroundColor { get; set; }
    public string? TextColor { get; set; }
    public string? Image { get; set; }
    public bool? IsBanner { get; set; }
    public bool? IsPremiere { get; set; }
    public long? DurationMs { get; set; }
    public Cover? Cover { get; set; }
    public string? OgImage { get; set; }
    public List<string> Tags { get; set; } = new();
    public long? LikesCount { get; set; }
    public Pager? Pager { get; set; }
    public bool? HasTrailer { get; set; }
    public List<JsonElement> SimilarPlaylists { get; set; } = new();

    /// <summary>Raw JSON <c>tracks</c> entries (each wraps a full track).</summary>
    [JsonPropertyName("tracks")]
    public List<PlaylistTrackEntry> TrackEntries { get; set; } = new();

    [JsonIgnore]
    public List<Track> Tracks
    {
        get
        {
            var list = new List<Track>();
            if (TrackEntries == null) return list;
            foreach (var e in TrackEntries)
                if (e.Track != null) list.Add(e.Track);
            return list;
        }
    }

    [JsonIgnore] public string OwnerName => Owner?.Name ?? Owner?.Login ?? "";
    [JsonIgnore] public string OwnerUid => Owner?.Uid ?? Uid;
    [JsonIgnore] public string Key => Uid + ":" + Kind;
    [JsonIgnore] public string? CoverUrl => ImageUrl.Resolve(Cover?.Uri ?? OgImage ?? Image, OgImage, 400) ?? ImageUrl.Resolve(Image, null, 400);
    public string? CoverUrlFor(int size) => ImageUrl.Resolve(Cover?.Uri ?? OgImage ?? Image, OgImage, size) ?? ImageUrl.Resolve(Image, null, size);
    [JsonIgnore] public bool IsPlayable => Available != false;
}

/// <summary>Playlist page model. Inherits all playlist fields and exposes <see cref="Playlist.Tracks"/>.</summary>
public sealed class PlaylistDetail : Playlist
{
}

// ---------------------------------------------------------------------------
// Chart / chart albums
// ---------------------------------------------------------------------------

public sealed class ChartMenuItem
{
    public string Title { get; set; } = "";
    public string? Url { get; set; }
    public bool? Selected { get; set; }
}

public sealed class ChartMenu
{
    public List<ChartMenuItem> Items { get; set; } = new();
}

/// <summary>Result of <c>GET /landing3/chart</c> (a chart page wrapping a 100-track playlist).</summary>
public sealed class Chart
{
    public string? Id { get; set; }
    public string? Type { get; set; }
    public string? TypeForFrom { get; set; }
    public string Title { get; set; } = "";
    public string? ChartDescription { get; set; }
    public ChartMenu? Menu { get; set; }

    /// <summary>The playlist nested under the JSON key <c>chart</c>.</summary>
    [JsonPropertyName("chart")]
    public Playlist? ChartPlaylist { get; set; }

    [JsonIgnore] public List<Track> Tracks => ChartPlaylist?.Tracks ?? new List<Track>();
    [JsonIgnore] public string? CoverUrl => ChartPlaylist?.CoverUrl;
    public string? CoverUrlFor(int size) => ChartPlaylist?.CoverUrlFor(size);
}

/// <summary>Chart position value is an object in the live API: <c>{position, progress, shift}</c>.</summary>
public sealed class ChartPositionInfo
{
    public int? Position { get; set; }
    public string? Progress { get; set; }
    public int? Shift { get; set; }
}

public sealed class ChartAlbumPosition
{
    public Album? Album { get; set; }
    public ChartPositionInfo? ChartPosition { get; set; }
    /// <summary>Numeric chart position convenience (<see cref="ChartPositionInfo.Position"/>).</summary>
    [JsonIgnore] public int? Position => ChartPosition?.Position;
}

/// <summary>Result of <c>GET /chart/albums</c>.</summary>
public sealed class ChartAlbums
{
    public string? ChartType { get; set; }
    public string? TypeForFrom { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? BackgroundImageUrl { get; set; }
    public List<ChartAlbumPosition> ChartPositions { get; set; } = new();

    [JsonIgnore]
    public List<Album> Albums
    {
        get
        {
            var list = new List<Album>();
            if (ChartPositions == null) return list;
            foreach (var p in ChartPositions)
                if (p.Album != null) list.Add(p.Album);
            return list;
        }
    }
}

// ---------------------------------------------------------------------------
// Home (feed + chart + chart albums -> display shelves)
// ---------------------------------------------------------------------------

/// <summary>One horizontal shelf on the Home screen.</summary>
public sealed class HomeShelf
{
    public string Kind { get; set; } = "tracks"; // tracks | albums | playlists | chart | chart-albums
    public string Title { get; set; } = "";
    public string? Subtitle { get; set; }
    public string? Genre { get; set; }
    public List<Track> Tracks { get; set; } = new();
    public List<Album> Albums { get; set; } = new();
    public List<Playlist> Playlists { get; set; } = new();

    [JsonIgnore] public int Count => Tracks.Count + Albums.Count + Playlists.Count;
    [JsonIgnore] public bool IsEmpty => Count == 0;
}

/// <summary>
/// Aggregated anonymous/personalized Home screen data. Built from feed + chart + chart albums;
/// any of the three may be missing (partial load).
/// </summary>
public sealed class HomeData
{
    public FeedResult? Feed { get; set; }
    public Chart? Chart { get; set; }
    public ChartAlbums? ChartAlbums { get; set; }
    public List<HomeShelf> Shelves { get; set; } = new();
    /// <summary>Personal playlists from an authenticated feed (recent tracks, rewinds, playlist of the day).</summary>
    public List<Playlist> GeneratedPlaylists { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public bool IsPartial => Warnings.Count > 0;

    [JsonIgnore] public bool IsEmpty => Shelves.Count == 0 && Feed == null && Chart == null && ChartAlbums == null;

    /// <summary>Build display shelves out of any combination of feed events / chart / chart albums.</summary>
    public static HomeData Create(FeedResult? feed, Chart? chart, ChartAlbums? chartAlbums, IEnumerable<string>? warnings = null)
    {
        var home = new HomeData { Feed = feed, Chart = chart, ChartAlbums = chartAlbums };
        if (warnings != null) home.Warnings.AddRange(warnings);

        if (feed?.GeneratedPlaylists != null)
        {
            foreach (var entry in feed.GeneratedPlaylists)
            {
                if (entry is null || entry.Ready == false || entry.Data is null) continue;
                if (string.IsNullOrWhiteSpace(entry.Data.Title)) continue;
                home.GeneratedPlaylists.Add(entry.Data);
            }
        }

        if (feed?.Days != null)
        {
            foreach (var day in feed.Days)
            {
                if (day?.Events == null) continue;
                foreach (var ev in day.Events)
                {
                    if (ev == null) continue;
                    if (ev.Tracks is { Count: > 0 })
                    {
                        home.Shelves.Add(new HomeShelf
                        {
                            Kind = "tracks",
                            Title = ev.Title ?? "",
                            Subtitle = ev.TypeForFrom,
                            Genre = ev.Genre,
                            Tracks = ev.Tracks,
                        });
                    }
                    if (ev.Albums is { Count: > 0 })
                    {
                        home.Shelves.Add(new HomeShelf
                        {
                            Kind = "albums",
                            Title = ev.Title ?? "",
                            Subtitle = ev.TypeForFrom,
                            Genre = ev.Genre,
                            Albums = ev.Albums,
                        });
                    }
                    if (ev.Playlists is { Count: > 0 })
                    {
                        home.Shelves.Add(new HomeShelf
                        {
                            Kind = "playlists",
                            Title = ev.Title ?? "",
                            Subtitle = ev.TypeForFrom,
                            Playlists = ev.Playlists,
                        });
                    }
                }
            }
        }

        if (chart != null && chart.Tracks.Count > 0)
        {
            home.Shelves.Add(new HomeShelf
            {
                Kind = "chart",
                Title = string.IsNullOrWhiteSpace(chart.Title) ? "Chart" : chart.Title,
                Subtitle = chart.ChartPlaylist?.Title,
                Tracks = chart.Tracks,
            });
        }

        if (chartAlbums != null && chartAlbums.Albums.Count > 0)
        {
            home.Shelves.Add(new HomeShelf
            {
                Kind = "chart-albums",
                Title = string.IsNullOrWhiteSpace(chartAlbums.Title) ? "Chart albums" : chartAlbums.Title,
                Subtitle = chartAlbums.Description,
                Albums = chartAlbums.Albums,
            });
        }

        return home;
    }
}
