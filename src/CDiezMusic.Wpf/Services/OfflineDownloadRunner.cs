using CDiezMusic.Core;
using CDiezMusic.Wpf.ViewModels;

namespace CDiezMusic.Wpf.Services;

/// <summary>Sequential bulk offline download with toast progress and a final saved/already/failed summary.</summary>
public static class OfflineDownloadRunner
{
    public static async Task DownloadAsync(IShell shell, IReadOnlyList<Track> tracks)
    {
        if (tracks.Count == 0) return;
        if (!shell.IsSignedIn)
        {
            shell.ShowToast("Sign in to an account that can play full tracks to download for offline listening.");
            return;
        }
        int saved = 0, already = 0, failed = 0;
        for (var i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            if (shell.Services.Offline.IsOffline(track.Id)) { already++; continue; }
            shell.ShowToast($"Downloading for offline {i + 1}/{tracks.Count}: {track.ArtistsText} — {track.TitleWithVersion}");
            try
            {
                var added = await shell.Services.Offline.DownloadAsync(track).ConfigureAwait(true);
                if (added) saved++; else already++;
            }
            catch
            {
                failed++;
            }
        }
        OfflineStateBus.NotifyAll();
        shell.ShowToast($"Offline: saved {saved}, already {already}, failed {failed} of {tracks.Count}");
        shell.RefreshCurrentPage();
    }
}
