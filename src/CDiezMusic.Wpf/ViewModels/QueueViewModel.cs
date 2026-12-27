using System.Collections.ObjectModel;
using System.Windows.Input;
using CDiezMusic.Wpf.Helpers;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class QueueViewModel : ObservableObject
{
    private readonly IShell _shell;
    public ObservableCollection<TrackItemViewModel> Tracks { get; } = new();
    public string ContextTitle { get; }
    public string Summary { get; }
    public bool HasTracks => Tracks.Count > 0;
    public bool IsEmpty => Tracks.Count == 0;
    public int QueueLength => Tracks.Count;
    public ICommand PlayAllCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand BackCommand { get; }

    public QueueViewModel(IShell shell)
    {
        _shell = shell;
        var player = shell.Player;
        var tracks = player.QueueTracks.ToList();
        ContextTitle = string.IsNullOrWhiteSpace(player.ContextTitle) ? "Playback queue" : player.ContextTitle!;
        long total = 0;
        for (int i = 0; i < tracks.Count; i++)
        {
            total += tracks[i].DurationMs ?? tracks[i].PreviewDurationMs ?? 0;
            Tracks.Add(new TrackItemViewModel(tracks[i], tracks, i, shell, ContextTitle));
        }
        Summary = tracks.Count == 0 ? "Nothing queued yet" : $"{Format.Tracks(tracks.Count)} · {Format.DurationLong(total)} · local queue only, never synced";
        PlayAllCommand = new RelayCommand(PlayAll, () => tracks.Count > 0);
        ShuffleCommand = new RelayCommand(Shuffle, () => tracks.Count > 0);
        BackCommand = new RelayCommand(() => _shell.GoBack());
    }

    private void PlayAll()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, 0, ContextTitle);
    }

    private void Shuffle()
    {
        var tracks = Tracks.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), ContextTitle, shuffle: true);
    }
}
