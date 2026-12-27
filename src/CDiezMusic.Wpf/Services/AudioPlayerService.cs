using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.Services;

/// <summary>
/// Plays tracks from the local audio cache. Preview/full audio is fetched through
/// the Core privacy handler and proxy, then played from disk. Only temporary local
/// files are created; signed media URLs are never logged or persisted.
/// </summary>
public sealed class AudioPlayerService : IDisposable
{
    private readonly AppServices _app;
    private readonly MediaPlayer _player = new();
    private readonly DispatcherTimer _timer;
    private CancellationTokenSource? _loadCts;
    private TaskCompletionSource<bool>? _pendingOpen;
    private long? _expectedDurationMs;
    private bool _disposed;
    private readonly SemaphoreSlim _playbackGate = new(1, 1);
    private int _operationVersion;
    private readonly Dictionary<string, string> _localFiles = new(StringComparer.Ordinal);

    public Track? CurrentTrack { get; private set; }
    public bool HasTrack => CurrentTrack is not null;
    public bool IsPlaying { get; private set; }
    public bool IsLoading { get; private set; }
    public bool IsPreview { get; private set; }
    public double Volume { get; private set; }
    public TimeSpan Position => _player.Position;
    public TimeSpan Duration { get; private set; }
    public string? CurrentCachePath { get; private set; }

    public event Action? StateChanged;
    public event Action? TrackChanged;
    public event Action? Completed;
    public event Action<string>? PlaybackFailed;

    /// <summary>Register a local file under a synthetic track id so it plays without any network access.</summary>
    public void RegisterLocalFile(string trackId, string path)
    {
        if (string.IsNullOrWhiteSpace(trackId) || string.IsNullOrWhiteSpace(path)) return;
        _localFiles[trackId] = path;
    }

    public void UnregisterLocalFile(string trackId)
    {
        if (!string.IsNullOrWhiteSpace(trackId)) _localFiles.Remove(trackId);
    }

    public AudioPlayerService(AppServices app)
    {
        _app = app;
        Volume = Math.Clamp(app.Settings.Volume <= 0 ? 0.8 : app.Settings.Volume, 0, 1);
        _player.Volume = Volume;
        _player.MediaOpened += OnMediaOpened;
        _player.MediaEnded += OnMediaEnded;
        _player.MediaFailed += OnMediaFailed;
        _player.BufferingStarted += (_, _) => { if (IsPlaying) StateChanged?.Invoke(); };
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _timer.Tick += (_, _) =>
        {
            if (IsPlaying && !IsLoading) StateChanged?.Invoke();
        };
    }

    public async Task PlayAsync(Track track, CancellationToken ct = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AudioPlayerService));
        var version = ++_operationVersion;
        CancelLoad();
        await _playbackGate.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AudioPlayerService));
            if (version != _operationVersion) return; // a newer play/restore request superseded this one
            await PlayCoreAsync(track, ct).ConfigureAwait(true);
        }
        finally
        {
            _playbackGate.Release();
        }
    }

    private async Task PlayCoreAsync(Track track, CancellationToken ct)
    {
        CancelLoad();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loadCts = cts;
        var token = cts.Token;

        CurrentTrack = track;
        IsLoading = true;
        IsPlaying = false;
        _timer.Stop();
        try { _player.Stop(); } catch { }
        CurrentCachePath = null;
        TrackChanged?.Invoke();
        StateChanged?.Invoke();

        try
        {
            var path = await EnsurePlayableFileAsync(track, token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            _expectedDurationMs = IsPreview
                ? track.PreviewDurationMs ?? 30000
                : (track.DurationMs ?? 0);
            CurrentCachePath = path;
            await OpenAndWaitAsync(path, token).ConfigureAwait(true);
            if (cts.IsCancellationRequested) return;
            IsPlaying = true;
            IsLoading = false;
            _timer.Start();
            StateChanged?.Invoke();
        }
        catch (OperationCanceledException)
        {
            IsLoading = false;
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            IsLoading = false;
            IsPlaying = false;
            StateChanged?.Invoke();
            PlaybackFailed?.Invoke(HumanizeError(ex));
            throw;
        }
    }

    /// <summary>
    /// Open the cached audio for the last session without starting playback, seek to the saved
    /// position and stay paused. Network is never used here: restoring must be instant and must
    /// not download the previous track on startup. Returns false when no usable cache exists.
    /// </summary>
    public async Task<bool> RestorePausedAsync(Track track, double positionSeconds, CancellationToken ct = default)
    {
        if (_disposed) return false;
        var version = ++_operationVersion;
        CancelLoad();
        try
        {
            await _playbackGate.WaitAsync(ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        try
        {
            if (_disposed || version != _operationVersion) return false;
            return await RestorePausedCoreAsync(track, positionSeconds, ct).ConfigureAwait(true);
        }
        finally
        {
            _playbackGate.Release();
        }
    }

    private async Task<bool> RestorePausedCoreAsync(Track track, double positionSeconds, CancellationToken ct)
    {
        CancelLoad();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loadCts = cts;
        var token = cts.Token;

        CurrentTrack = track;
        IsLoading = true;
        IsPlaying = false;
        _timer.Stop();
        try { _player.Stop(); } catch { }
        CurrentCachePath = null;
        TrackChanged?.Invoke();
        StateChanged?.Invoke();

        try
        {
            var path = await EnsurePlayableFileAsync(track, token, allowNetwork: false).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            _expectedDurationMs = IsPreview
                ? track.PreviewDurationMs ?? 30000
                : (track.DurationMs ?? 0);
            CurrentCachePath = path;
            await OpenAndWaitAsync(path, token, play: false).ConfigureAwait(true);
            if (cts.IsCancellationRequested) return false;

            var max = Duration.TotalSeconds > 0 ? Duration.TotalSeconds : (_expectedDurationMs ?? 0) / 1000.0;
            var pos = positionSeconds;
            if (double.IsNaN(pos) || double.IsInfinity(pos) || pos < 0) pos = 0;
            if (max > 0 && pos > max) pos = max;
            // A track that had already finished restarts from the beginning when resumed.
            if (max > 0 && pos >= max - 0.5) pos = 0;
            try { _player.Position = TimeSpan.FromSeconds(pos); } catch { }

            IsLoading = false;
            IsPlaying = false;
            _timer.Stop();
            StateChanged?.Invoke();
            return true;
        }
        catch (OperationCanceledException)
        {
            IsLoading = false;
            StateChanged?.Invoke();
            return false;
        }
        catch
        {
            IsLoading = false;
            IsPlaying = false;
            _timer.Stop();
            try { _player.Stop(); } catch { }
            CurrentTrack = null;
            CurrentCachePath = null;
            IsPreview = false;
            Duration = TimeSpan.Zero;
            StateChanged?.Invoke();
            TrackChanged?.Invoke();
            return false;
        }
    }

    /// <summary>Forget the current track (used when a restored snapshot has no usable cached audio).</summary>
    public void ClearCurrent()
    {
        CancelLoad();
        _timer.Stop();
        IsPlaying = false;
        IsLoading = false;
        try { _player.Stop(); } catch { }
        CurrentTrack = null;
        CurrentCachePath = null;
        IsPreview = false;
        Duration = TimeSpan.Zero;
        _expectedDurationMs = null;
        StateChanged?.Invoke();
        TrackChanged?.Invoke();
    }

    /// <summary>
    /// Resolve the audio file that may be exported for <paramref name="track"/>: a cached full/preview
    /// file when present, otherwise the same stream the player would use (full for an eligible
    /// signed-in account, preview otherwise). Does not change the currently playing track; the
    /// Preview flag tells the caller which kind of audio was obtained.
    /// </summary>
    public async Task<(string Path, bool Preview)> GetExportSourceAsync(Track track, CancellationToken ct = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AudioPlayerService));
        if (track is null) throw new ArgumentNullException(nameof(track));
        var previousPreview = IsPreview;
        try
        {
            var path = await EnsurePlayableFileAsync(track, ct, allowNetwork: true).ConfigureAwait(true);
            return (path, IsPreview);
        }
        finally
        {
            IsPreview = previousPreview;
        }
    }

    private async Task<string> EnsurePlayableFileAsync(Track track, CancellationToken ct, bool allowNetwork = true)
    {
        if (_localFiles.TryGetValue(track.Id, out var localPath) && IsUsableCacheFile(localPath))
        {
            IsPreview = false;
            return localPath;
        }
        Directory.CreateDirectory(UiPaths.AudioCacheDirectory);
        var safeId = string.Concat((track.Id ?? "track").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'));
        if (safeId.Length == 0) safeId = "track";
        if (safeId.Length > 64) safeId = safeId[..64];

        var signedIn = _app.IsSignedIn;
        var previewPath = Path.Combine(UiPaths.AudioCacheDirectory, $"track-{safeId}-preview.mp3");
        var fullPath = Path.Combine(UiPaths.AudioCacheDirectory, $"track-{safeId}-full.mp3");

        if (signedIn && IsUsableCacheFile(fullPath))
        {
            IsPreview = false;
            return fullPath;
        }
        if (!signedIn && IsUsableCacheFile(previewPath))
        {
            IsPreview = true;
            return previewPath;
        }
        if (!allowNetwork)
        {
            // Cache-only restore: accept a preview cache even for a signed-in user, but never
            // resolve a stream or download at startup.
            if (IsUsableCacheFile(previewPath))
            {
                IsPreview = true;
                return previewPath;
            }
            if (IsUsableCacheFile(fullPath))
            {
                IsPreview = false;
                return fullPath;
            }
            throw new InvalidOperationException("No cached audio is available for the last track.");
        }

        var info = await _app.Client.ResolveStreamAsync(track.Id ?? "", _app.Token, preferFull: true, ct).ConfigureAwait(true);
        IsPreview = info.Preview;
        var ext = ExtensionFor(info.Codec, info.Preview);
        var target = info.Preview
            ? previewPath
            : Path.Combine(UiPaths.AudioCacheDirectory, $"track-{safeId}-full{ext}");
        if (IsUsableCacheFile(target))
            return target;

        var temp = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            var ok = await _app.Client.DownloadStreamAsync(info.Url, temp, null, ct).ConfigureAwait(true);
            if (!ok) throw new StreamUnavailableException("The audio stream could not be downloaded through the current proxy.");
            if (!IsUsableCacheFile(temp)) throw new StreamUnavailableException("The audio stream was empty or incomplete.");
            File.Move(temp, target, overwrite: true);
            CleanupAudioCacheIfNeeded();
            return target;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    private static string ExtensionFor(string? codec, bool preview)
    {
        if (preview) return ".mp3";
        return (codec ?? "").ToLowerInvariant() switch
        {
            "flac" => ".flac",
            "aac-mp4" or "he-aac-mp4" or "aac" or "he-aac" => ".m4a",
            "flac-mp4" => ".mp4",
            _ => ".mp3"
        };
    }

    private static bool IsUsableCacheFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length > 4096;
        }
        catch { return false; }
    }

    private async Task OpenAndWaitAsync(string path, CancellationToken ct, bool play = true)
    {
        _pendingOpen?.TrySetCanceled();
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingOpen = tcs;
        _player.Open(new Uri(Path.GetFullPath(path), UriKind.Absolute));
        if (play) _player.Play();
        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        var delay = Task.Delay(TimeSpan.FromSeconds(18), ct);
        var done = await Task.WhenAny(tcs.Task, delay).ConfigureAwait(true);
        if (done != tcs.Task)
        {
            _player.Stop();
            throw new TimeoutException("The audio did not open in time.");
        }
        await tcs.Task.ConfigureAwait(true);
    }

    private void OnMediaOpened(object? sender, EventArgs e)
    {
        if (_player.NaturalDuration.HasTimeSpan && _player.NaturalDuration.TimeSpan > TimeSpan.Zero)
            Duration = _player.NaturalDuration.TimeSpan;
        else if (_expectedDurationMs is > 0)
            Duration = TimeSpan.FromMilliseconds(_expectedDurationMs.Value);
        else
            Duration = TimeSpan.Zero;
        _pendingOpen?.TrySetResult(true);
        StateChanged?.Invoke();
    }

    private void OnMediaEnded(object? sender, EventArgs e)
    {
        IsPlaying = false;
        _timer.Stop();
        StateChanged?.Invoke();
        Completed?.Invoke();
    }

    private void OnMediaFailed(object? sender, ExceptionEventArgs e)
    {
        IsPlaying = false;
        IsLoading = false;
        _timer.Stop();
        _pendingOpen?.TrySetException(new InvalidOperationException("The audio could not be decoded: " + e.ErrorException?.Message));
        StateChanged?.Invoke();
    }

    public void Pause()
    {
        if (!HasTrack || !IsPlaying) return;
        _player.Pause();
        IsPlaying = false;
        _timer.Stop();
        StateChanged?.Invoke();
    }

    public void Resume()
    {
        if (!HasTrack || IsLoading) return;
        if (Duration > TimeSpan.Zero && _player.Position >= Duration - TimeSpan.FromMilliseconds(150))
            _player.Position = TimeSpan.Zero;
        _player.Play();
        IsPlaying = true;
        _timer.Start();
        StateChanged?.Invoke();
    }

    public void Seek(TimeSpan position)
    {
        if (!HasTrack || IsLoading) return;
        try
        {
            var max = Duration > TimeSpan.Zero ? Duration : TimeSpan.FromMilliseconds(_expectedDurationMs ?? 0);
            if (position < TimeSpan.Zero) position = TimeSpan.Zero;
            if (max > TimeSpan.Zero && position > max) position = max;
            _player.Position = position;
            StateChanged?.Invoke();
        }
        catch { }
    }

    public void SetVolume(double value)
    {
        Volume = Math.Clamp(value, 0, 1);
        _player.Volume = Volume;
    }

    public void Stop()
    {
        CancelLoad();
        _timer.Stop();
        IsPlaying = false;
        IsLoading = false;
        try { _player.Stop(); } catch { }
        StateChanged?.Invoke();
    }

    private void CancelLoad()
    {
        try { _loadCts?.Cancel(); } catch { }
        _loadCts?.Dispose();
        _loadCts = null;
        _pendingOpen?.TrySetCanceled();
        _pendingOpen = null;
    }

    private void CleanupAudioCacheIfNeeded()
    {
        try
        {
            var limitMb = Math.Clamp(_app.Settings.CacheLimitMb, 64, 4096);
            var dir = new DirectoryInfo(UiPaths.AudioCacheDirectory);
            if (!dir.Exists) return;
            var files = dir.GetFiles("track-*", SearchOption.TopDirectoryOnly)
                .Where(f => !f.Name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            long total = files.Sum(f => f.Length);
            long limit = (long)limitMb * 1024 * 1024;
            foreach (var file in files.AsEnumerable().Reverse())
            {
                if (total <= limit) break;
                if (string.Equals(file.FullName, CurrentCachePath, StringComparison.OrdinalIgnoreCase)) continue;
                try { total -= file.Length; file.Delete(); } catch { }
            }
        }
        catch { }
    }

    private static string HumanizeError(Exception ex)
    {
        if (ex is ProxyConfigurationException) return "The configured proxy cannot be used.";
        if (ex is EndpointBlockedException) return "Blocked by the privacy allowlist.";
        if (ex is YandexApiException api) return api.StatusCode switch
        {
            401 => "Sign in to play this track.",
            403 => "This track is not available for your account or region.",
            404 => "Track stream was not found.",
            429 => "Too many requests. Please wait a moment and try again.",
            _ => "The music service returned an error. Please try again."
        };
        if (ex is TaskCanceledException or TimeoutException)
            return "The request timed out. Check the system proxy and try again.";
        if (ex.InnerException?.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase) == true)
            return "TLS connection failed. Check the system proxy and certificate settings.";
        return "Could not load audio. Check the connection and try again.";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelLoad();
        _timer.Stop();
        try { _player.Stop(); _player.Close(); } catch { }
    }
}
