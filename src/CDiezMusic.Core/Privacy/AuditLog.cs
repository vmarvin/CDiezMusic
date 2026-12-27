namespace CDiezMusic.Core;

/// <summary>
/// One privacy audit record. Contains only: timestamp, method, host, path, status, duration,
/// allowed/blocked, and a fixed policy reason code. Never a query string, request/response
/// body, header, token, cookie or signed media URL.
/// </summary>
public sealed class AuditEntry
{
    public DateTimeOffset Timestamp { get; init; }
    public string Method { get; init; } = "";
    public string Host { get; init; } = "";
    public string Path { get; init; } = "";
    public int? Status { get; init; }
    public long DurationMs { get; init; }
    public bool Allowed { get; init; }
    public string? Reason { get; init; }

    [System.Text.Json.Serialization.JsonIgnore] public bool Blocked => !Allowed;

    public override string ToString()
    {
        var status = Status?.ToString() ?? "-";
        var outcome = Allowed ? "ALLOW" : "BLOCK";
        var reason = string.IsNullOrEmpty(Reason) ? "" : " (" + Reason + ")";
        return $"{Timestamp:HH:mm:ss.fff} {outcome} {Method} {Host}{Path} -> {status} {DurationMs}ms{reason}";
    }
}

/// <summary>Thread-safe, bounded, in-memory audit log. Exposed to the privacy UI via the client.</summary>
public sealed class AuditLog
{
    private readonly object _gate = new();
    private readonly LinkedList<AuditEntry> _entries = new();
    private readonly int _capacity;

    public AuditLog(int capacity = 500)
    {
        _capacity = Math.Max(1, capacity);
    }

    public int Capacity => _capacity;

    /// <summary>Chronological snapshot (oldest first) of retained entries.</summary>
    public IReadOnlyList<AuditEntry> Entries
    {
        get { lock (_gate) return _entries.ToArray(); }
    }

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    /// <summary>Raised after an entry is appended (on the calling thread; keep handlers fast).</summary>
    public event Action<AuditEntry>? EntryAdded;

    /// <summary>Raised after any change (add/clear).</summary>
    public event EventHandler? Changed;

    /// <summary>Last <paramref name="count"/> entries, oldest first.</summary>
    public IReadOnlyList<AuditEntry> Recent(int count)
    {
        if (count <= 0) return Array.Empty<AuditEntry>();
        lock (_gate)
        {
            if (count >= _entries.Count) return _entries.ToArray();
            var skip = _entries.Count - count;
            return _entries.Skip(skip).ToArray();
        }
    }

    public void Clear()
    {
        lock (_gate) _entries.Clear();
        RaiseChanged();
    }

    internal void Add(AuditEntry entry)
    {
        lock (_gate)
        {
            _entries.AddLast(entry);
            while (_entries.Count > _capacity) _entries.RemoveFirst();
        }
        try { EntryAdded?.Invoke(entry); } catch { /* audit listeners must never break requests */ }
        RaiseChanged();
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); } catch { /* ignore listener failures */ }
    }
}
