using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CDiezMusic.Wpf.Services;

/// <summary>
/// Loads cover art through the client's privacy-aware, proxy-aware HTTP pipeline
/// and caches decoded bitmaps in memory and small files on disk.
/// </summary>
public sealed class ImageService
{
    public static ImageService Instance { get; } = new();

    private readonly ConcurrentDictionary<string, BitmapImage> _memory = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task<BitmapImage?>> _inflight = new(StringComparer.Ordinal);
    private readonly string _cacheDir;
    private long _generation;

    public Func<string, int, CancellationToken, Task<byte[]?>>? FetchBytesAsync { get; set; }
    public string CacheDirectory => _cacheDir;

    public ImageService()
    {
        _cacheDir = Path.Combine(UiPaths.DataDirectory, "cache", "images");
        try { Directory.CreateDirectory(_cacheDir); } catch { /* cache is best-effort */ }
    }

    public async Task<BitmapImage?> LoadAsync(string? url, int size = 400, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var key = $"{url}|{size}";
        if (_memory.TryGetValue(key, out var cached)) return cached;

        var task = _inflight.GetOrAdd(key, _ => LoadCoreAsync(key, url, size, ct));
        try
        {
            var image = await task.ConfigureAwait(true);
            return image;
        }
        finally
        {
            _inflight.TryRemove(key, out _);
        }
    }

    private async Task<BitmapImage?> LoadCoreAsync(string key, string url, int size, CancellationToken ct)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        var file = Path.Combine(_cacheDir, hash + ".img");
        byte[]? bytes = null;
        try
        {
            if (File.Exists(file))
            {
                var info = new FileInfo(file);
                if (info.Length is > 0 and < 8_000_000)
                    bytes = await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false);
            }
        }
        catch { /* ignore corrupt cache entries */ }

        if (bytes is null)
        {
            try
            {
                var fetch = FetchBytesAsync;
                if (fetch is not null)
                    bytes = await fetch(url, size, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch { bytes = null; }

            if (bytes is { Length: > 0 and < 8_000_000 })
            {
                try
                {
                    var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
                    File.Move(tmp, file, overwrite: true);
                }
                catch { /* best-effort disk cache */ }
            }
        }

        if (bytes is null || bytes.Length == 0) return null;
        var generation = Interlocked.Read(ref _generation);
        var image = await Application.Current.Dispatcher.InvokeAsync(() => Decode(bytes)).Task.ConfigureAwait(true);
        if (image is null) return null;
        if (generation == Interlocked.Read(ref _generation))
        {
            if (_memory.Count > 450) _memory.Clear();
            _memory[key] = image;
        }
        return image;
    }

    private static BitmapImage? Decode(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public Task ClearAsync()
    {
        Interlocked.Increment(ref _generation);
        _memory.Clear();
        return Task.Run(() =>
        {
            try
            {
                if (!Directory.Exists(_cacheDir)) return;
                foreach (var file in Directory.EnumerateFiles(_cacheDir, "*.img"))
                {
                    try { File.Delete(file); } catch { }
                }
            }
            catch { }
        });
    }
}
