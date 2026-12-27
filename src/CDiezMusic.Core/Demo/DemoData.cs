using System.Reflection;
using System.Text;
using System.Text.Json;

namespace CDiezMusic.Core;

/// <summary>
/// Offline demo dataset built from sanitized full live responses bundled as embedded
/// resources (feed, chart, chart albums, search, non-music catalogue, one album, one artist,
/// one playlist). No network, token or account is needed. There is no bundled audio:
/// <see cref="Stream"/> is null and <see cref="HasAudio"/> is false.
/// </summary>
public static class DemoData
{
    public const bool IsDemo = true;
    public const bool HasAudio = false;

    private static readonly Lazy<HomeData> LazyHome = new(BuildHome, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<SearchResult> LazySearch = new(BuildSearch, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<AlbumDetail> LazyAlbum = new(BuildAlbum, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<ArtistDetail> LazyArtist = new(BuildArtist, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<PlaylistDetail> LazyPlaylist = new(BuildPlaylist, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<PodcastsData> LazyPodcasts = new(BuildPodcasts, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<AccountStatus> LazyAccount = new(BuildAccount, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Home built from the bundled feed + chart + chart albums.</summary>
    public static HomeData Home => LazyHome.Value;
    /// <summary>Bundled search-all response; the displayed <see cref="SearchResult.Text"/> becomes <paramref name="text"/> when supplied.</summary>
    public static SearchResult Search(string? text = null)
    {
        var result = LazySearch.Value;
        return string.IsNullOrWhiteSpace(text) ? result : result.WithText(text);
    }
    /// <summary>Curated demo album (full album with volumes/tracks). The id argument is accepted for call-site symmetry; the curated item is returned.</summary>
    public static AlbumDetail Album(string? id = null) => LazyAlbum.Value;
    /// <summary>Curated demo artist (brief info + popular tracks exposed as Tracks).</summary>
    public static ArtistDetail Artist(string? id = null) => LazyArtist.Value;
    /// <summary>Curated demo playlist (public playlist with full tracks).</summary>
    public static PlaylistDetail Playlist(string? id = null) => LazyPlaylist.Value;
    /// <summary>Bundled non-music catalogue (podcasts &amp; books).</summary>
    public static PodcastsData Podcasts => LazyPodcasts.Value;
    /// <summary>Anonymous account shape for demo mode (not authenticated).</summary>
    public static AccountStatus Account => LazyAccount.Value;
    /// <summary>No demo audio is bundled (do not ship copyrighted audio); always null.</summary>
    public static StreamInfo? Stream => null;
    /// <summary>Ids/titles of the curated entities, useful for demo banners.</summary>
    public static string Banner => "Demo data — bundled offline samples";

    private static string Read(string name)
    {
        var asm = typeof(DemoData).Assembly;
        var resource = "CDiezMusic.Core.Demo." + name;
        using var stream = asm.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Missing embedded demo resource: " + resource);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static T ParseResult<T>(string json) where T : class
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var element = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("result", out var result) ? result : root;
        return element.Deserialize<T>(YandexJson.Options)
               ?? throw new InvalidOperationException("Demo asset could not be parsed as " + typeof(T).Name);
    }

    private static HomeData BuildHome()
    {
        var feed = ParseResult<FeedResult>(Read("feed.json"));
        var chart = ParseResult<Chart>(Read("chart.json"));
        var albums = ParseResult<ChartAlbums>(Read("chart_albums.json"));
        return HomeData.Create(feed, chart, albums, new[] { "offline-demo" });
    }

    private static SearchResult BuildSearch() => ParseResult<SearchResult>(Read("search_all.json"));

    private static AlbumDetail BuildAlbum() => ParseResult<AlbumDetail>(Read("album.json"));

    private static ArtistDetail BuildArtist()
    {
        var detail = ParseResult<ArtistDetail>(Read("artist.json"));
        if (detail.Tracks == null || detail.Tracks.Count == 0)
        {
            detail.Tracks = detail.PopularTracks ?? new List<Track>();
            detail.TracksPager = new Pager { Page = 0, PerPage = detail.Tracks.Count, Total = detail.Tracks.Count };
        }
        return detail;
    }

    private static PlaylistDetail BuildPlaylist() => ParseResult<PlaylistDetail>(Read("playlist.json"));

    private static PodcastsData BuildPodcasts() => ParseResult<PodcastsData>(Read("nonmusic.json"));

    private static AccountStatus BuildAccount() => new()
    {
        Account = new Account
        {
            Now = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
            Region = 225,
            RegionCode = "ru",
            ServiceAvailable = true,
        },
        Permissions = new Permissions
        {
            Values = new List<string> { "landing-play", "feed-play", "mix-play" },
            Default = new List<string> { "landing-play", "feed-play", "mix-play" },
        },
    };
}
