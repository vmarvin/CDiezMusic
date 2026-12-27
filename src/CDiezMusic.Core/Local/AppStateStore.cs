using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>
/// Small session-persistence state stored in <c>state.json</c>: the last opened sidebar tab and
/// the last playback session (queue, current track, position, shuffle/repeat, context).
/// Contains no credentials. Missing/corrupt files fall back to defaults.
/// </summary>
public sealed class AppState
{
    public int Version { get; set; } = 1;
    /// <summary>Sidebar tab key: home, stations, podcasts, tracks, albums, artists, playlists, files, settings, account.</summary>
    public string LastTab { get; set; } = "home";
    public PlaybackSnapshot Playback { get; set; } = new();
    /// <summary>Last normal window bounds and whether the window was maximized.</summary>
    public WindowPlacement Window { get; set; } = new();

    public void Normalize()
    {
        if (Version <= 0) Version = 1;
        LastTab = string.IsNullOrWhiteSpace(LastTab) ? "home" : LastTab.Trim();
        if (LastTab.Length > 64) LastTab = "home";
        Playback ??= new PlaybackSnapshot();
        Playback.Normalize();
        Window ??= new WindowPlacement();
        Window.Normalize();
    }
}

/// <summary>
/// Window geometry in WPF device-independent pixels. Only the normal (restored) bounds are
/// stored; maximized state is a separate flag. Restoring validates the rectangle against the
/// current virtual screen/work area so a removed monitor cannot hide the window off-screen.
/// </summary>
public sealed class WindowPlacement
{
    public bool HasBounds { get; set; }
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool IsMaximized { get; set; }

    public void Normalize()
    {
        if (!double.IsFinite(Left) || !double.IsFinite(Top) || !double.IsFinite(Width) || !double.IsFinite(Height))
        {
            HasBounds = false;
            IsMaximized = false;
            return;
        }
        if (Width <= 0 || Height <= 0 || Width > 100_000 || Height > 100_000)
        {
            HasBounds = false;
            IsMaximized = false;
            return;
        }
        if (!HasBounds)
        {
            IsMaximized = false;
            return;
        }
    }
}

/// <summary>
/// Snapshot of the last playback session. Position is saved in seconds; the queue is stored as
/// lightweight Track objects so the restored player can show metadata immediately and resume
/// from the cached audio file without network access.
/// </summary>
public sealed class PlaybackSnapshot
{
    public List<Track> Queue { get; set; } = new();
    /// <summary>Index of the current track in <see cref="Queue"/> (source order).</summary>
    public int Index { get; set; } = -1;
    /// <summary>Playback order: a permutation of queue indices. Empty means "rebuild".</summary>
    public List<int> Order { get; set; } = new();
    public int OrderPosition { get; set; } = -1;
    public bool Shuffle { get; set; }
    /// <summary>"Off", "All" or "One".</summary>
    public string RepeatMode { get; set; } = "Off";
    public string? ContextTitle { get; set; }
    public string? CurrentTrackId { get; set; }
    public double PositionSeconds { get; set; }
    public double DurationSeconds { get; set; }
    public DateTimeOffset SavedAt { get; set; }

    [JsonIgnore] public bool HasQueue => Queue.Count > 0 && Index >= 0 && Index < Queue.Count;

    public void Normalize()
    {
        Queue ??= new List<Track>();
        if (Queue.Any(t => t is null))
        {
            Queue = Queue.Where(t => t is not null).ToList();
            Index = -1;
        }
        if (RepeatMode is not ("Off" or "All" or "One")) RepeatMode = "Off";

        if (double.IsNaN(PositionSeconds) || double.IsInfinity(PositionSeconds) || PositionSeconds < 0) PositionSeconds = 0;
        if (double.IsNaN(DurationSeconds) || double.IsInfinity(DurationSeconds) || DurationSeconds < 0) DurationSeconds = 0;
        if (DurationSeconds > 0 && PositionSeconds > DurationSeconds) PositionSeconds = DurationSeconds;

        if (Queue.Count == 0 || Index < 0 || Index >= Queue.Count)
        {
            Index = -1;
            Order = new List<int>();
            OrderPosition = -1;
            CurrentTrackId = null;
            return;
        }

        Order ??= new List<int>();
        Order = Order.Where(i => i >= 0 && i < Queue.Count).Distinct().ToList();
        if (Order.Count != Queue.Count) Order = Enumerable.Range(0, Queue.Count).ToList();
        if (OrderPosition < 0 || OrderPosition >= Order.Count || Order[OrderPosition] != Index)
            OrderPosition = Order.IndexOf(Index);
        if (OrderPosition < 0)
        {
            Order = Enumerable.Range(0, Queue.Count).ToList();
            OrderPosition = Index;
        }
        if (string.IsNullOrWhiteSpace(CurrentTrackId)) CurrentTrackId = Queue[Index].Id;
    }
}

/// <summary>
/// Loads/saves <see cref="AppState"/> at <c>%LocalAppData%/CDiezMusic/state.json</c>
/// (or an explicit path) with atomic writes and tolerant corruption handling.
/// </summary>
public sealed class AppStateStore
{
    private readonly string _path;

    public AppStateStore(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? AppPaths.StateFile : Path.GetFullPath(path);
        Current = ReadFromDisk();
    }

    public string FilePath => _path;
    public AppState Current { get; private set; }

    private AppState ReadFromDisk()
    {
        try
        {
            if (!File.Exists(_path)) return new AppState();
            var text = File.ReadAllText(_path);
            var state = YandexJson.TryDeserialize<AppState>(text);
            if (state is null) return new AppState();
            state.Normalize();
            return state;
        }
        catch
        {
            return new AppState();
        }
    }

    /// <summary>Re-read from disk; returns defaults when missing or corrupt.</summary>
    public AppState Load()
    {
        Current = ReadFromDisk();
        return Current;
    }

    public void Save(AppState state)
    {
        state ??= new AppState();
        state.Normalize();
        AtomicFile.WriteAllText(_path, YandexJson.Serialize(state, indented: true));
        Current = state;
    }

    public void Reset()
    {
        try { if (File.Exists(_path)) File.Delete(_path); } catch { }
        Current = new AppState();
    }
}
