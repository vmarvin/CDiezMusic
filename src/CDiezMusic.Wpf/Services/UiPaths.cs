using System.IO;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.Services;

public static class UiPaths
{
    /// <summary>
    /// WPF-side data root. Uses the same resolved path as Core so that YM_DATA_DIR and
    /// portable/isolated runs cover settings, library, token, covers and audio consistently.
    /// </summary>
    public static string DataDirectory => AppPaths.ResolvedDataDirectory;

    public static string CacheDirectory => Path.Combine(DataDirectory, "cache");
    public static string AudioCacheDirectory => Path.Combine(CacheDirectory, "audio");
    public static string DemoDirectory => Path.Combine(AppContext.BaseDirectory, "Demo");

    public static void EnsureDataDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(AudioCacheDirectory);
        Directory.CreateDirectory(Path.Combine(CacheDirectory, "images"));
    }
}
