using System.Diagnostics;
using System.IO;
using System.Text;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.Helpers;

/// <summary>
/// Opt-in local performance diagnostics: set <c>YM_PERF_LOG=1</c> to append timings to
/// <c>perf.log</c> in the app data directory. Disabled by default; writes no network data
/// and only timings/labels (no titles, tokens or URLs). Used to verify large-list work.
/// </summary>
public static class PerfLog
{
    private static readonly bool Enabled = string.Equals(
        Environment.GetEnvironmentVariable("YM_PERF_LOG"), "1", StringComparison.Ordinal);
    private static readonly object Gate = new();
    private static readonly string Path = System.IO.Path.Combine(AppPaths.ResolvedDataDirectory, "perf.log");

    public static void Measure(string label, Action action)
    {
        if (!Enabled) { action(); return; }
        var sw = Stopwatch.StartNew();
        try { action(); }
        finally { Write(label, sw.Elapsed.TotalMilliseconds); }
    }

    public static void Write(string label, double elapsedMs)
    {
        if (!Enabled) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                File.AppendAllText(Path,
                    $"{DateTimeOffset.Now:HH:mm:ss.fff}\t{elapsedMs:0.0} ms\t{label}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
        }
        catch { /* diagnostics must never affect the app */ }
    }
}
