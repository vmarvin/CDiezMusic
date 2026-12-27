namespace CDiezMusic.Core;

// Convenience "or demo" wrappers for offline fallback. They only substitute bundled demo
// data for network/API failures; caller cancellation and invalid arguments still propagate.
public sealed partial class YandexMusicClient
{
    public async Task<SearchResult> SearchOrDemoAsync(string query, string type = "all", int page = 0, CancellationToken ct = default)
    {
        try { return await SearchAsync(query, type, page, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is YandexMusicException or HttpRequestException) { return DemoData.Search(query); }
    }

    public async Task<AlbumDetail> GetAlbumOrDemoAsync(string id, CancellationToken ct = default)
    {
        try { return await GetAlbumAsync(id, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is YandexMusicException or HttpRequestException) { return DemoData.Album(id); }
    }

    public async Task<ArtistDetail> GetArtistOrDemoAsync(string id, CancellationToken ct = default)
    {
        try { return await GetArtistAsync(id, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is YandexMusicException or HttpRequestException) { return DemoData.Artist(id); }
    }

    public async Task<PlaylistDetail> GetPlaylistOrDemoAsync(string id, string? kind = null, CancellationToken ct = default)
    {
        try { return await GetPlaylistAsync(id, kind, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is YandexMusicException or HttpRequestException) { return DemoData.Playlist(id); }
    }

    public async Task<PodcastsData> GetPodcastsOrDemoAsync(CancellationToken ct = default)
    {
        try { return await GetPodcastsAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is YandexMusicException or HttpRequestException) { return DemoData.Podcasts; }
    }
}
