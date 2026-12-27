using System.Windows.Input;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Helpers;

namespace CDiezMusic.Wpf.ViewModels;

public abstract class CardViewModel : ObservableObject
{
    protected readonly IShell Shell;
    public virtual string Id { get; protected set; } = "";
    public virtual string Title { get; protected set; } = "";
    public virtual string Subtitle { get; protected set; } = "";
    public virtual string Meta { get; protected set; } = "";
    public virtual string? CoverUrl { get; protected set; }
    public virtual bool IsRound => false;
    public virtual string CoverTooltip => Title;
    public ICommand OpenCommand { get; protected set; } = null!;
    public ICommand PlayCommand { get; protected set; } = null!;

    protected CardViewModel(IShell shell) => Shell = shell;
}

public sealed class AlbumCardViewModel : CardViewModel
{
    public Album Model { get; }
    public override string Id => Model.Id;
    public override string Title => string.IsNullOrWhiteSpace(Model.Title) ? "Untitled album" : Model.Title;
    public override string Subtitle => string.IsNullOrWhiteSpace(Model.ArtistsText) ? (Model.Type == "podcast" ? "Podcast" : Model.Type == "audiobook" ? "Audiobook" : "Album") : Model.ArtistsText;
    public override string Meta
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Model.ArtistsText)) return Format.AlbumMeta(Model);
            var parts = new List<string>();
            if (Model.Year is > 0) parts.Add(Model.Year.Value.ToString());
            if (Model.TrackCount is > 0) parts.Add(Format.Tracks(Model.TrackCount));
            return string.Join(" · ", parts);
        }
    }
    public override string? CoverUrl => Model.CoverUrlFor(400);
    public bool IsSaved => Shell.Services.Library.IsAlbumSaved(Model.Id);

    public AlbumCardViewModel(Album model, IShell shell) : base(shell)
    {
        Model = model;
        OpenCommand = new RelayCommand(() => Shell.OpenAlbum(Model.Id));
        PlayCommand = new AsyncRelayCommand(() => Shell.PlayAlbumAsync(Model.Id));
        LikeStateBus.Register(this);
    }

    internal void RefreshSaved() => OnPropertyChanged(nameof(IsSaved));
}

public sealed class ArtistCardViewModel : CardViewModel
{
    public Artist Model { get; }
    public override string Id => Model.Id;
    public override string Title => string.IsNullOrWhiteSpace(Model.Name) ? "Unknown artist" : Model.Name;
    public override string Subtitle => "Artist";
    public override string Meta => Model.LikesCount is > 0 ? $"{Model.LikesCount:N0} likes" : "";
    public override string? CoverUrl => Model.CoverUrl;
    public override bool IsRound => true;
    public bool IsSaved => Shell.Services.Library.IsArtistSaved(Model.Id);

    public ArtistCardViewModel(Artist model, IShell shell) : base(shell)
    {
        Model = model;
        OpenCommand = new RelayCommand(() => Shell.OpenArtist(Model.Id));
        PlayCommand = new AsyncRelayCommand(() => Shell.PlayArtistAsync(Model.Id));
        LikeStateBus.Register(this);
    }

    internal void RefreshSaved() => OnPropertyChanged(nameof(IsSaved));
}

public sealed class PlaylistCardViewModel : CardViewModel
{
    public Playlist Model { get; }
    public override string Id => !string.IsNullOrWhiteSpace(Model.PlaylistUuid) ? Model.PlaylistUuid! : Model.Uid + ":" + Model.Kind;
    public override string Title => string.IsNullOrWhiteSpace(Model.Title) ? "Untitled playlist" : Model.Title;
    public override string Subtitle => string.IsNullOrWhiteSpace(Model.OwnerName) ? "Playlist" : Model.OwnerName;
    public override string Meta => Format.Tracks(Model.TrackCount);
    public override string? CoverUrl => Model.CoverUrlFor(400);
    public bool IsSaved => Shell.Services.Library.IsPlaylistSaved(Id);

    public PlaylistCardViewModel(Playlist model, IShell shell) : base(shell)
    {
        Model = model;
        OpenCommand = new RelayCommand(() => Shell.OpenPlaylist(Model));
        PlayCommand = new AsyncRelayCommand(() => Shell.PlayPlaylistAsync(Model));
        LikeStateBus.Register(this);
    }

    internal void RefreshSaved() => OnPropertyChanged(nameof(IsSaved));
}
