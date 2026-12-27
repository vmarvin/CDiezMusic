using System.Text;

namespace CDiezMusic.Core.Tests;

internal static class T
{
    public static int Passed;
    public static int Failed;
    public static int Skipped;
    public static readonly List<string> Failures = new();
    public static string TempRoot = "";

    public static async Task Run(string name, Func<Task> body)
    {
        try
        {
            await body().ConfigureAwait(false);
            Passed++;
            Console.WriteLine("[PASS] " + name);
        }
        catch (SkipException ex)
        {
            Skipped++;
            Console.WriteLine("[SKIP] " + name + " — " + ex.Message);
        }
        catch (Exception ex)
        {
            Failed++;
            Failures.Add(name + ": " + ex.Message);
            Console.WriteLine("[FAIL] " + name + " — " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    public static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("Assertion failed: " + message);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Assertion failed: {what}: expected [{expected}], got [{actual}]");
    }

    public static void NotNull(object? value, string what)
    {
        if (value is null) throw new Exception("Assertion failed: " + what + " was null");
    }

    public static async Task<TEx> ThrowsAsync<TEx>(Func<Task> action, string what) where TEx : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TEx ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new Exception($"Assertion failed: {what}: expected {typeof(TEx).Name}, got {ex.GetType().Name}: {ex.Message}");
        }
        throw new Exception($"Assertion failed: {what}: expected {typeof(TEx).Name}, but nothing was thrown");
    }

    public static string Tmp(string name)
    {
        var dir = Path.Combine(TempRoot, name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void Info(string message) => Console.WriteLine("[INFO] " + message);

    public static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 12 && dir != null; i++, dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "reverse-engineering", "api", "samples")))
                return dir.FullName;
        }
        return null;
    }

    public static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    public static bool ContainsBytes(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length) return false;
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length; j++)
                if (haystack[i + j] != needle[j]) { ok = false; break; }
            if (ok) return true;
        }
        return false;
    }
}

/// <summary>Synchronous IProgress for deterministic progress assertions.</summary>
internal sealed class SyncProgress : IProgress<double>
{
    private readonly Action<double> _onReport;
    public SyncProgress(Action<double> onReport) => _onReport = onReport;
    public void Report(double value) => _onReport(value);
}
