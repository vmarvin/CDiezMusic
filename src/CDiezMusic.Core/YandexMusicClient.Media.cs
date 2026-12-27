using System.Text.Json;

namespace CDiezMusic.Core;

// Media: stream resolution, image bytes, stream download, text download.
// Signed URLs are never logged or persisted; audit paths are redacted by EndpointPolicy.
public sealed partial class YandexMusicClient
{
    // ------------------------------------------------------------------ stream resolution

    private async Task<Track?> TryGetTrackAsync(string trackId, CancellationToken ct)
    {
        try
        {
            var body = await SendApiAsync(HttpMethod.Get, "/tracks/" + Esc(trackId), null, ct).ConfigureAwait(false);
            var el = GetResultElement(body, "/tracks/{id}");
            if (el.ValueKind == JsonValueKind.Array)
                return el.GetArrayLength() > 0 ? el[0].Deserialize<Track>(YandexJson.Options) : null;
            if (el.ValueKind == JsonValueKind.Object)
                return el.Deserialize<Track>(YandexJson.Options);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is YandexMusicException or JsonException)
        {
            return null; // metadata is best-effort; download-info alone is enough to resolve a URL
        }
    }

    private async Task<List<DownloadInfoItem>> GetDownloadInfoItemsAsync(string trackId, string? bearerToken, CancellationToken ct)
    {
        var path = $"/tracks/{Esc(trackId)}/download-info";
        var url = ApiBase + path;
        var (status, body) = await SendCoreAsync(HttpMethod.Get, url, null, bearerToken, "application/json", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);

        if (status == 401 && bearerToken != null)
        {
            InvalidateTokenIfMatches(bearerToken);
            (status, body) = await SendCoreAsync(HttpMethod.Get, url, null, null, "application/json", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);
        }

        if (status < 200 || status >= 300) throw BuildApiException("GET", url, status, body);

        var el = GetResultElement(body, path);
        List<DownloadInfoItem> items;
        try
        {
            if (el.ValueKind == JsonValueKind.Array)
                items = el.Deserialize<List<DownloadInfoItem>>(YandexJson.Options) ?? new List<DownloadInfoItem>();
            else if (el.ValueKind == JsonValueKind.Object)
            {
                var one = el.Deserialize<DownloadInfoItem>(YandexJson.Options);
                items = one != null ? new List<DownloadInfoItem> { one } : new List<DownloadInfoItem>();
            }
            else items = new List<DownloadInfoItem>();
        }
        catch (JsonException ex)
        {
            throw new StreamUnavailableException("Unexpected download-info response shape.", ex);
        }

        if (items.Count == 0) throw new StreamUnavailableException($"No stream variants were offered for track {trackId}.");
        return items;
    }

    private static DownloadInfoItem SelectDownloadItem(List<DownloadInfoItem> items, bool preferFull)
    {
        var usable = items.Where(i => !string.IsNullOrWhiteSpace(i.DownloadInfoUrl)).ToList();
        if (usable.Count == 0) throw new StreamUnavailableException("download-info contained no usable URL.");
        var ordered = preferFull
            ? usable.OrderBy(i => i.Preview == true ? 1 : 0).ThenByDescending(i => i.BitrateInKbps ?? 0)
            : usable.OrderBy(i => i.Preview == true ? 0 : 1).ThenByDescending(i => i.BitrateInKbps ?? 0);
        return ordered.First();
    }

    /// <summary>
    /// Resolve a playable media URL for <paramref name="trackId"/>:
    /// GET /tracks/{id}/download-info -> signed XML -> MD5-derived direct URL.
    /// <paramref name="preferFull"/>=true uses the token (argument or in-memory) when present;
    /// false forces the anonymous preview path. A token-bearing 401 clears the token and
    /// falls back to anonymous preview (never loops). Anonymous requests only get ~30 s previews.
    /// The returned <see cref="StreamInfo.Url"/> is a signed short-lived URL: never log/persist it.
    /// </summary>
    public async Task<StreamInfo> ResolveStreamAsync(string trackId, string? token = null, bool preferFull = true, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(trackId)) throw new ArgumentException("Track id is required.", nameof(trackId));
        trackId = trackId.Trim();

        var bearer = preferFull ? (string.IsNullOrWhiteSpace(token) ? _token : token!.Trim()) : null;

        var infoTask = GetDownloadInfoItemsAsync(trackId, bearer, ct);
        var trackTask = TryGetTrackAsync(trackId, ct);
        await Task.WhenAll(infoTask, trackTask).ConfigureAwait(false);

        var items = infoTask.Result;
        var track = trackTask.Result;
        var item = SelectDownloadItem(items, preferFull);

        // Fetch the signed XML without any Authorization header (never forward the token to media URLs).
        var infoUrl = item.DownloadInfoUrl!.Trim();
        if (!Uri.TryCreate(infoUrl, UriKind.Absolute, out var infoUri) || !string.Equals(infoUri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            throw new StreamUnavailableException("download-info URL was not an https URL.");

        var (status, xml) = await SendCoreAsync(HttpMethod.Get, infoUrl, null, null, "application/xml", ApiTimeout, ct, ensureSuccess: false).ConfigureAwait(false);
        if (status < 200 || status >= 300)
            throw new StreamUnavailableException($"The stream info URL returned HTTP {status}.");

        var parsed = StreamUrlDeriver.ParseXml(xml);
        var direct = StreamUrlDeriver.BuildDirectUrl(parsed.Host, parsed.Path, parsed.Ts, parsed.S);

        // Refuse to hand back a URL outside the media host allowlist (also protects against a hostile XML host).
        if (!Uri.TryCreate(direct, UriKind.Absolute, out var directUri) || !EndpointPolicy.EvaluateUrl("GET", directUri).Allowed)
            throw new StreamUnavailableException("The resolved stream host is not allowlisted; refusing to resolve.");

        var preview = item.Preview == true;
        var trackDuration = track?.DurationMs;
        var previewDuration = track?.PreviewDurationMs;
        if (preview && previewDuration == null) previewDuration = 30000;
        long? effectiveDuration = preview ? previewDuration : trackDuration;

        return new StreamInfo
        {
            TrackId = trackId,
            Url = direct,
            Preview = preview,
            DurationMs = effectiveDuration,
            TrackDurationMs = trackDuration,
            PreviewDurationMs = previewDuration,
            Codec = item.Codec,
            BitrateKbps = item.BitrateInKbps,
            Gain = item.Gain,
            ResolvedAt = DateTimeOffset.Now,
        };
    }

    // ------------------------------------------------------------------ images

    /// <summary>
    /// Download a cover image (200/400/orig via size) from avatars.yandex.net /
    /// avatars.mds.yandex.net through the same proxy + privacy handler. No Authorization,
    /// no cookies. Returns null for absent/invalid/blocked/non-image failures.
    /// </summary>
    public async Task<byte[]?> GetImageBytesAsync(string? coverUri, int size = 400, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(coverUri)) return null;
        var url = ImageUrl.Resolve(coverUri, null, size);
        if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "image/*");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            return bytes.Length == 0 ? null : bytes;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or YandexMusicException)
        {
            return null;
        }
    }

    /// <summary>Atomic image download helper built on <see cref="GetImageBytesAsync"/>. Returns false on failure.</summary>
    public async Task<bool> DownloadImageAsync(string? coverUri, string destinationPath, int size = 400, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath)) return false;
        var bytes = await GetImageBytesAsync(coverUri, size, ct).ConfigureAwait(false);
        if (bytes == null) return false;
        try
        {
            AtomicFile.WriteAllBytes(destinationPath, bytes);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ stream download

    /// <summary>
    /// Download a resolved media URL (<c>*.strm.yandex.net</c> or api.music.yandex.net
    /// <c>/get-mp3/*</c>) to <paramref name="destinationPath"/> through the same proxy/privacy
    /// handler. No Authorization is sent and the signed URL is never logged. Writes a temp file
    /// in the destination directory and atomically replaces the destination on success.
    /// Returns false on HTTP/IO failure; cancellation throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public async Task<bool> DownloadStreamAsync(string directUrl, string destinationPath, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(directUrl) || string.IsNullOrWhiteSpace(destinationPath)) return false;
        if (!Uri.TryCreate(directUrl, UriKind.Absolute, out var uri)) return false;
        var host = uri.IdnHost.ToLowerInvariant();
        var path = uri.AbsolutePath;
        // Only signed media endpoints may be downloaded; do not reuse this for arbitrary allowlisted API paths.
        if (!EndpointPolicy.IsMediaPath(host, path)) return false;
        if (!EndpointPolicy.EvaluateUrl("GET", uri).Allowed) return false;

        string? tmp = null;
        try
        {
            var destinationFull = Path.GetFullPath(destinationPath);
            var dir = Path.GetDirectoryName(destinationFull);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            tmp = destinationFull + ".part-" + Guid.NewGuid().ToString("N");

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "*/*");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;

            var total = response.Content.Headers.ContentLength;
            progress?.Report(0);
            long received = 0;
            var lastReported = 0.0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    if (total is > 0)
                    {
                        var fraction = Math.Min(1.0, (double)received / total.Value);
                        if (fraction - lastReported >= 0.01)
                        {
                            lastReported = fraction;
                            progress?.Report(fraction);
                        }
                    }
                }
                await target.FlushAsync(ct).ConfigureAwait(false);
            }

            File.Move(tmp, destinationFull, overwrite: true);
            tmp = null;
            progress?.Report(1.0);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or YandexMusicException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        finally
        {
            if (tmp != null)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best effort cleanup */ }
            }
        }
    }

    /// <summary>
    /// Download a small text resource through the same proxy/privacy handler (e.g. a lyric
    /// document once its host is allowlisted). Returns null on blocked hosts or failures.
    /// Note: hosts outside the current allowlist (api, oauth, avatars, *.strm.yandex.net) are
    /// refused until explicitly added to <see cref="EndpointPolicy"/> — no bypass exists.
    /// </summary>
    public async Task<string?> DownloadTextAsync(string url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "text/plain, */*");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ApiTimeout);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or YandexMusicException)
        {
            return null;
        }
    }
}
