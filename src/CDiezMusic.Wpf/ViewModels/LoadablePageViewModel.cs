using System.Windows.Input;

namespace CDiezMusic.Wpf.ViewModels;

/// <summary>Shared loading/error/demo/banner state for content pages.</summary>
public abstract class LoadablePageViewModel : ObservableObject
{
    protected readonly IShell Shell;
    private bool _isLoading;
    private bool _hasError;
    private string? _errorMessage;
    private bool _isDemo;
    private string? _bannerText;

    protected LoadablePageViewModel(IShell shell)
    {
        Shell = shell;
        RetryCommand = new AsyncRelayCommand(LoadAsync);
    }

    public bool IsLoading
    {
        get => _isLoading;
        protected set { if (SetProperty(ref _isLoading, value)) OnPropertyChanged(nameof(ShowContent)); }
    }

    public bool HasError
    {
        get => _hasError;
        protected set { if (SetProperty(ref _hasError, value)) OnPropertyChanged(nameof(ShowContent)); }
    }

    public string? ErrorMessage { get => _errorMessage; protected set => SetProperty(ref _errorMessage, value); }
    public bool IsDemo { get => _isDemo; protected set { if (SetProperty(ref _isDemo, value)) OnPropertyChanged(nameof(ShowBanner)); } }
    public string? BannerText { get => _bannerText; protected set { if (SetProperty(ref _bannerText, value)) OnPropertyChanged(nameof(ShowBanner)); } }
    public bool ShowBanner => !string.IsNullOrWhiteSpace(BannerText);
    public bool ShowContent => !IsLoading && !HasError;
    public ICommand RetryCommand { get; }

    public abstract Task LoadAsync();
}
