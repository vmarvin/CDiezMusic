using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Input;
using Microsoft.Win32;
using CDiezMusic.Core;

namespace CDiezMusic.Wpf.ViewModels;

public sealed class MyFilesViewModel : ObservableObject
{
    private readonly IShell _shell;
    public ObservableCollection<TrackItemViewModel> Files { get; } = new();
    public bool IsEmpty => Files.Count == 0;
    public bool HasFiles => Files.Count > 0;
    public string Summary => Files.Count == 0
        ? "Add audio files from this computer. Everything stays local."
        : $"{Files.Count} local {(Files.Count == 1 ? "file" : "files")} · played from disk · metadata is never sent to Yandex";
    public ICommand AddFilesCommand { get; }
    public ICommand PlayAllCommand { get; }
    public ICommand ShuffleCommand { get; }
    public ICommand ClearListCommand { get; }

    public MyFilesViewModel(IShell shell)
    {
        _shell = shell;
        AddFilesCommand = new RelayCommand(AddFiles);
        PlayAllCommand = new RelayCommand(PlayAll, () => Files.Count > 0);
        ShuffleCommand = new RelayCommand(Shuffle, () => Files.Count > 0);
        ClearListCommand = new RelayCommand(ClearList, () => Files.Count > 0);
        Reload();
    }

    private void Reload()
    {
        Files.Clear();
        var locals = _shell.Services.Library.LocalAudioFiles.Where(f => f.Exists).ToList();
        var tracks = new List<Track>();
        foreach (var file in locals)
        {
            var id = "local:" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(file.FilePath))).ToLowerInvariant()[..16];
            var title = file.DisplayTitle;
            var track = new Track
            {
                Id = id,
                Title = title,
                Artists = new List<Artist> { new() { Id = "local", Name = string.IsNullOrWhiteSpace(file.Artist) ? "Local file" : file.Artist! } },
                DurationMs = file.DurationMs,
                PreviewDurationMs = 0,
                Available = true,
                Type = "local"
            };
            _shell.Services.Audio.RegisterLocalFile(id, file.FilePath);
            tracks.Add(track);
        }
        for (int i = 0; i < tracks.Count; i++)
            Files.Add(new TrackItemViewModel(tracks[i], tracks, i, _shell, "My files"));
        OnPropertiesChanged(nameof(IsEmpty), nameof(HasFiles), nameof(Summary));
        if (PlayAllCommand is RelayCommand p) p.RaiseCanExecuteChanged();
        if (ShuffleCommand is RelayCommand s) s.RaiseCanExecuteChanged();
        if (ClearListCommand is RelayCommand c) c.RaiseCanExecuteChanged();
    }

    private void AddFiles()
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Title = "Add music from this computer",
            Filter = "Audio files|*.mp3;*.flac;*.wav;*.m4a;*.aac;*.wma;*.ogg;*.opus|All files|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        int added = 0;
        foreach (var path in dialog.FileNames)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
                var before = _shell.Services.Library.LocalAudioFiles.Any(f => string.Equals(f.FilePath, path, StringComparison.OrdinalIgnoreCase));
                if (before) continue;
                _shell.Services.Library.AddLocalAudioFile(path);
                added++;
            }
            catch { }
        }
        Reload();
        _shell.ShowToast(added == 0 ? "No new files were added" : $"{added} local {(added == 1 ? "file" : "files")} added — nothing is uploaded");
    }

    private void PlayAll()
    {
        var tracks = Files.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, 0, "My files");
    }

    private void Shuffle()
    {
        var tracks = Files.Select(t => t.Track).ToList();
        if (tracks.Count > 0) _shell.PlayQueue(tracks, Random.Shared.Next(tracks.Count), "My files", shuffle: true);
    }

    private void ClearList()
    {
        foreach (var file in _shell.Services.Library.LocalAudioFiles.ToList())
        {
            try { _shell.Services.Library.RemoveLocalAudioFile(file.FilePath); } catch { }
        }
        Reload();
        _shell.ShowToast("Local list cleared — original files on disk were not touched");
    }
}
