using System.Text;
using CDiezMusic.Core.Tests;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* not a console */ }
        var offline = args.Contains("--offline") || args.Contains("--no-live");
        T.TempRoot = Path.Combine(Path.GetTempPath(), "ym-core-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(T.TempRoot);

        Console.WriteLine("CDiezMusic.Core self-tests");
        Console.WriteLine("Mode: " + (offline ? "offline only" : "offline + live (live soft-skips when no usable system proxy/network)"));
        Console.WriteLine("NO OAuth login is completed; no codes, tokens or signed URLs are printed or persisted by these tests.");
        Console.WriteLine();

        try
        {
            await T.Run("policy: read-only allowlist paths, methods and hosts", PolicyProxyTests.PolicyAllowlist);
            await T.Run("policy: telemetry/ads/engagement/wrong-method denied + URL fail-closed", PolicyProxyTests.PolicyDenied);
            await T.Run("proxy: WinINET parsing, scheme mapping, bypass, SOCKS, fail-closed", PolicyProxyTests.ProxyParsing);
            await T.Run("models: tolerant title/id/truncated parsing + cover URL helper", ModelStreamTests.TolerantParsing);
            await T.Run("models: authenticated feed rich titles + generatedPlaylists personalization", PersonalizationTests.FeedPersonalization);
            await T.Run("models: API sample files (album/artist/playlist/account/download-info/track)", ModelStreamTests.SampleFiles);
            await T.Run("demo: bundled Home/Search/Album/Artist/Playlist/Podcasts/Account", ModelStreamTests.DemoDataLoad);
            await T.Run("stream: MD5 vector, URL derivation, XML parsing", ModelStreamTests.StreamDerivation);
            await T.Run("client: stream chain on fake transport + audit redaction", ModelStreamTests.StreamFakeChain);
            await T.Run("library: roundtrip, toggle, lookups, change event, atomic write, corrupt file", LocalStorageTests.LocalLibraryRoundtrip);
            await T.Run("settings: defaults, roundtrip, normalization, corrupt file", LocalStorageTests.SettingsRoundtrip);
            await T.Run("state: last tab + playback snapshot roundtrip, atomic write, corrupt/normalization", SessionStateTests.StateStore);
            await T.Run("brand: legacy CDiez / YandexMusicWpf data copied once to CDiezMusic (migration)", SessionStateTests.LegacyMigration);
            await T.Run("export: safe Artist - Title names, unique destination copy, no overwrite", ExportTests.NamingAndCopy);
            await T.Run("offline: download index roundtrip, dedupe, removal, missing/corrupt fallbacks", OfflineStoreTests.Roundtrip);
            await T.Run("token: DPAPI/AES roundtrip, no plaintext, tamper rejection", LocalStorageTests.TokenStoreRoundtrip);
            await T.Run("client: audit log, minimal headers, token only when present", ClientFakeTests.AuditAndHeaders);
            await T.Run("client: images, stream download, progress, text download", ClientFakeTests.MediaAndDownload);
            await T.Run("privacy: blocked requests, header sanitization, redirect allowlist", ClientFakeTests.RedirectSanitizeAndBlock);
            await T.Run("oauth: device flow on fake transport (pending/token/errors), codes not logged", ClientFakeTests.OAuthFake);
            await T.Run("client: 401 clears token -> one anonymous retry; ValidateTokenAsync", ClientFakeTests.Token401Fallback);
            await T.Run("home: parallel partial load + offline demo fallback", ClientFakeTests.HomePartial);
            await T.Run("oauth: public client credentials extraction + env override (secret never printed)", CredentialTests.Credentials);
            await T.Run("optional: policy gating of sync, recommendations and listening endpoints", OptionalFeatureTests.PolicyGating);
            await T.Run("optional: opt-in settings defaults, dependencies and roundtrip", OptionalFeatureTests.SettingsDefaults);
            await T.Run("optional: server library/playlist sync + server-first like toggles", OptionalFeatureTests.ServerSyncAndPlaylists);
            await T.Run("optional: own playlist create/rename/delete + add/remove tracks, revision retry, own-only guard", OptionalFeatureTests.ServerPlaylistEditing);
            await T.Run("optional: anonymous/personal feed, similar tracks, play-audio + opt-in header gating", OptionalFeatureTests.RecommendationsAndListening);

            if (!offline) await LiveTests.RunAll();
            else T.Info("--offline: live network tests skipped");
        }
        finally
        {
            try { Directory.Delete(T.TempRoot, recursive: true); } catch { /* temp cleanup best effort */ }
        }

        Console.WriteLine();
        Console.WriteLine($"RESULT: {T.Passed} passed, {T.Failed} failed, {T.Skipped} skipped");
        if (T.Failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in T.Failures) Console.WriteLine(" - " + f);
        }
        return T.Failed == 0 ? 0 : 1;
    }
}
