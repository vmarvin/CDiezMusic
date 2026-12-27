using CDiezMusic.Core;
using System.IO;

namespace CDiezMusic.Wpf.Services;

/// <summary>
/// App-managed downloads for offline playback. Unlike the evictable playback cache and the user-facing
/// export, files live in %LocalAppData%\CDiezMusic\offline, are registered as local audio for the player
/// and are only added when the full track (not a preview) is available to the signed-in account.
/// </summary>
public sealed class OfflineDownloadService
{
    private readonly AppServices _app;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public OfflineStore Store { get; }
    public event Action? Changed;

    public OfflineDownloadService(AppServices app)
    {
        _app = app;
        Store = new OfflineStore();
    }

    /// <summary>Register every available offline file as a local source before playback/session restore.</summary>
    public void RegisterAll()
    {
        foreach (var entry in Store.Entries)
            _app.Audio.RegisterLocalFile(entry.Track.Id, Store.FullPath(entry));
    }

    public bool IsOffline(string? trackId) => Store.Contains(trackId);

    /// <summary>
    /// Download the full track into the offline folder and register it with the player. Returns false
    /// when it was already available offline. Throws when only a preview is available or download fails.
    /// </summary>
    public async Task<bool> DownloadAsync(Track track, CancellationToken ct = default)
    {
        if (track is null) throw new ArgumentNullException(nameof(track));
        if (string.IsNullOrWhiteSpace(track.Id)) throw new ArgumentException("Track id is required.", nameof(track));
        if (Store.Contains(track.Id)) return false;
        if (!_app.IsSignedIn)
            throw new InvalidOperationException("Sign in to an account that can play full tracks to download for offline listening.");

        await _gate.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            if (Store.Contains(track.Id)) return false;
            var (source, preview) = await _app.Audio.GetExportSourceAsync(track, ct).ConfigureAwait(true);
            if (preview)
                throw new InvalidOperationException("This account only has a preview for this track; offline downloads need full-track access.");
            var extension = Path.GetExtension(source).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(extension)) extension = ".mp3";
            var safeId = string.Concat((track.Id ?? "track").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'));
            if (safeId.Length == 0) safeId = "track";
            var fileName = $"track-{safeId}{extension}";
            Directory.CreateDirectory(Store.DirectoryPath);
            var destination = Path.Combine(Store.DirectoryPath, fileName);
            var temp = destination + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                File.Copy(source, temp, overwrite: true);
                File.Move(temp, destination, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            Store.Add(track, fileName, new FileInfo(destination).Length);
            _app.Audio.RegisterLocalFile(track.Id ?? "", destination);
            Changed?.Invoke();
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Remove a downloaded track (file + index + local-file registration).</summary>
    public bool Remove(string trackId)
    {
        var entry = Store.Find(trackId);
        if (entry is null) return false;
        var path = Store.FullPath(entry);
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException ex)
        {
            throw new IOException("Could not delete the offline file. Stop playback and try again.", ex);
        }
        Store.Remove(trackId);
        _app.Audio.UnregisterLocalFile(trackId);
        Changed?.Invoke();
        return true;
    }
}
