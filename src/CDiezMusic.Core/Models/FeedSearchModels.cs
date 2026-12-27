using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

// ---------------------------------------------------------------------------
// Feed
// ---------------------------------------------------------------------------

/// <summary>Heterogeneous feed event: tracks/albums/playlists/notification/promotion/...</summary>
public sealed class FeedEvent
{
    public string? Id { get; set; }
    public string? Type { get; set; }
    public string? TypeForFrom { get; set; }
    public string Title { get; set; } = "";
    public string? Genre { get; set; }
    public bool? RadioIsAvailable { get; set; }
    public string? Message { get; set; }
    public List<Track> Tracks { get; set; } = new();
    public List<Album> Albums { get; set; } = new();
    public List<Playlist> Playlists { get; set; } = new();
    public List<Artist> Artists { get; set; } = new();
    public JsonElement? Promo { get; set; }
    public JsonElement? Extra { get; set; }
}

/// <summary>Feed track entry used by <c>tracksToPlayWithAds</c>: <c>{type:"track", track}</c>.</summary>
public sealed class FeedTrackWrapper
{
    public string? Type { get; set; }
    public Track? Track { get; set; }
    public JsonElement? Extra { get; set; }
}

public sealed class Headline
{
    public string? Type { get; set; }
    public string? Id { get; set; }
    public string? Message { get; set; }
    public string? Title { get; set; }
    public string? Color { get; set; }
}

public sealed class FeedDay
{
    public string? Day { get; set; }
    public List<FeedEvent> Events { get; set; } = new();
    public List<Track> TracksToPlay { get; set; } = new();
    public List<FeedTrackWrapper> TracksToPlayWithAds { get; set; } = new();
}

/// <summary>
/// Entry of the authenticated feed's <c>generatedPlaylists</c> array:
/// <c>{type:"recentTracks", ready:true, notify:…, data:{…playlist…}}</c>.
/// The wrapper's <c>data</c> is a Playlist whose <c>tracks</c> are id refs; opening it
/// fetches the full playlist via <c>/playlist/{playlistUuid}</c>.
/// </summary>
public sealed class GeneratedPlaylistEntry
{
    public string? Type { get; set; }
    public bool? Ready { get; set; }
    public JsonElement? Notify { get; set; }
    public Playlist? Data { get; set; }
    [JsonIgnore] public Playlist? Playlist => Data;
}

/// <summary>Result of <c>GET /feed</c>.</summary>
public sealed class FeedResult
{
    public bool? CanGetMoreEvents { get; set; }
    public bool? IsWizardPassed { get; set; }
    public JsonElement? Pumpkin { get; set; }
    public List<GeneratedPlaylistEntry> GeneratedPlaylists { get; set; } = new();
    public List<Headline> Headlines { get; set; } = new();
    public string? Today { get; set; }
    public List<FeedDay> Days { get; set; } = new();

    /// <summary>All full tracks carried by the feed's days (tracksToPlay), de-duplicated by id.</summary>
    [JsonIgnore]
    public List<Track> TracksToPlay
    {
        get
        {
            var seen = new HashSet<string>();
            var list = new List<Track>();
            if (Days == null) return list;
            foreach (var d in Days)
            {
                if (d?.TracksToPlay == null) continue;
                foreach (var t in d.TracksToPlay)
                    if (t != null && seen.Add(t.Id)) list.Add(t);
            }
            return list;
        }
    }
}

// ---------------------------------------------------------------------------
// Search
// ---------------------------------------------------------------------------

public sealed class SearchBlock<T>
{
    public long? Total { get; set; }
    public int? PerPage { get; set; }
    public int? Order { get; set; }
    public List<T> Results { get; set; } = new();
    [JsonIgnore] public bool IsEmpty => Results.Count == 0;
    [JsonIgnore] public int Count => Results.Count;
}

/// <summary>Best match of a search: a typed union (track/album/artist/playlist/podcast).</summary>
public sealed class SearchBest
{
    public string? Type { get; set; }
    public Track? Track { get; set; }
    public Album? Album { get; set; }
    public Artist? Artist { get; set; }
    public Playlist? Playlist { get; set; }
    public Album? Podcast { get; set; }
    /// <summary>Raw <c>result</c> JSON, always populated when the server sent one.</summary>
    public JsonElement? Raw { get; set; }

    [JsonIgnore] public string Title => Track?.Title ?? Album?.Title ?? Artist?.Name ?? Playlist?.Title ?? Podcast?.Title ?? "";
    [JsonIgnore] public bool IsEmpty => Track == null && Album == null && Artist == null && Playlist == null && Podcast == null;
}

/// <summary>Result of <c>GET /search</c> for any <c>type</c> (all/track/album/artist/playlist/podcast).</summary>
public sealed class SearchResult
{
    public string Text { get; set; } = "";
    public bool? MisspellCorrected { get; set; }
    public bool? Nocorrect { get; set; }
    public string? SearchRequestId { get; set; }
    public string? Type { get; set; }
    public int? Page { get; set; }
    public int? PerPage { get; set; }
    public SearchBest? Best { get; set; }
    public SearchBlock<Track>? Tracks { get; set; }
    public SearchBlock<Album>? Albums { get; set; }
    public SearchBlock<Artist>? Artists { get; set; }
    public SearchBlock<Playlist>? Playlists { get; set; }
    public SearchBlock<Album>? Podcasts { get; set; }
    [JsonPropertyName("podcast_episodes")]
    public SearchBlock<Track>? PodcastEpisodes { get; set; }

    [JsonIgnore] public Track? BestTrack => Best?.Track;
    [JsonIgnore] public bool IsEmpty =>
        (Tracks?.IsEmpty ?? true) && (Albums?.IsEmpty ?? true) && (Artists?.IsEmpty ?? true) &&
        (Playlists?.IsEmpty ?? true) && (Podcasts?.IsEmpty ?? true) && (PodcastEpisodes?.IsEmpty ?? true) && (Best?.IsEmpty ?? true);

    /// <summary>Shallow copy with a different displayed query text (used by demo search).</summary>
    public SearchResult WithText(string text) => new()
    {
        Text = text,
        MisspellCorrected = MisspellCorrected,
        Nocorrect = Nocorrect,
        SearchRequestId = SearchRequestId,
        Type = Type,
        Page = Page,
        PerPage = PerPage,
        Best = Best,
        Tracks = Tracks,
        Albums = Albums,
        Artists = Artists,
        Playlists = Playlists,
        Podcasts = Podcasts,
        PodcastEpisodes = PodcastEpisodes,
    };
}
