using CDiezMusic.Core;
using CDiezMusic.Wpf.ViewModels;

namespace CDiezMusic.Wpf.Services;

/// <summary>Sequentially exports tracks to one folder chosen once, reporting progress via the shell toast.</summary>
public static class ExportBatchRunner
{
    public static async Task ExportAsync(IShell shell, IReadOnlyList<Track> tracks)
    {
        if (tracks.Count == 0) return;
        var folder = shell.Services.PickExportFolder();
        if (string.IsNullOrWhiteSpace(folder)) return;
        int done = 0, previews = 0, failed = 0;
        for (var i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            shell.ShowToast($"Exporting {i + 1}/{tracks.Count}: {track.ArtistsText} — {track.TitleWithVersion}");
            try
            {
                var result = await shell.Services.ExportTrackAsync(track, folder).ConfigureAwait(true);
                done++;
                if (result.Preview) previews++;
            }
            catch
            {
                failed++;
            }
        }
        var message = $"Exported {done} of {tracks.Count} track{(tracks.Count == 1 ? "" : "s")} to {folder}";
        if (previews > 0) message += $" · {previews} preview{(previews == 1 ? "" : "s")}";
        if (failed > 0) message += $" · {failed} failed";
        shell.ShowToast(message);
    }
}
