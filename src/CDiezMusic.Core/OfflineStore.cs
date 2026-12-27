using System.Text.Json;

namespace CDiezMusic.Core;

/// <summary>One full-quality track saved for playback without a network connection.</summary>
public sealed class OfflineEntry
{
    public Track Track { get; set; } = new();
    /// <summary>File name inside the offline directory (never an absolute or user-supplied path).</summary>
    public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTimeOffset DownloadedAt { get; set; } = DateTimeOffset.Now;
}

/// <summary>
/// App-managed offline downloads: <c>%LocalAppData%\CDiezMusic\offline\index.json</c> plus the audio
/// files in that folder. Kept separate from the evictable playback cache. The plaintext DPAPI token
/// and signed stream URLs are never stored here; only track metadata, file names and sizes.
/// </summary>
public sealed class OfflineStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(YandexJson.WriteOptions) { WriteIndented = true };
    private readonly string _directory;
    private readonly object _gate = new();
    private List<OfflineEntry> _entries;

    public OfflineStore(string? directory = null)
    {
        _directory = Path.GetFullPath(directory ?? AppPaths.OfflineDirectory);
        _entries = LoadFromDisk();
    }

    public string DirectoryPath => _directory;
    public string IndexPath => Path.Combine(_directory, "index.json");

    /// <summary>Entries whose audio file is present on disk, newest first.</summary>
    public IReadOnlyList<OfflineEntry> Entries
    {
        get
        {
            lock (_gate)
                return _entries.Where(IsAvailable).OrderByDescending(e => e.DownloadedAt).ToArray();
        }
    }

    public int Count => Entries.Count;
    public long TotalSizeBytes => Entries.Sum(e => e.SizeBytes);
    public bool Contains(string? trackId) => !string.IsNullOrWhiteSpace(trackId) && Entries.Any(e => string.Equals(e.Track.Id, trackId, StringComparison.Ordinal));
    public OfflineEntry? Find(string? trackId) => string.IsNullOrWhiteSpace(trackId) ? null : Entries.FirstOrDefault(e => string.Equals(e.Track.Id, trackId, StringComparison.Ordinal));

    public string FullPath(OfflineEntry entry)
    {
        var name = Path.GetFileName(entry.FileName ?? "");
        if (string.IsNullOrWhiteSpace(name)) return Path.Combine(_directory, "missing");
        return Path.Combine(_directory, name);
    }

    /// <summary>Record a completed download (deduplicated by track id) and persist the index atomically.</summary>
    public OfflineEntry Add(Track track, string fileName, long sizeBytes)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (string.IsNullOrWhiteSpace(track.Id)) throw new ArgumentException("Track id is required.", nameof(track));
        if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentException("File name is required.", nameof(fileName));
        var entry = new OfflineEntry
        {
            Track = track,
            FileName = Path.GetFileName(fileName),
            SizeBytes = sizeBytes > 0 ? sizeBytes : 0,
            DownloadedAt = DateTimeOffset.Now,
        };
        lock (_gate)
        {
            _entries.RemoveAll(e => string.Equals(e.Track.Id, track.Id, StringComparison.Ordinal));
            _entries.Insert(0, entry);
            SaveLocked();
        }
        return entry;
    }

    /// <summary>Forget a download (the caller deletes the audio file itself).</summary>
    public bool Remove(string? trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId)) return false;
        bool removed;
        lock (_gate)
        {
            removed = _entries.RemoveAll(e => string.Equals(e.Track.Id, trackId, StringComparison.Ordinal)) > 0;
            if (removed) SaveLocked();
        }
        return removed;
    }

    public void Reload()
    {
        lock (_gate) _entries = LoadFromDisk();
    }

    private bool IsAvailable(OfflineEntry entry)
    {
        try
        {
            var path = FullPath(entry);
            var info = new FileInfo(path);
            return info.Exists && info.Length > 0;
        }
        catch { return false; }
    }

    private List<OfflineEntry> LoadFromDisk()
    {
        try
        {
            if (!File.Exists(IndexPath)) return new List<OfflineEntry>();
            var loaded = JsonSerializer.Deserialize<List<OfflineEntry>>(File.ReadAllText(IndexPath), JsonOptions);
            if (loaded is null) return new List<OfflineEntry>();
            loaded.RemoveAll(e => e is null || e.Track is null || string.IsNullOrWhiteSpace(e.Track.Id) || string.IsNullOrWhiteSpace(e.FileName));
            foreach (var e in loaded) e.FileName = Path.GetFileName(e.FileName);
            return loaded;
        }
        catch
        {
            return new List<OfflineEntry>();
        }
    }

    private void SaveLocked()
    {
        Directory.CreateDirectory(_directory);
        var temp = IndexPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(_entries, JsonOptions));
            File.Move(temp, IndexPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }
}
