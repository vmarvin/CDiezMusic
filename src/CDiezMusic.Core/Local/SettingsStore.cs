using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>User-facing settings persisted in <c>settings.json</c>. Contains no secrets.</summary>
public sealed class AppSettings
{
    /// <summary>"Dark" (default), "Light" or "System".</summary>
    public string Theme { get; set; } = "Dark";
    public ProxyMode ProxyMode { get; set; } = ProxyMode.System;
    /// <summary>Custom proxy address, used when <see cref="ProxyMode"/> is <see cref="ProxyMode.Custom"/>.</summary>
    public string? CustomProxy { get; set; }
    /// <summary>Player volume 0.0..1.0.</summary>
    public double Volume { get; set; } = 0.8;
    /// <summary>Local cache limit in megabytes.</summary>
    public int CacheLimitMb { get; set; } = 512;
    /// <summary>Last folder chosen for exporting music to disk (remembered for convenience).</summary>
    public string? ExportDirectory { get; set; }
    /// <summary>
    /// Follow the playing track in open track lists: scroll its highlighted row into view when the
    /// current track changes, but only when that track is present in the open list. On by default;
    /// can be turned off in Settings to keep the user's scroll position.
    /// </summary>
    public bool AutoScrollToCurrentTrack { get; set; } = true;

    // ------------------------------------------------------------------
    // Optional server features. Every switch is OFF by default and is an
    // explicit opt-in to relax the strict allowlist for a specific feature.
    // ------------------------------------------------------------------

    /// <summary>Opt-in: mirror likes and saved playlists with the signed-in Yandex account.</summary>
    public bool ServerSyncEnabled { get; set; }
    /// <summary>Opt-in: use the signed-in profile for a personal Home feed and similar-track suggestions.</summary>
    public bool RecommendationsEnabled { get; set; }
    /// <summary>Opt-in: send one compact play-audio report per finished or skipped track.</summary>
    public bool ListeningActivityEnabled { get; set; }
    /// <summary>Internal sync state: local favorites were already merged into the server library.</summary>
    public bool ServerSyncInitialized { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    /// <summary>Clamp/normalize invalid values (never throws).</summary>
    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(Theme)) Theme = "Dark";
        else Theme = Theme.Trim();
        if (!Enum.IsDefined(typeof(ProxyMode), ProxyMode)) ProxyMode = ProxyMode.System;
        if (string.IsNullOrWhiteSpace(CustomProxy)) CustomProxy = null;
        else CustomProxy = CustomProxy.Trim();
        if (double.IsNaN(Volume) || double.IsInfinity(Volume)) Volume = 0.8;
        Volume = Math.Clamp(Volume, 0.0, 1.0);
        if (CacheLimitMb <= 0) CacheLimitMb = 512;
        if (CacheLimitMb > 1024 * 1024) CacheLimitMb = 1024 * 1024;
        ExportDirectory = string.IsNullOrWhiteSpace(ExportDirectory) ? null : ExportDirectory.Trim();
        // Dependencies between opt-ins: listening reports only exist for recommendations;
        // the initial-merge marker only has meaning while server sync is on.
        if (!RecommendationsEnabled) ListeningActivityEnabled = false;
        if (!ServerSyncEnabled) ServerSyncInitialized = false;
    }
}

/// <summary>
/// Loads/saves <see cref="AppSettings"/> at <c>%LocalAppData%/CDiezMusic/settings.json</c>
/// (or an explicit path) with atomic writes. Missing/corrupt files yield defaults.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateOptions();
    private readonly string _path;

    public SettingsStore(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? AppPaths.SettingsFile : Path.GetFullPath(path);
        Current = ReadFromDisk();
    }

    public string FilePath => _path;
    public AppSettings Current { get; set; }

    /// <summary>Raised after Save/Reset/Load replaces the current settings.</summary>
    public event EventHandler? Changed;

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(YandexJson.WriteOptions)
        {
            WriteIndented = true,
        };
        o.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));
        return o;
    }

    /// <summary>Re-read from disk; returns defaults when the file is missing or corrupt.</summary>
    public AppSettings Load()
    {
        Current = ReadFromDisk();
        RaiseChanged();
        return Current;
    }

    /// <summary>Persist the current object (a normalized copy is stored as <see cref="Current"/>).</summary>
    public void Save() => Save(Current);

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var copy = settings.Clone();
        copy.Normalize();
        var json = JsonSerializer.Serialize(copy, SerializerOptions);
        AtomicFile.WriteAllText(_path, json);
        Current = copy;
        RaiseChanged();
    }

    /// <summary>Replace with defaults and persist.</summary>
    public void Reset()
    {
        Save(new AppSettings());
    }

    private AppSettings ReadFromDisk()
    {
        try
        {
            if (!File.Exists(_path)) return new AppSettings();
            var json = File.ReadAllText(_path);
            if (string.IsNullOrWhiteSpace(json)) return new AppSettings();
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? new AppSettings();
            loaded.Normalize();
            return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); } catch { /* ignore UI listener failures */ }
    }
}
