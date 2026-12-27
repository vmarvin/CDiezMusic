using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>
/// Artist page data: <c>GET /artists/{id}/brief-info</c> plus (best-effort, optional)
/// the first page of <c>GET /artists/{id}/tracks</c>.
/// </summary>
public sealed class ArtistDetail
{
    public Artist Artist { get; set; } = new();
    /// <summary>Counts per list, e.g. {"albums":9,"popularTracks":10,...} (may be absent).</summary>
    [JsonPropertyName("list_counts")]
    public Dictionary<string, int>? ListCounts { get; set; }
    public List<Album> Albums { get; set; } = new();
    public List<Album> AlsoAlbums { get; set; } = new();
    public List<Track> PopularTracks { get; set; } = new();
    public List<Artist> SimilarArtists { get; set; } = new();
    public List<string> LastReleaseIds { get; set; } = new();
    public List<Playlist> Playlists { get; set; } = new();
    public List<JsonElement> Videos { get; set; } = new();
    public List<JsonElement> AllCovers { get; set; } = new();
    public bool? HasTrailer { get; set; }

    /// <summary>First page of the full artist track list (empty when that secondary call failed).</summary>
    public List<Track> Tracks { get; set; } = new();
    public Pager? TracksPager { get; set; }
    /// <summary>True when the secondary <c>/artists/{id}/tracks</c> call failed; brief-info still loaded.</summary>
    public bool TracksUnavailable { get; set; }
}

/// <summary>Page of <c>GET /artists/{id}/tracks</c>.</summary>
public sealed class ArtistTracksPage
{
    public Pager? Pager { get; set; }
    public List<Track> Tracks { get; set; } = new();
}

// ---------------------------------------------------------------------------
// Non-music catalogue (/non-music/catalogue)
// ---------------------------------------------------------------------------

/// <summary>One entity inside a non-music block. <see cref="Playlist"/>/<see cref="Album"/>/<see cref="Track"/> are set by type.</summary>
public sealed class PodcastEntity
{
    public string? Id { get; set; }
    public string? Type { get; set; }
    public string? Title { get; set; }
    public string? Url { get; set; }
    public Playlist? Playlist { get; set; }
    public Album? Album { get; set; }
    public Track? Track { get; set; }
    public JsonElement? Raw { get; set; }

    [JsonIgnore] public bool IsPlaylist => Playlist != null;
    [JsonIgnore] public bool IsAlbum => Album != null;
    [JsonIgnore] public bool IsTrack => Track != null;
    [JsonIgnore] public string DisplayTitle => Title ?? Playlist?.Title ?? Album?.Title ?? Track?.Title ?? "";
}

public sealed class PodcastBlock
{
    public string? Id { get; set; }
    public string? Type { get; set; }
    public string? TypeForFrom { get; set; }
    public string? Title { get; set; }
    public List<PodcastEntity> Entities { get; set; } = new();

    [JsonIgnore] public List<Playlist> Playlists => Entities.Where(e => e.Playlist != null).Select(e => e.Playlist!).ToList();
    [JsonIgnore] public List<Album> Albums => Entities.Where(e => e.Album != null).Select(e => e.Album!).ToList();
    [JsonIgnore] public List<Track> Tracks => Entities.Where(e => e.Track != null).Select(e => e.Track!).ToList();
}

/// <summary>Display shelf derived from a non-music block.</summary>
public sealed class PodcastShelf
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "podcasts"; // playlists | albums | tracks | mixed
    public List<Playlist> Playlists { get; set; } = new();
    public List<Album> Albums { get; set; } = new();
    public List<Track> Tracks { get; set; } = new();
    [JsonIgnore] public int Count => Playlists.Count + Albums.Count + Tracks.Count;
    [JsonIgnore] public bool IsEmpty => Count == 0;
}

/// <summary>Result of <c>GET /non-music/catalogue</c> (Podcasts &amp; books).</summary>
public sealed class PodcastsData
{
    public string Title { get; set; } = "";
    public List<PodcastBlock> Blocks { get; set; } = new();

    /// <summary>Blocks projected into bindable shelves (empty/entity-less blocks are omitted).</summary>
    [JsonIgnore]
    public List<PodcastShelf> Shelves
    {
        get
        {
            var shelves = new List<PodcastShelf>();
            foreach (var b in Blocks)
            {
                if (b == null) continue;
                var pls = b.Playlists;
                var als = b.Albums;
                var trs = b.Tracks;
                if (pls.Count == 0 && als.Count == 0 && trs.Count == 0) continue;
                var kind = pls.Count > 0 && als.Count > 0 ? "mixed" : pls.Count > 0 ? "playlists" : als.Count > 0 ? "albums" : "tracks";
                shelves.Add(new PodcastShelf
                {
                    Id = b.Id ?? b.Type ?? "",
                    Title = b.Title ?? HumanizeBlock(b),
                    Kind = kind,
                    Playlists = pls,
                    Albums = als,
                    Tracks = trs,
                });
            }
            return shelves;
        }
    }

    private static string HumanizeBlock(PodcastBlock b)
    {
        var raw = b.Title ?? b.Type ?? b.Id ?? "Podcasts";
        return raw.Replace('_', ' ');
    }
}

// ---------------------------------------------------------------------------
// Stream info (signed URL; never log/persist)
// ---------------------------------------------------------------------------

/// <summary>
/// Resolved playable stream. <see cref="Url"/> is a short-lived signed media URL:
/// do NOT log, persist or display it. <see cref="ToString"/> intentionally omits it.
/// </summary>
public sealed class StreamInfo
{
    public string TrackId { get; set; } = "";
    /// <summary>Short-lived signed direct media URL. Never log or persist.</summary>
    public string Url { get; set; } = "";
    /// <summary>Alias for <see cref="Url"/> for callers that prefer an explicit name.</summary>
    [JsonIgnore] public string DirectUrl => Url;
    public bool Preview { get; set; }
    /// <summary>Effective playable duration: preview length when <see cref="Preview"/>, otherwise the full track length.</summary>
    public long? DurationMs { get; set; }
    public long? TrackDurationMs { get; set; }
    public long? PreviewDurationMs { get; set; }
    public string? Codec { get; set; }
    public int? BitrateKbps { get; set; }
    public bool? Gain { get; set; }
    public DateTimeOffset ResolvedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore] public bool IsPreview => Preview;
    [JsonIgnore] public bool IsFull => !Preview;

    /// <summary>Redacted representation; never includes the signed URL.</summary>
    public override string ToString() =>
        $"StreamInfo {{ TrackId = {TrackId}, Preview = {Preview}, DurationMs = {DurationMs}, Codec = {Codec}, BitrateKbps = {BitrateKbps}, Url = [redacted] }}";
}

/// <summary>One entry of <c>GET /tracks/{id}/download-info</c>.</summary>
public sealed class DownloadInfoItem
{
    public string? Codec { get; set; }
    public bool? Gain { get; set; }
    public bool? Preview { get; set; }
    public string? DownloadInfoUrl { get; set; }
    public bool? Direct { get; set; }
    public int? BitrateInKbps { get; set; }
}

/// <summary>Result of <c>GET /account/status</c>.</summary>
public sealed class AccountStatus
{
    public Account Account { get; set; } = new();
    public Permissions? Permissions { get; set; }
    public string? Advertisement { get; set; }
    public JsonElement? Subscription { get; set; }
    public JsonElement? Plus { get; set; }

    [JsonIgnore] public bool IsAuthenticated => !string.IsNullOrWhiteSpace(Account.Uid);
    [JsonIgnore] public string? Uid => Account.Uid;
    [JsonIgnore] public string? Login => Account.Login;
    [JsonIgnore] public string? DisplayName => Account.DisplayName ?? Account.FullName ?? Account.Login;
    [JsonIgnore] public bool HasPlus => HasFlag(Subscription, "hasPlus") || HasFlag(Plus, "hasPlus") || HasFlag(Plus, "enabled");
    [JsonIgnore] public bool HasMusicSubscription => HasFlag(Subscription, "hasMusicSubscription") || HasFlag(Subscription, "hasPlus");

    private static bool HasFlag(JsonElement? el, string name)
    {
        if (el is not { } e || e.ValueKind != JsonValueKind.Object) return false;
        foreach (var p in e.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            return p.Value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.String => bool.TryParse(p.Value.GetString(), out var b) && b,
                _ => false,
            };
        }
        return false;
    }
}

/// <summary>Account block of <c>/account/status</c>; tolerant to anonymous (uid absent) and authenticated shapes.</summary>
public sealed class Account
{
    public string? Now { get; set; }
    public int? Region { get; set; }
    public string? RegionCode { get; set; }
    public bool? ServiceAvailable { get; set; }
    public string Uid { get; set; } = "";
    public string? Login { get; set; }
    [JsonPropertyName("full_name")] public string? FullName { get; set; }
    [JsonPropertyName("first_name")] public string? FirstName { get; set; }
    [JsonPropertyName("second_name")] public string? SecondName { get; set; }
    [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    [JsonPropertyName("default_email")] public string? DefaultEmail { get; set; }
    public string? Birthday { get; set; }
    [JsonPropertyName("registered_at")] public string? RegisteredAt { get; set; }
    [JsonPropertyName("hosted_user")] public bool? HostedUser { get; set; }
    public bool? Child { get; set; }
    [JsonPropertyName("has_info_for_app_metrica")] public bool? HasInfoForAppMetrica { get; set; }

    // Authenticated account payloads from the real API are snake_case while anonymous ones
    // use camelCase (regionCode/serviceAvailable). These set-only aliases accept both forms.
    [JsonPropertyName("region_code")] public string? RegionCodeSnake { set => RegionCode = value; }
    [JsonPropertyName("service_available")] public bool? ServiceAvailableSnake { set => ServiceAvailable = value; }
    [JsonPropertyName("fullName")] public string? FullNameCamel { set => FullName = value; }
    [JsonPropertyName("firstName")] public string? FirstNameCamel { set => FirstName = value; }
    [JsonPropertyName("secondName")] public string? SecondNameCamel { set => SecondName = value; }
    [JsonPropertyName("displayName")] public string? DisplayNameCamel { set => DisplayName = value; }
    [JsonPropertyName("defaultEmail")] public string? DefaultEmailCamel { set => DefaultEmail = value; }
    [JsonPropertyName("registeredAt")] public string? RegisteredAtCamel { set => RegisteredAt = value; }
    [JsonPropertyName("hostedUser")] public bool? HostedUserCamel { set => HostedUser = value; }
    [JsonPropertyName("hasInfoForAppMetrica")] public bool? HasInfoForAppMetricaCamel { set => HasInfoForAppMetrica = value; }
}

public sealed class Permissions
{
    public string? Until { get; set; }
    public List<string> Values { get; set; } = new();
    public List<string> Default { get; set; } = new();
}
