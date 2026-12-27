using System.IO;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.Services;

/// <summary>
/// Composition root for the WPF reconstruction. All network operations go through
/// the Core <see cref="YandexMusicClient"/> and its endpoint allowlist/privacy audit.
/// </summary>
public sealed class AppServices : IDisposable
{
    public SettingsStore SettingsStore { get; }
    public AppSettings Settings { get; private set; }
    /// <summary>Last sidebar tab and last playback snapshot (local only; no credentials).</summary>
    public AppStateStore StateStore { get; }
    public AppState State { get; private set; }
    public LocalLibrary Library { get; }
    public TokenStore TokenStore { get; }
    public YandexMusicClient Client { get; private set; }
    private readonly AuditLog _audit;
    public AuditLog Audit => _audit;
    public ThemeService Theme { get; } = new();
    public AudioPlayerService Audio { get; }
    public OfflineDownloadService Offline { get; }
    public string? Token { get; private set; }

    public string? AccountUid { get; private set; }
    public string? AccountLogin { get; private set; }
    public string? AccountName { get; private set; }
    public bool HasPlus { get; private set; }
    public bool HasMusicSubscription { get; private set; }
    public bool AccountStatusKnown { get; private set; }
    public string? AccountStatusError { get; private set; }

    public event Action? AccountChanged;
    public event Action? AuditChanged;
    public event Action? SettingsChanged;
    public event Action? ProxyChanged;
    public event Action? ServerFeaturesChanged;

    public bool IsSignedIn => !string.IsNullOrWhiteSpace(Token);
    /// <summary>True only when the opt-in server-sync switch is on AND a token is present.</summary>
    public bool ServerSyncActive => IsSignedIn && Settings.ServerSyncEnabled;
    /// <summary>True only when the recommendations opt-in is on AND a token is present.</summary>
    public bool RecommendationsActive => IsSignedIn && Settings.RecommendationsEnabled;
    /// <summary>True only when recommendations + listening-activity opt-ins are on AND a token is present.</summary>
    public bool ListeningActivityActive => IsSignedIn && Settings.RecommendationsEnabled && Settings.ListeningActivityEnabled;
    public bool AnyOptionalFeatureActive => ServerSyncActive || RecommendationsActive || ListeningActivityActive;
    public ServerSyncSummary? LastServerSync { get; private set; }
    public string? ServerSyncError { get; private set; }
    public bool IsSyncingServer { get; private set; }
    public string ProxyDescription => Client.Proxy.Description;
    public bool UsesSystemProxy => Client.Proxy.Mode == ProxyMode.System;
    public bool UsesProxy => Client.Proxy.UseProxy;
    private readonly SemaphoreSlim _serverGate = new(1, 1);

    public AppServices()
    {
        // First launch of the rebranded app: copy the legacy YandexMusicWpf data once so the
        // session, library, settings, window/playback state and audio cache survive the rename.
        Core.AppPaths.MigrateLegacyDataIfNeeded();
        UiPaths.EnsureDataDirectories();
        SettingsStore = new SettingsStore(Core.AppPaths.SettingsFile);
        Settings = SettingsStore.Load();
        StateStore = new AppStateStore(Core.AppPaths.StateFile);
        State = StateStore.Load();
        Library = new LocalLibrary(Core.AppPaths.LibraryFile);
        TokenStore = new TokenStore(Core.AppPaths.TokenFile);
        var proxy = ProxyResolver.Resolve(Settings.ProxyMode, Settings.CustomProxy);
        _audit = new AuditLog();
        var features = ServerFeatureAccess.FromSettings(Settings, signedIn: false);
        Client = new YandexMusicClient(proxy, _audit, features);
        Client.Token = TokenStore.LoadToken();
        Token = Client.Token;
        if (string.IsNullOrWhiteSpace(Token))
        {
            // Account-bound opt-ins can never remain active without a session.
            Settings.ServerSyncEnabled = false;
            Settings.ServerSyncInitialized = false;
            Settings.ListeningActivityEnabled = false;
            Settings.RecommendationsEnabled = false;
        }
        SyncFeatureAccess();
        Client.TokenChanged += OnClientTokenChanged;
        ImageService.Instance.FetchBytesAsync = (url, size, ct) => Client.GetImageBytesAsync(url, size, ct);
        _audit.EntryAdded += _ => AuditChanged?.Invoke();
        _audit.Changed += (_, _) => AuditChanged?.Invoke();
        Audio = new AudioPlayerService(this);
        Offline = new OfflineDownloadService(this);
        Offline.RegisterAll();
    }

    private void OnClientTokenChanged(string? token)
    {
        // The client clears an invalid token on 401. Keep local state consistent.
        if (!string.IsNullOrEmpty(token)) return;
        if (Token is null) return;
        Token = null;
        try { TokenStore.Clear(); } catch { }
        ApplyAccountStatus(null);
    }

    public void ApplyTheme(string requested)
    {
        Settings.Theme = requested is "Light" or "System" or "Dark" ? requested : "Dark";
        Theme.Apply(Settings.Theme);
        SaveSettings();
    }

    public bool IsDark => Theme.EffectiveTheme == "Dark";

    public async Task<bool> TryLoadAccountAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(Token))
        {
            ApplyAccountStatus(null);
            return true;
        }
        try
        {
            var status = await Client.GetAccountStatusAsync(ct).ConfigureAwait(true);
            if (!status.IsAuthenticated)
            {
                await SignOutAsync(clearLocalState: false).ConfigureAwait(true);
                return false;
            }
            ApplyAccountStatus(status);
            AccountStatusKnown = true;
            AccountStatusError = null;
            // With the user's opt-in, pull remote library changes at startup. The initial
            // merge (push local favorites first) runs only if a previous first sync did not finish.
            if (ServerSyncActive && !IsSyncingServer)
                _ = AutoSyncServerLibraryAsync();
            return true;
        }
        catch (YandexApiException ex) when (ex.StatusCode == 401)
        {
            await SignOutAsync(clearLocalState: false).ConfigureAwait(true);
            AccountStatusError = "Your Yandex session expired. Sign in again to unlock full tracks.";
            return false;
        }
        catch (Exception ex)
        {
            AccountStatusKnown = false;
            AccountStatusError = ex.Message;
            if (!string.IsNullOrEmpty(Token))
            {
                // Keep the encrypted token for the next attempt, but show a neutral signed-in state.
                AccountName ??= "Yandex account";
            }
            AccountChanged?.Invoke();
            return false;
        }
    }

    public void ApplyAccountStatus(AccountStatus? status)
    {
        if (status is { IsAuthenticated: true })
        {
            AccountUid = status.Account.Uid;
            AccountLogin = status.Account.Login;
            AccountName = status.DisplayName ?? status.Account.Login ?? "Yandex account";
            HasPlus = status.HasPlus || status.HasMusicSubscription;
            HasMusicSubscription = status.HasMusicSubscription || status.HasPlus;
            AccountStatusKnown = true;
            SyncFeatureAccess();
        }
        else
        {
            AccountUid = null;
            AccountLogin = null;
            AccountName = null;
            HasPlus = false;
            HasMusicSubscription = false;
            AccountStatusKnown = false;
            DisableOptionalFeaturesForSignedOut();
            SyncFeatureAccess();
        }
        AccountChanged?.Invoke();
    }

    public async Task<string?> ValidateAndStoreTokenAsync(string token, CancellationToken ct = default)
    {
        token = token.Trim();
        if (token.StartsWith("OAuth ", StringComparison.OrdinalIgnoreCase)) token = token[6..].Trim();
        if (string.IsNullOrWhiteSpace(token)) return "Paste a Yandex Music OAuth token.";
        var previous = Client.Token;
        try
        {
            Client.Token = token;
            var status = await Client.GetAccountStatusAsync(ct).ConfigureAwait(true);
            if (!status.IsAuthenticated)
            {
                Client.Token = previous;
                return "The token did not return a Yandex Music account. Check that it is a Music token.";
            }
            Token = token;
            TokenStore.SaveToken(token);
            ApplyAccountStatus(status);
            AccountStatusKnown = true;
            AccountStatusError = null;
            SaveSettings();
            return null;
        }
        catch (Exception ex)
        {
            Client.Token = previous;
            return ex is YandexApiException { StatusCode: 401 }
                ? "Yandex rejected this token. It may be expired or revoked."
                : ex.Message;
        }
    }

    public async Task CompleteDeviceLoginAsync(OAuthToken token, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token.AccessToken)) throw new InvalidOperationException("Empty OAuth token.");
        Token = token.AccessToken;
        Client.Token = token.AccessToken;
        TokenStore.SaveToken(token.AccessToken);
        try
        {
            var status = await Client.GetAccountStatusAsync(ct).ConfigureAwait(true);
            ApplyAccountStatus(status);
            AccountStatusKnown = status.IsAuthenticated;
        }
        catch (Exception ex)
        {
            AccountName = "Yandex account";
            AccountStatusError = ex.Message;
            AccountChanged?.Invoke();
        }
    }

    public async Task SignOutAsync(bool clearLocalState = false)
    {
        Token = null;
        Client.Token = null;
        try { TokenStore.Clear(); } catch { }
        ApplyAccountStatus(null);
        AccountStatusError = null;
        if (clearLocalState)
        {
            // Local likes are intentionally kept; they are local-only and never synced.
        }
        await Task.CompletedTask;
    }

    // =====================================================================
    // Optional server features (all off by default, explicit opt-in)
    // =====================================================================

    private void SyncFeatureAccess() => Client.Features.ApplyFromSettings(Settings, IsSignedIn);

    /// <summary>Account-bound opt-ins are automatically switched off when the session ends.</summary>
    private void DisableOptionalFeaturesForSignedOut()
    {
        var changed = Settings.ServerSyncEnabled || Settings.ServerSyncInitialized ||
                      Settings.RecommendationsEnabled || Settings.ListeningActivityEnabled;
        Settings.ServerSyncEnabled = false;
        Settings.ServerSyncInitialized = false;
        Settings.RecommendationsEnabled = false;
        Settings.ListeningActivityEnabled = false;
        LastServerSync = null;
        ServerSyncError = null;
        if (changed)
        {
            try { SettingsStore.Save(Settings); } catch { }
            try { ServerFeaturesChanged?.Invoke(); } catch { }
        }
    }

    private async Task<string> EnsureAccountUidAsync(CancellationToken ct)
    {
        if (!IsSignedIn) throw new YandexAuthException("Sign in to use optional server features.", "unauthorized", statusCode: 401);
        if (string.IsNullOrWhiteSpace(AccountUid))
        {
            await TryLoadAccountAsync(ct).ConfigureAwait(true);
        }
        if (string.IsNullOrWhiteSpace(AccountUid))
            throw new YandexAuthException("The signed-in account did not return a uid. Sign in again to use optional server features.", "not-authenticated");
        return AccountUid!;
    }

    /// <summary>
    /// Enable or disable the opt-in server library/playlist sync. Enabling performs the initial
    /// push of local favorites followed by a full server pull; if that first sync fails the
    /// switch is reverted so nothing is left half-on.
    /// </summary>
    public async Task<ServerSyncSummary?> SetServerSyncEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        if (!enabled)
        {
            var was = Settings.ServerSyncEnabled;
            Settings.ServerSyncEnabled = false;
            Settings.ServerSyncInitialized = false;
            LastServerSync = null;
            ServerSyncError = null;
            SyncFeatureAccess();
            if (was)
            {
                SaveSettings();
                ServerFeaturesChanged?.Invoke();
            }
            return null;
        }

        if (!IsSignedIn) throw new InvalidOperationException("Sign in to your Yandex account before enabling server sync.");
        await EnsureAccountUidAsync(ct).ConfigureAwait(true);

        if (!Settings.ServerSyncEnabled)
        {
            Settings.ServerSyncEnabled = true;
            Settings.ServerSyncInitialized = false;
            SyncFeatureAccess();
            SaveSettings();
            ServerFeaturesChanged?.Invoke();
        }

        try
        {
            return await SyncServerLibraryAsync(pushLocalFirst: !Settings.ServerSyncInitialized, ct).ConfigureAwait(true);
        }
        catch
        {
            Settings.ServerSyncEnabled = false;
            Settings.ServerSyncInitialized = false;
            LastServerSync = null;
            SyncFeatureAccess();
            SaveSettings();
            ServerFeaturesChanged?.Invoke();
            throw;
        }
    }

    /// <summary>Enable/disable the opt-in personalized recommendations (personal feed + similar tracks).</summary>
    public async Task SetRecommendationsEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        if (enabled && !IsSignedIn) throw new InvalidOperationException("Sign in to your Yandex account before enabling personalized recommendations.");
        var changed = false;
        if (!enabled)
        {
            if (Settings.RecommendationsEnabled || Settings.ListeningActivityEnabled) changed = true;
            Settings.RecommendationsEnabled = false;
            Settings.ListeningActivityEnabled = false;
        }
        else if (!Settings.RecommendationsEnabled)
        {
            Settings.RecommendationsEnabled = true;
            changed = true;
        }
        SyncFeatureAccess();
        if (changed)
        {
            SaveSettings();
            ServerFeaturesChanged?.Invoke();
        }
        await Task.CompletedTask;
    }

    /// <summary>Enable/disable minimal /play-audio reports. Requires recommendations and a session.</summary>
    public async Task SetListeningActivityEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        if (enabled)
        {
            if (!IsSignedIn) throw new InvalidOperationException("Sign in to share listening activity.");
            if (!Settings.RecommendationsEnabled)
                throw new InvalidOperationException("Enable personalized recommendations before sharing listening activity.");
        }
        if (Settings.ListeningActivityEnabled != enabled)
        {
            Settings.ListeningActivityEnabled = enabled;
            SyncFeatureAccess();
            SaveSettings();
            ServerFeaturesChanged?.Invoke();
        }
        await Task.CompletedTask;
    }

    /// <summary>
    /// Pull the server likes/playlists and replace the local favorite sets. On the very first
    /// sync (<paramref name="pushLocalFirst"/>) local favorites are uploaded first. Individual
    /// toggles afterwards are mirrored server-first by the Toggle* methods below.
    /// </summary>
    public async Task<ServerSyncSummary> SyncServerLibraryAsync(bool pushLocalFirst = false, CancellationToken ct = default)
    {
        if (!ServerSyncActive) throw new InvalidOperationException("Server sync is off. Enable it in Settings first.");
        await _serverGate.WaitAsync(ct).ConfigureAwait(true);
        IsSyncingServer = true;
        ServerSyncError = null;
        ServerFeaturesChanged?.Invoke();
        try
        {
            var uid = await EnsureAccountUidAsync(ct).ConfigureAwait(true);
            var service = new ServerSyncService(Client);
            var summary = await service.SyncAsync(uid, Library, pushLocalFirst, ct).ConfigureAwait(true);
            LastServerSync = summary;
            ServerSyncError = null;
            Settings.ServerSyncInitialized = true;
            SaveSettings();
            return summary;
        }
        catch (Exception ex)
        {
            ServerSyncError = ex.Message;
            throw;
        }
        finally
        {
            IsSyncingServer = false;
            _serverGate.Release();
            ServerFeaturesChanged?.Invoke();
        }
    }

    private async Task<T> RunServerMutationAsync<T>(Func<string, Task<T>> action, CancellationToken ct)
    {
        await _serverGate.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            var uid = await EnsureAccountUidAsync(ct).ConfigureAwait(true);
            var result = await action(uid).ConfigureAwait(true);
            ServerSyncError = null;
            return result;
        }
        catch (Exception ex)
        {
            ServerSyncError = ex.Message;
            throw;
        }
        finally
        {
            _serverGate.Release();
        }
    }

    private async Task AutoSyncServerLibraryAsync()
    {
        try
        {
            await SyncServerLibraryAsync(pushLocalFirst: !Settings.ServerSyncInitialized).ConfigureAwait(true);
        }
        catch
        {
            // SyncServerLibraryAsync records ServerSyncError and raises ServerFeaturesChanged;
            // startup should continue even if the opt-in sync is temporarily unreachable.
        }
    }

    /// <summary>Server-first like toggle. Without opt-in sync this is the original local-only toggle.</summary>
    public async Task<bool> ToggleTrackLikeAsync(Track track, CancellationToken ct = default)
    {
        if (!ServerSyncActive) return Library.ToggleTrackLike(track);
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).ToggleTrackSavedAsync(uid, Library, track, ct), ct).ConfigureAwait(true);
    }

    public async Task<bool> ToggleAlbumSaveAsync(Album album, CancellationToken ct = default)
    {
        if (!ServerSyncActive) return Library.ToggleAlbum(album);
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).ToggleAlbumSavedAsync(uid, Library, album, ct), ct).ConfigureAwait(true);
    }

    public async Task<bool> ToggleArtistSaveAsync(Artist artist, CancellationToken ct = default)
    {
        if (!ServerSyncActive) return Library.ToggleArtist(artist);
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).ToggleArtistSavedAsync(uid, Library, artist, ct), ct).ConfigureAwait(true);
    }

    public async Task<bool> TogglePlaylistSaveAsync(Playlist playlist, CancellationToken ct = default)
    {
        if (!ServerSyncActive) return Library.TogglePlaylist(playlist);
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).TogglePlaylistSavedAsync(uid, Library, playlist, ct), ct).ConfigureAwait(true);
    }

    // ------------------------------------------------------------------
    // Own-playlist editing: only available while the opt-in server sync is
    // active and signed in. Server-first; local library changes on success.
    // ------------------------------------------------------------------

    private void RequirePlaylistEditing()
    {
        if (!ServerSyncActive)
            throw new InvalidOperationException("Enable Server library & playlist sync in Settings and sign in to edit playlists.");
    }

    public async Task<Playlist> CreateServerPlaylistAsync(string title, string visibility = "private", CancellationToken ct = default)
    {
        RequirePlaylistEditing();
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).CreateOwnedPlaylistAsync(uid, Library, title, visibility, ct), ct).ConfigureAwait(true);
    }

    public async Task<bool> RenameServerPlaylistAsync(Playlist playlist, string title, CancellationToken ct = default)
    {
        RequirePlaylistEditing();
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).RenameOwnedPlaylistAsync(uid, Library, playlist, title, ct), ct).ConfigureAwait(true);
    }

    public async Task<bool> DeleteServerPlaylistAsync(Playlist playlist, CancellationToken ct = default)
    {
        RequirePlaylistEditing();
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).DeleteOwnedPlaylistAsync(uid, Library, playlist, ct), ct).ConfigureAwait(true);
    }

    /// <summary>Append a track to an own playlist. Returns false when it is already in that playlist.</summary>
    public async Task<bool> AddTrackToServerPlaylistAsync(Playlist playlist, Track track, CancellationToken ct = default)
    {
        RequirePlaylistEditing();
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).AddTrackToOwnedPlaylistAsync(uid, Library, playlist, track, ct), ct).ConfigureAwait(true);
    }

    /// <summary>Remove a track from an own playlist. Returns false when it was not found on the fresh server copy.</summary>
    public async Task<bool> RemoveTrackFromServerPlaylistAsync(Playlist playlist, Track track, CancellationToken ct = default)
    {
        RequirePlaylistEditing();
        return await RunServerMutationAsync(uid => new ServerSyncService(Client).RemoveTrackFromOwnedPlaylistAsync(uid, Library, playlist, track, ct), ct).ConfigureAwait(true);
    }

    /// <summary>
    /// Send one compact playback report if the listening-activity opt-in is active. Failures
    /// are swallowed so playback is never interrupted; returns false when skipped or failed.
    /// </summary>
    public async Task<bool> ReportPlaybackAsync(PlaybackReport report, CancellationToken ct = default)
    {
        if (!ListeningActivityActive) return false;
        if (string.IsNullOrWhiteSpace(report.Uid)) report.Uid = AccountUid;
        if (string.IsNullOrWhiteSpace(report.Uid)) return false;
        try
        {
            return await Client.ReportPlaybackAsync(report, ct).ConfigureAwait(true);
        }
        catch
        {
            return false;
        }
    }

    public void UpdateProxy(ProxyMode mode, string? customProxy)
    {
        Settings.ProxyMode = mode;
        Settings.CustomProxy = string.IsNullOrWhiteSpace(customProxy) ? null : customProxy.Trim();
        var proxy = ProxyResolver.Resolve(Settings.ProxyMode, Settings.CustomProxy);
        RebuildClient(proxy);
        SaveSettings();
        ProxyChanged?.Invoke();
    }

    private void RebuildClient(ProxyInfo proxy)
    {
        var old = Client;
        var token = Token;
        var features = ServerFeatureAccess.FromSettings(Settings, IsSignedIn);
        var client = new YandexMusicClient(proxy, _audit, features);
        client.Token = token;
        client.TokenChanged += OnClientTokenChanged;
        Client = client;
        ImageService.Instance.FetchBytesAsync = (url, size, ct) => Client.GetImageBytesAsync(url, size, ct);
        try { old.Dispose(); } catch { }
        AuditChanged?.Invoke();
    }

    public Task RebuildForThemeAsync(string theme)
    {
        ApplyTheme(theme);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Pick the destination folder for "Export all" / single-track export. Remembers the last folder.
    /// YM_EXPORT_DIR overrides the dialog (automation/tests); otherwise a native folder picker is shown.
    /// </summary>
    public string? PickExportFolder()
    {
        var forced = Environment.GetEnvironmentVariable("YM_EXPORT_DIR");
        if (!string.IsNullOrWhiteSpace(forced))
        {
            try
            {
                var full = Path.GetFullPath(forced.Trim());
                Directory.CreateDirectory(full);
                Settings.ExportDirectory = full;
                SaveSettings();
                return full;
            }
            catch
            {
                // fall through to the interactive dialog
            }
        }
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Export music to folder", Multiselect = false };
        var initial = Settings.ExportDirectory;
        if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial)) dialog.InitialDirectory = initial;
        else
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (!string.IsNullOrWhiteSpace(music) && Directory.Exists(music)) dialog.InitialDirectory = music;
        }
        if (dialog.ShowDialog(System.Windows.Application.Current?.MainWindow) != true) return null;
        Settings.ExportDirectory = dialog.FolderName;
        SaveSettings();
        return dialog.FolderName;
    }

    /// <summary>
    /// Export the audio that this client can already play for <paramref name="track"/>: a cached file
    /// when present, otherwise the same stream resolution used by playback (full when the account may
    /// play it, preview otherwise). The source bytes are copied unchanged to a unique, sanitized
    /// "Artist - Title.ext" file in <paramref name="directory"/>. Never overwrites existing files.
    /// </summary>
    public async Task<TrackExportResult> ExportTrackAsync(Track track, string directory, CancellationToken ct = default)
    {
        if (track is null) throw new ArgumentNullException(nameof(track));
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Destination folder is required.", nameof(directory));
        Directory.CreateDirectory(directory);
        var (source, preview) = await Audio.GetExportSourceAsync(track, ct).ConfigureAwait(true);
        var extension = Path.GetExtension(source);
        if (string.IsNullOrWhiteSpace(extension)) extension = ".mp3";
        var fileName = ExportNaming.BuildFileName(track, extension);
        var destination = ExportNaming.CopyToUniqueFile(source, directory, fileName);
        return new TrackExportResult { FilePath = destination, Preview = preview };
    }

    public void ClearImageCache()
    {
        _ = ImageService.Instance.ClearAsync();
    }

    public void SaveSettings()
    {
        try { SettingsStore.Save(Settings); } catch { }
        SettingsChanged?.Invoke();
    }

    /// <summary>Persist the current last-tab/playback snapshot. Failures never break playback or closing.</summary>
    public void SaveState()
    {
        try { StateStore.Save(State); } catch { }
    }

    public void SaveOnClose()
    {
        try
        {
            Settings.Volume = Math.Clamp(Audio.Volume, 0, 1);
            SettingsStore.Save(Settings);
            SaveState();
        }
        catch { }
    }

    public void Dispose()
    {
        try { SaveOnClose(); } catch { }
        Audio.Dispose();
        try { Client.Dispose(); } catch { }
    }
}
