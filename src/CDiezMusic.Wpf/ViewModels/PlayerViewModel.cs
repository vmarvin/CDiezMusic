using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.ViewModels;

public enum RepeatMode { Off, All, One }

/// <summary>Bottom player: queue, transport, repeat/shuffle, volume and seek.</summary>
public sealed class PlayerViewModel : ObservableObject
{
    private readonly IShell _shell;
    private readonly AudioPlayerService _audio;
    private readonly List<Track> _queue = new();
    private readonly List<int> _order = new();
    private int _index = -1;
    private int _orderPos = -1;
    private string? _contextTitle;
    private bool _shuffle;
    private RepeatMode _repeat = RepeatMode.Off;

    private bool _hasTrack;
    private bool _isPlaying;
    private bool _isLoading;
    private bool _isPreview;
    private double _positionSeconds;
    private double _durationSeconds;
    private bool _suppressSeek;
    private double _volume = 80;
    private double _lastAudibleVolume = 80;
    private string _titleText = "Nothing playing";
    private string _artistText = "Choose a track to start listening";
    private string? _coverUrl;
    private readonly ObservableCollection<TrackItemViewModel> _similarTracks = new();
    private readonly Dictionary<string, List<Track>> _similarCache = new();
    private CancellationTokenSource? _similarCts;
    private string? _similarTrackId;
    private bool _isLoadingSimilar;
    private bool _hasSimilarTracks;
    private string _similarError = "";
    private PlaySession? _activeSession;
    private double _lastKnownPositionSeconds;
    private bool _isRestoringPlayback;
    private DateTimeOffset _lastPlaybackStateSaveUtc = DateTimeOffset.MinValue;
    private int _playbackEpoch;

    private sealed class PlaySession
    {
        public Track Track { get; init; } = null!;
        public string? AlbumId { get; init; }
        public DateTimeOffset StartedAt { get; init; }
    }

    public string TitleText { get => _titleText; private set => SetProperty(ref _titleText, value); }
    public string ArtistText { get => _artistText; private set => SetProperty(ref _artistText, value); }
    public string? CoverUrl { get => _coverUrl; private set => SetProperty(ref _coverUrl, value); }
    public ObservableCollection<TrackItemViewModel> SimilarTracks => _similarTracks;
    public bool HasSimilarTracks { get => _hasSimilarTracks; private set { if (SetProperty(ref _hasSimilarTracks, value)) OnPropertyChanged(nameof(ShowSimilarSection)); } }
    public bool IsLoadingSimilar { get => _isLoadingSimilar; private set { if (SetProperty(ref _isLoadingSimilar, value)) OnPropertyChanged(nameof(ShowSimilarSection)); } }
    public string SimilarError { get => _similarError; private set { if (SetProperty(ref _similarError, value)) OnPropertiesChanged(nameof(ShowSimilarSection), nameof(HasSimilarError)); } }
    public bool HasSimilarError => !string.IsNullOrWhiteSpace(_similarError);
    public bool ShowSimilarSection => HasTrack && _shell.Services.RecommendationsActive && (IsLoadingSimilar || HasSimilarTracks || HasSimilarError);
    public bool HasTrack { get => _hasTrack; private set { if (SetProperty(ref _hasTrack, value)) { OnPropertiesChanged(nameof(PlayPauseTooltip), nameof(SeekTooltip)); RaiseTransport(); } } }
    public bool IsPlaying { get => _isPlaying; private set { if (SetProperty(ref _isPlaying, value)) { OnPropertiesChanged(nameof(PlayPauseTooltip)); RaiseTransport(); } } }
    public bool IsLoading { get => _isLoading; private set { if (SetProperty(ref _isLoading, value)) { OnPropertiesChanged(nameof(LoadingText)); } } }
    public bool IsPreview { get => _isPreview; private set => SetProperty(ref _isPreview, value); }
    public string LoadingText => IsLoading ? "Loading…" : "";
    public string PlayPauseTooltip => IsPlaying ? "Pause" : "Play";
    public string SeekTooltip => HasTrack ? $"{Format.Duration(_positionSeconds * 1000)} / {Format.Duration(_durationSeconds * 1000)}" : "";

    public double PositionSeconds
    {
        get => _positionSeconds;
        set
        {
            if (!SetProperty(ref _positionSeconds, value)) return;
            OnPropertyChanged(nameof(TimeText));
            OnPropertyChanged(nameof(SeekTooltip));
            if (!_suppressSeek && _audio.HasTrack && !_audio.IsLoading)
            {
                _audio.Seek(TimeSpan.FromSeconds(value));
                _lastKnownPositionSeconds = value;
            }
        }
    }

    public double DurationSeconds
    {
        get => _durationSeconds;
        private set
        {
            if (SetProperty(ref _durationSeconds, Math.Max(0, value)))
            {
                OnPropertyChanged(nameof(TimeText));
                OnPropertyChanged(nameof(SeekTooltip));
            }
        }
    }

    public string TimeText => HasTrack
        ? $"{Format.Duration(_positionSeconds * 1000)} / {Format.Duration(_durationSeconds * 1000)}"
        : "";

    public double Volume
    {
        get => _volume;
        set
        {
            var v = Math.Clamp(value, 0, 100);
            if (!SetProperty(ref _volume, v)) return;
            if (v > 0.5) _lastAudibleVolume = v;
            _audio.SetVolume(v / 100.0);
            OnPropertiesChanged(nameof(IsMuted), nameof(VolumeTooltip), nameof(MuteTooltip));
            _shell.Services.Settings.Volume = v / 100.0;
        }
    }

    public bool IsMuted => Volume <= 0.5;
    public string VolumeTooltip => $"Volume {Math.Round(Volume):0}%";
    public string MuteTooltip => IsMuted ? "Unmute" : "Mute";

    public bool IsRepeatOn => _repeat != RepeatMode.Off;
    public bool IsRepeatOne => _repeat == RepeatMode.One;
    public string RepeatTooltip => _repeat switch
    {
        RepeatMode.One => "Repeat track",
        RepeatMode.All => "Repeat playlist",
        _ => "Repeat off"
    };
    public bool IsShuffleOn => _shuffle;
    public string ShuffleTooltip => _shuffle ? "Shuffle on" : "Shuffle off";

    public bool CanGoNext => _queue.Count > 0 && (_repeat == RepeatMode.All || _orderPos < _order.Count - 1);
    public bool CanGoPrevious => _queue.Count > 0 && (_repeat == RepeatMode.All || _orderPos > 0);
    public bool CanTogglePlay => HasTrack && !IsLoading;

    public bool IsLiked => _audio.CurrentTrack is { } t && _shell.Services.Library.IsTrackLiked(t.Id);
    public string LikeTooltip => IsLiked ? "Remove from my music" : "Add to my music";
    public string QueueTooltip => _contextTitle is null ? $"Playback queue ({_queue.Count})" : $"Playback queue — {_contextTitle} ({_queue.Count})";

    public IReadOnlyList<Track> QueueTracks => _queue;
    public int CurrentIndex => _index;
    public string? ContextTitle => _contextTitle;
    public Track? CurrentTrack => _audio.CurrentTrack;
    public bool Shuffle => _shuffle;
    public RepeatMode Repeat => _repeat;

    public ICommand PlayPauseCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand ToggleRepeatCommand { get; }
    public ICommand ToggleShuffleCommand { get; }
    public ICommand ToggleLikeCommand { get; }
    public ICommand ToggleMuteCommand { get; }
    public ICommand OpenQueueCommand { get; }
    public ICommand OpenNowPlayingCommand { get; }
    public ICommand OpenAlbumCommand { get; }
    public ICommand OpenArtistCommand { get; }

    public PlayerViewModel(IShell shell)
    {
        _shell = shell;
        _audio = shell.Services.Audio;
        _volume = Math.Clamp(shell.Services.Settings.Volume <= 0 ? 0.8 : shell.Services.Settings.Volume, 0, 1) * 100;
        _lastAudibleVolume = _volume > 0.5 ? _volume : 80;
        _audio.SetVolume(_volume / 100.0);
        _audio.StateChanged += OnAudioStateChanged;
        _audio.TrackChanged += OnAudioTrackChanged;
        _audio.Completed += OnAudioCompleted;
        _audio.PlaybackFailed += OnAudioPlaybackFailed;
        _shell.Services.Library.Changed += OnLibraryChanged;
        _shell.Services.ServerFeaturesChanged += OnServerFeaturesChanged;

        PlayPauseCommand = new AsyncRelayCommand(TogglePlayPauseAsync, () => CanTogglePlay, OnCommandError);
        NextCommand = new AsyncRelayCommand(() => NextAsync(false), () => CanGoNext, OnCommandError);
        PreviousCommand = new AsyncRelayCommand(PreviousAsync, () => CanGoPrevious, OnCommandError);
        ToggleRepeatCommand = new RelayCommand(ToggleRepeat);
        ToggleShuffleCommand = new RelayCommand(ToggleShuffle);
        ToggleLikeCommand = new RelayCommand(ToggleLike, () => HasTrack);
        ToggleMuteCommand = new RelayCommand(ToggleMute);
        OpenQueueCommand = new RelayCommand(() => _shell.OpenQueue());
        OpenNowPlayingCommand = new RelayCommand(() => _shell.OpenNowPlaying(), () => HasTrack);
        OpenAlbumCommand = new RelayCommand(OpenAlbum, () => CurrentTrack?.Albums.FirstOrDefault() is not null);
        OpenArtistCommand = new RelayCommand(OpenArtist, () => CurrentTrack?.Artists.FirstOrDefault() is not null);
        SyncFromAudio();
    }

    /// <summary>
    /// Restore the last queue, current track and position as a PAUSED player, using only the
    /// local audio cache (no network at startup). The sidebar tab is restored separately by
    /// MainViewModel. Safe to call once during startup; a no-op if the user already started
    /// playback or there is no saved snapshot.
    /// </summary>
    public async Task RestoreLastPlaybackAsync()
    {
        if (_queue.Count > 0 || _audio.HasTrack) return;
        var snapshot = _shell.Services.State.Playback;
        if (snapshot is null || !snapshot.HasQueue || snapshot.Queue.Any(t => t is null)) return;

        var restoreEpoch = ++_playbackEpoch;
        _isRestoringPlayback = true;
        try
        {
            _queue.Clear();
            _queue.AddRange(snapshot.Queue);
            _index = snapshot.Index;
            _contextTitle = snapshot.ContextTitle;
            _shuffle = snapshot.Shuffle;

            var orderValid = snapshot.Order.Count == _queue.Count
                && snapshot.OrderPosition >= 0
                && snapshot.OrderPosition < snapshot.Order.Count
                && snapshot.Order[snapshot.OrderPosition] == _index
                && snapshot.Order.All(i => i >= 0 && i < _queue.Count)
                && snapshot.Order.Distinct().Count() == _queue.Count;
            _order.Clear();
            if (orderValid)
            {
                _order.AddRange(snapshot.Order);
                _orderPos = snapshot.OrderPosition;
            }
            else
            {
                RebuildOrder(_index, keepCurrentInPlace: true);
            }
            _repeat = Enum.TryParse<RepeatMode>(snapshot.RepeatMode, ignoreCase: true, out var repeat) && Enum.IsDefined(repeat)
                ? repeat
                : RepeatMode.Off;

            RegisterLocalFilesForRestore();
            var track = _queue[_index];
            var ok = await _audio.RestorePausedAsync(track, snapshot.PositionSeconds).ConfigureAwait(true);
            if (restoreEpoch != _playbackEpoch) return; // the user started something else while the cache was opening
            if (!ok)
            {
                _queue.Clear();
                _order.Clear();
                _index = -1;
                _orderPos = -1;
                _contextTitle = null;
                _audio.ClearCurrent();
                SyncFromAudio();
                return;
            }

            _lastKnownPositionSeconds = _audio.Position.TotalSeconds;
            SyncFromAudio();
            OnPropertiesChanged(nameof(QueueTooltip), nameof(IsShuffleOn), nameof(ShuffleTooltip),
                nameof(IsRepeatOn), nameof(IsRepeatOne), nameof(RepeatTooltip));
            RaiseTransport();
        }
        catch
        {
            // Restoring must never break startup. Keep the saved state for the next launch.
        }
        finally
        {
            _isRestoringPlayback = false;
        }
    }

    /// <summary>
    /// Persist the last playback session (queue, current index, shuffle order, repeat mode,
    /// context and position). Called on track/queue/toggle changes, periodically while
    /// playing (throttled) and on window close. No-op when there is no current queue.
    /// </summary>
    public void SavePlaybackState()
    {
        try
        {
            if (_queue.Count == 0 || _index < 0 || _index >= _queue.Count) return;
            var current = _queue[_index];
            var sameTrack = _audio.HasTrack && string.Equals(_audio.CurrentTrack?.Id, current.Id, StringComparison.Ordinal);
            var pos = sameTrack ? _audio.Position.TotalSeconds : _lastKnownPositionSeconds;
            if (double.IsNaN(pos) || double.IsInfinity(pos) || pos < 0) pos = 0;
            var duration = sameTrack && _audio.Duration.TotalSeconds > 0
                ? _audio.Duration.TotalSeconds
                : (_durationSeconds > 0 ? _durationSeconds : (current.DurationMs ?? 0) / 1000.0);

            var playback = _shell.Services.State.Playback ??= new PlaybackSnapshot();
            playback.Queue = _queue.ToList();
            playback.Index = _index;
            playback.Order = _order.ToList();
            playback.OrderPosition = _orderPos;
            playback.Shuffle = _shuffle;
            playback.RepeatMode = _repeat.ToString();
            playback.ContextTitle = _contextTitle;
            playback.CurrentTrackId = current.Id;
            playback.PositionSeconds = pos;
            playback.DurationSeconds = Math.Max(0, duration);
            playback.SavedAt = DateTimeOffset.UtcNow;
            _lastPlaybackStateSaveUtc = DateTimeOffset.UtcNow;
            _shell.Services.SaveState();
        }
        catch
        {
            // Persistence must never break playback or closing.
        }
    }

    private void RegisterLocalFilesForRestore()
    {
        try
        {
            foreach (var file in _shell.Services.Library.LocalAudioFiles)
            {
                if (!file.Exists) continue;
                var id = "local:" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(file.FilePath))).ToLowerInvariant()[..16];
                _audio.RegisterLocalFile(id, file.FilePath);
            }
        }
        catch { /* local library is optional */ }
    }

    public void PlayQueue(IReadOnlyList<Track> tracks, int index, string? contextTitle = null, bool shuffle = false)
    {
        _playbackEpoch++;
        _isRestoringPlayback = false;
        FinalizeSession(completed: false);
        _queue.Clear();
        _queue.AddRange(tracks.Where(t => t is not null));
        if (_queue.Count == 0) return;
        _index = Math.Clamp(index, 0, _queue.Count - 1);
        _contextTitle = contextTitle;
        _shuffle = shuffle;
        RebuildOrder(_index, keepCurrentInPlace: true);
        OnPropertiesChanged(nameof(QueueTooltip), nameof(IsShuffleOn), nameof(ShuffleTooltip));
        _ = PlayCurrentAsync();
    }

    /// <summary>
    /// A click on a track row always means "play this track": a different track starts a new queue
    /// immediately, a paused current track resumes, and a currently playing row is left playing.
    /// Row clicks never pause playback — pause is the transport button / Space key.
    /// </summary>
    public void PlayFromRow(Track track, IReadOnlyList<Track> queue, int index, string? contextTitle = null)
    {
        var sameCurrent = _audio.HasTrack
            && string.Equals(_audio.CurrentTrack?.Id, track.Id, StringComparison.Ordinal);
        var currentInQueue = _index >= 0 && _index < _queue.Count
            && string.Equals(_queue[_index].Id, track.Id, StringComparison.Ordinal);
        if (sameCurrent && currentInQueue)
        {
            // Already playing/loading: ignore repeated clicks (including the second click of a
            // double-click) so the row never pauses itself.
            if (_audio.IsLoading || _audio.IsPlaying) return;
            _audio.Resume();
            if (_activeSession is null && _audio.CurrentTrack is { } t && _shell.Services.ListeningActivityActive)
            {
                _activeSession = new PlaySession
                {
                    Track = t,
                    AlbumId = t.Albums.FirstOrDefault()?.Id,
                    StartedAt = DateTimeOffset.UtcNow,
                };
            }
            SavePlaybackState();
            return;
        }
        PlayQueue(queue, index, contextTitle);
    }

    private void RebuildOrder(int currentIndex, bool keepCurrentInPlace)
    {
        _order.Clear();
        if (_queue.Count == 0) { _orderPos = -1; return; }
        var others = Enumerable.Range(0, _queue.Count).Where(i => i != currentIndex).ToList();
        if (_shuffle)
        {
            var rng = Random.Shared;
            for (int i = others.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (others[i], others[j]) = (others[j], others[i]);
            }
        }
        if (keepCurrentInPlace || _shuffle)
        {
            _order.Add(currentIndex);
            _order.AddRange(others);
            _orderPos = 0;
        }
        else
        {
            _order.AddRange(Enumerable.Range(0, _queue.Count));
            _orderPos = _order.IndexOf(currentIndex);
        }
    }

    private async Task PlayCurrentAsync()
    {
        if (_index < 0 || _index >= _queue.Count) return;
        _playbackEpoch++;
        _isRestoringPlayback = false;
        var track = _queue[_index];
        if (_activeSession is not null) FinalizeSession(completed: false);
        var session = new PlaySession
        {
            Track = track,
            AlbumId = track.Albums.FirstOrDefault()?.Id,
            StartedAt = DateTimeOffset.UtcNow,
        };
        _activeSession = session;
        try
        {
            await _audio.PlayAsync(track).ConfigureAwait(true);
            SavePlaybackState();
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(_activeSession, session)) _activeSession = null;
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_activeSession, session)) _activeSession = null;
            _shell.ShowToast(HumanizePlaybackError(ex));
            SyncFromAudio();
        }
    }

    private async Task TogglePlayPauseAsync()
    {
        if (!_audio.HasTrack || _audio.IsLoading) return;
        if (_audio.IsPlaying) _audio.Pause();
        else
        {
            _audio.Resume();
            if (_activeSession is null && _audio.CurrentTrack is { } t && _shell.Services.ListeningActivityActive)
            {
                _activeSession = new PlaySession
                {
                    Track = t,
                    AlbumId = t.Albums.FirstOrDefault()?.Id,
                    StartedAt = DateTimeOffset.UtcNow,
                };
            }
        }
        SavePlaybackState();
        await Task.CompletedTask;
    }

    private async Task NextAsync(bool auto)
    {
        if (_queue.Count == 0) return;
        if (auto && _repeat == RepeatMode.One)
        {
            await PlayCurrentAsync().ConfigureAwait(true);
            return;
        }
        if (_orderPos < _order.Count - 1)
        {
            _orderPos++;
            _index = _order[_orderPos];
            if (!auto) FinalizeSession(completed: false);
            await PlayCurrentAsync().ConfigureAwait(true);
            return;
        }
        if (_repeat == RepeatMode.All && _order.Count > 0)
        {
            _orderPos = 0;
            _index = _order[0];
            if (!auto) FinalizeSession(completed: false);
            await PlayCurrentAsync().ConfigureAwait(true);
            return;
        }
        if (!auto)
        {
            // Manual Next at the end is a no-op unless repeat is on.
            return;
        }
    }

    private async Task PreviousAsync()
    {
        if (_queue.Count == 0) return;
        if (_orderPos > 0)
        {
            _orderPos--;
            _index = _order[_orderPos];
            FinalizeSession(completed: false);
            await PlayCurrentAsync().ConfigureAwait(true);
            return;
        }
        if (_repeat == RepeatMode.All && _order.Count > 0)
        {
            _orderPos = _order.Count - 1;
            _index = _order[_orderPos];
            FinalizeSession(completed: false);
            await PlayCurrentAsync().ConfigureAwait(true);
        }
    }

    private void ToggleRepeat()
    {
        _repeat = _repeat switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };
        OnPropertiesChanged(nameof(IsRepeatOn), nameof(IsRepeatOne), nameof(RepeatTooltip));
        RaiseTransport();
        SavePlaybackState();
    }

    private void ToggleShuffle()
    {
        _shuffle = !_shuffle;
        if (_queue.Count > 0)
        {
            RebuildOrder(_index, keepCurrentInPlace: true);
            RaiseTransport();
        }
        OnPropertiesChanged(nameof(IsShuffleOn), nameof(ShuffleTooltip));
        SavePlaybackState();
    }

    private void ToggleLike()
    {
        if (_audio.CurrentTrack is { } t) _shell.ToggleTrackLike(t);
    }

    private void ToggleMute()
    {
        if (Volume > 0.5)
        {
            _lastAudibleVolume = Volume;
            Volume = 0;
        }
        else
        {
            Volume = _lastAudibleVolume <= 0.5 ? 80 : _lastAudibleVolume;
        }
    }

    private void OpenAlbum()
    {
        var a = CurrentTrack?.Albums.FirstOrDefault();
        if (a is not null) _shell.OpenAlbum(a.Id);
    }

    private void OpenArtist()
    {
        var a = CurrentTrack?.Artists.FirstOrDefault();
        if (a is not null) _shell.OpenArtist(a.Id);
    }

    private void OnAudioTrackChanged()
    {
        SyncFromAudio();
    }

    private void OnAudioStateChanged()
    {
        SyncFromAudio();
    }

    private async void OnAudioCompleted()
    {
        try
        {
            FinalizeSession(completed: true);
            await NextAsync(true).ConfigureAwait(true);
            SavePlaybackState();
        }
        catch (Exception ex) { OnCommandError(ex); }
    }

    private void OnAudioPlaybackFailed(string message)
    {
        // The command that initiated playback reports the error through its catch block.
    }

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        OnPropertiesChanged(nameof(IsLiked), nameof(LikeTooltip));
    }

    private void OnServerFeaturesChanged()
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
        {
            d.BeginInvoke(() => OnServerFeaturesChanged());
            return;
        }
        RefreshSimilarTracks(force: true);
        OnPropertyChanged(nameof(ShowSimilarSection));
    }

    private void RefreshSimilarTracks(bool force = false)
    {
        var track = _audio.CurrentTrack;
        var enabled = _shell.Services.RecommendationsActive;
        var isRemoteTrack = track is not null && long.TryParse(track.Id, out _);
        if (!enabled || !isRemoteTrack)
        {
            if (_similarTrackId is not null || HasSimilarTracks || IsLoadingSimilar || HasSimilarError) ClearSimilar();
            return;
        }
        if (!force && string.Equals(_similarTrackId, track!.Id, StringComparison.Ordinal)) return;

        _similarCts?.Cancel();
        _similarCts?.Dispose();
        _similarCts = new CancellationTokenSource();
        _similarTrackId = track!.Id;
        SimilarTracks.Clear();
        HasSimilarTracks = false;
        SimilarError = "";
        IsLoadingSimilar = true;
        OnPropertyChanged(nameof(ShowSimilarSection));
        var token = _similarCts.Token;
        _ = LoadSimilarAsync(track.Id, token);
    }

    private async Task LoadSimilarAsync(string trackId, CancellationToken ct)
    {
        try
        {
            if (!_similarCache.TryGetValue(trackId, out var tracks))
            {
                tracks = await _shell.Services.Client.GetSimilarTracksAsync(trackId, ct).ConfigureAwait(true);
                if (_similarCache.Count >= 24) _similarCache.Clear();
                _similarCache[trackId] = tracks;
            }
            if (ct.IsCancellationRequested || !string.Equals(_similarTrackId, trackId, StringComparison.Ordinal)) return;

            var filtered = tracks
                .Where(t => !string.Equals(t.Id, trackId, StringComparison.Ordinal))
                .Take(6)
                .ToList();
            SimilarTracks.Clear();
            for (int i = 0; i < filtered.Count; i++)
                SimilarTracks.Add(new TrackItemViewModel(filtered[i], filtered, i, _shell, "More like this"));
            HasSimilarTracks = SimilarTracks.Count > 0;
            SimilarError = "";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested && string.Equals(_similarTrackId, trackId, StringComparison.Ordinal))
            {
                SimilarTracks.Clear();
                HasSimilarTracks = false;
                SimilarError = ex.Message;
            }
        }
        finally
        {
            if (string.Equals(_similarTrackId, trackId, StringComparison.Ordinal))
            {
                IsLoadingSimilar = false;
                OnPropertyChanged(nameof(ShowSimilarSection));
            }
        }
    }

    private void ClearSimilar()
    {
        _similarCts?.Cancel();
        _similarCts?.Dispose();
        _similarCts = null;
        _similarTrackId = null;
        SimilarTracks.Clear();
        HasSimilarTracks = false;
        IsLoadingSimilar = false;
        SimilarError = "";
        OnPropertyChanged(nameof(ShowSimilarSection));
    }

    /// <summary>
    /// Finish the current playback session. With the opt-in listening-activity switch on,
    /// one compact /play-audio report is queued for a completed or skipped remote track.
    /// </summary>
    private void FinalizeSession(bool completed)
    {
        var session = _activeSession;
        _activeSession = null;
        if (session is null || !_shell.Services.ListeningActivityActive) return;
        var track = session.Track;
        if (!long.TryParse(track.Id, out _)) return; // local files are never reported
        var albumId = session.AlbumId;
        var uid = _shell.Services.AccountUid;
        if (string.IsNullOrWhiteSpace(albumId) || string.IsNullOrWhiteSpace(uid)) return;

        var sameTrack = _audio.HasTrack && string.Equals(_audio.CurrentTrack?.Id, track.Id, StringComparison.Ordinal);
        var duration = sameTrack ? _audio.Duration.TotalSeconds : 0;
        if (duration <= 0)
            duration = ((_audio.IsPreview && sameTrack ? track.PreviewDurationMs ?? 30000 : track.DurationMs ?? 0) / 1000.0);
        var position = Math.Max(0, _lastKnownPositionSeconds);
        if (completed && position < duration) position = duration;
        if (duration > 0) position = Math.Min(position, duration);
        if (position <= 0) return;

        var reportedLengthMs = track.DurationMs ?? track.PreviewDurationMs ?? (long)Math.Round(duration * 1000);
        var report = new PlaybackReport
        {
            TrackId = track.Id,
            AlbumId = albumId,
            Uid = uid,
            From = "yandex-music-wpf",
            Timestamp = DateTimeOffset.UtcNow,
            TrackLengthSeconds = (int)Math.Round(reportedLengthMs / 1000.0),
            TotalPlayedSeconds = Math.Round(position, 1),
            EndPositionSeconds = Math.Round(position, 1),
            FromCache = true,
        };
        _ = _shell.Services.ReportPlaybackAsync(report);
    }

    private void SyncFromAudio()
    {
        var t = _audio.CurrentTrack;
        HasTrack = _audio.HasTrack;
        IsPlaying = _audio.IsPlaying;
        IsLoading = _audio.IsLoading;
        IsPreview = _audio.IsPreview;
        TitleText = t is null ? "Nothing playing" : string.IsNullOrWhiteSpace(t.TitleWithVersion) ? "Unknown track" : t.TitleWithVersion;
        ArtistText = t is null ? "Choose a track to start listening" : string.IsNullOrWhiteSpace(t.ArtistsText) ? "Unknown artist" : t.ArtistsText;
        CoverUrl = t?.CoverUrl;
        _suppressSeek = true;
        try
        {
            PositionSeconds = _audio.HasTrack ? _audio.Position.TotalSeconds : 0;
            DurationSeconds = _audio.HasTrack ? _audio.Duration.TotalSeconds : 0;
            _lastKnownPositionSeconds = PositionSeconds;
        }
        finally { _suppressSeek = false; }
        OnPropertiesChanged(nameof(IsLiked), nameof(LikeTooltip), nameof(TimeText), nameof(SeekTooltip), nameof(ShowSimilarSection));
        RefreshSimilarTracks();
        PlaybackStateBus.Notify(_audio.HasTrack ? t?.Id : null, _audio.IsPlaying && _audio.HasTrack);
        RaiseTransport();
        if (!_isRestoringPlayback && _audio.IsPlaying && _queue.Count > 0
            && (DateTimeOffset.UtcNow - _lastPlaybackStateSaveUtc).TotalSeconds >= 10)
        {
            SavePlaybackState();
        }
    }

    private void RaiseTransport()
    {
        RaiseCommand(NextCommand);
        RaiseCommand(PreviousCommand);
        RaiseCommand(PlayPauseCommand);
        RaiseCommand(ToggleLikeCommand);
        RaiseCommand(OpenNowPlayingCommand);
        RaiseCommand(OpenAlbumCommand);
        RaiseCommand(OpenArtistCommand);
        OnPropertiesChanged(nameof(CanGoNext), nameof(CanGoPrevious), nameof(CanTogglePlay));
    }

    private static void RaiseCommand(ICommand? command)
    {
        switch (command)
        {
            case RelayCommand rc: rc.RaiseCanExecuteChanged(); break;
            case AsyncRelayCommand ac: ac.RaiseCanExecuteChanged(); break;
        }
    }

    private void OnCommandError(Exception ex)
    {
        _shell.ShowToast(HumanizePlaybackError(ex));
        SyncFromAudio();
    }

    private static string HumanizePlaybackError(Exception ex)
    {
        if (ex is ProxyConfigurationException) return "System proxy cannot be used. Check Settings → Connection.";
        if (ex is OperationCanceledException) return "Playback was cancelled.";
        if (ex is TaskCanceledException or TimeoutException) return "Connection timed out. Check the system proxy and try again.";
        if (ex is YandexApiException api)
        {
            return api.StatusCode switch
            {
                401 => "Sign in to play full tracks. Anonymous mode plays 30-second previews.",
                403 => "This track is not available for your account or region.",
                404 => "The stream for this track was not found.",
                429 => "The music service is rate-limiting requests. Please wait a moment.",
                _ => "The music service returned an error. Please try again."
            };
        }
        if (ex is EndpointBlockedException) return "Blocked by the privacy allowlist.";
        if (ex is StreamUnavailableException se) return se.Message;
        if (ex is InvalidOperationException ie && ie.Message.Contains("decode", StringComparison.OrdinalIgnoreCase))
            return "Windows could not decode this audio file.";
        return "Could not play this track. Check the connection and try again.";
    }
}