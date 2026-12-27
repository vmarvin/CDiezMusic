using System.Text.Json.Serialization;

namespace CDiezMusic.Core;

/// <summary>Response of <c>POST https://oauth.yandex.ru/device/code</c>. Codes are secret-ish: never log them.</summary>
public sealed class DeviceCodeResponse
{
    [JsonPropertyName("device_code")] public string DeviceCode { get; set; } = "";
    [JsonPropertyName("user_code")] public string UserCode { get; set; } = "";
    [JsonPropertyName("verification_url")] public string VerificationUrl { get; set; } = "";
    [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; } = 300;
    [JsonPropertyName("interval")] public int Interval { get; set; } = 5;

    /// <summary>Redacted: never prints device_code/user_code.</summary>
    public override string ToString() =>
        $"DeviceCodeResponse {{ VerificationUrl = {VerificationUrl}, ExpiresIn = {ExpiresIn}, Interval = {Interval}, UserCode = [redacted], DeviceCode = [redacted] }}";
}

/// <summary>OAuth token response. <see cref="AccessToken"/> is a secret: never log it.</summary>
public sealed class OAuthToken
{
    [JsonPropertyName("access_token")] public string AccessToken { get; set; } = "";
    [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
    [JsonPropertyName("expires_in")] public long? ExpiresIn { get; set; }
    [JsonPropertyName("token_type")] public string? TokenType { get; set; }
    public DateTimeOffset ObtainedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore] public DateTimeOffset? ExpiresAt => ExpiresIn is > 0 ? ObtainedAt.AddSeconds(ExpiresIn.Value) : null;

    public override string ToString() =>
        $"OAuthToken {{ AccessToken = [redacted], RefreshToken = {(RefreshToken != null ? "[redacted]" : "null")}, ExpiresIn = {ExpiresIn}, TokenType = {TokenType} }}";
}

/// <summary>
/// Resolves the public OAuth client credentials used for Device Flow.
/// Defaults are the public Android Music client pair from the open-source reference
/// (extracted programmatically, see OAuthDefaults.g.cs). Environment variables
/// <c>YM_OAUTH_CLIENT_ID</c> / <c>YM_OAUTH_CLIENT_SECRET</c> override them.
/// The secret is never printed or logged.
/// </summary>
public static class OAuthCredentials
{
    public const string DeviceName = "CDiezMusic";
    public const string DeviceIdAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public static string ClientId
    {
        get
        {
            var v = Environment.GetEnvironmentVariable("YM_OAUTH_CLIENT_ID");
            return string.IsNullOrWhiteSpace(v) ? OAuthDefaults.ClientId : v.Trim();
        }
    }

    internal static string ClientSecret
    {
        get
        {
            var v = Environment.GetEnvironmentVariable("YM_OAUTH_CLIENT_SECRET");
            return string.IsNullOrWhiteSpace(v) ? OAuthDefaults.ClientSecret : v.Trim();
        }
    }

    /// <summary>True when environment variables override the built-in public pair.</summary>
    public static bool IsEnvironmentOverride =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("YM_OAUTH_CLIENT_ID")) ||
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("YM_OAUTH_CLIENT_SECRET"));
}

/// <summary>Default on-disk locations for C-Diez Music local data (under %LocalAppData%/CDiezMusic).</summary>
public static class AppPaths
{
    public const string FolderName = "CDiezMusic";
    /// <summary>Previous C-Diez data directory (v2.x), preferred source for the one-time migration copy.</summary>
    public const string PreviousFolderName = "CDiez";
    /// <summary>Original pre-rebrand data directory; fallback migration source if no CDiez folder exists.</summary>
    public const string LegacyFolderName = "YandexMusicWpf";

    public static string DataDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
            return Path.Combine(root, FolderName);
        }
    }

    public static string LegacyDataDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
            return Path.Combine(root, LegacyFolderName);
        }
    }

    public static string PreviousDataDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
            return Path.Combine(root, PreviousFolderName);
        }
    }

    /// <summary>
    /// One-time, non-destructive migration into %LocalAppData%\CDiezMusic when the new directory is
    /// missing/empty. Source preference: previous C-Diez data dir %LocalAppData%\CDiez (v2.x), then
    /// the pre-rebrand %LocalAppData%\YandexMusicWpf. Copies settings, library, encrypted session,
    /// state.json and cache; logs are not copied and source directories are left untouched.
    /// Skipped when YM_DATA_DIR is set (isolated/portable runs); YM_LEGACY_DATA_DIR overrides the source.
    /// Returns true when a migration copy was performed.
    /// </summary>
    public static bool MigrateLegacyDataIfNeeded(string? legacyDirectory = null, string? targetDirectory = null)
    {
        try
        {
            // Optional overrides used for isolated migration tests / portable runs:
            //   YM_LEGACY_DATA_DIR=<old data dir>  YM_DATA_DIR=<new target dir>
            var legacyOverride = Environment.GetEnvironmentVariable("YM_LEGACY_DATA_DIR");
            legacyDirectory ??= string.IsNullOrWhiteSpace(legacyOverride) ? null : legacyOverride.Trim();
            var resolved = Environment.GetEnvironmentVariable("YM_DATA_DIR");
            var targetOverride = string.IsNullOrWhiteSpace(resolved) ? null : Path.GetFullPath(resolved);
            var explicitPaths = legacyDirectory is not null || targetDirectory is not null;
            if (!explicitPaths && targetOverride is not null) return false;
            var target = targetDirectory ?? targetOverride ?? DataDirectory;
            var legacy = legacyDirectory ?? (Directory.Exists(PreviousDataDirectory) ? PreviousDataDirectory : LegacyDataDirectory);
            if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) return false;
            if (!Directory.Exists(legacy)) return false;
            Directory.CreateDirectory(target);
            foreach (var name in new[] { "settings.json", "library.json", "session.dat", "state.json" })
            {
                var source = Path.Combine(legacy, name);
                if (File.Exists(source)) File.Copy(source, Path.Combine(target, name), overwrite: true);
            }
            var legacyCache = Path.Combine(legacy, "cache");
            if (Directory.Exists(legacyCache)) CopyDirectory(legacyCache, Path.Combine(target, "cache"));
            return true;
        }
        catch
        {
            // Migration is best-effort; the app still starts with defaults if a copy fails.
            return false;
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(target, relative));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var destination = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    /// <summary>Overridable root for tests/portable runs (YM_DATA_DIR). Defaults to <see cref="DataDirectory"/>.</summary>
    public static string ResolvedDataDirectory
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("YM_DATA_DIR");
            return string.IsNullOrWhiteSpace(env) ? DataDirectory : env;
        }
    }

    public static string LibraryFile => Path.Combine(ResolvedDataDirectory, "library.json");
    public static string SettingsFile => Path.Combine(ResolvedDataDirectory, "settings.json");
    public static string StateFile => Path.Combine(ResolvedDataDirectory, "state.json");
    public static string TokenFile => Path.Combine(ResolvedDataDirectory, "session.dat");
    public static string CacheDirectory => Path.Combine(ResolvedDataDirectory, "cache");
    /// <summary>App-managed offline downloads (audio files + index.json); never evicted with the cache.</summary>
    public static string OfflineDirectory => Path.Combine(ResolvedDataDirectory, "offline");
}
