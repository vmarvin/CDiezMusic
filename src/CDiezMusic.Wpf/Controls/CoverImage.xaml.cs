using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CDiezMusic.Wpf.Services;

namespace CDiezMusic.Wpf.Controls;

public partial class CoverImage : UserControl
{
    private CancellationTokenSource? _cts;
    private string? _loadedUrl;

    public static readonly DependencyProperty UrlProperty = DependencyProperty.Register(
        nameof(Url), typeof(string), typeof(CoverImage),
        new PropertyMetadata(null, OnUrlChanged));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(CoverImage),
        new PropertyMetadata(new CornerRadius(8)));

    public string? Url
    {
        get => (string?)GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public CoverImage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadCurrentAsync();
        Unloaded += (_, _) => Cancel();
    }

    private static void OnUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var cover = (CoverImage)d;
        if (cover.IsLoaded) _ = cover.LoadCurrentAsync();
    }

    private void Cancel()
    {
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
    }

    private async Task LoadCurrentAsync()
    {
        var url = Url;
        if (string.IsNullOrWhiteSpace(url)) { Reset(); return; }
        if (string.Equals(_loadedUrl, url, StringComparison.Ordinal)) return;
        _loadedUrl = url;
        Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;
        try
        {
            var image = await ImageService.Instance.LoadAsync(url, 400, cts.Token);
            if (cts.IsCancellationRequested || !string.Equals(Url, url, StringComparison.Ordinal)) return;
            if (image is null) { Reset(); return; }
            RootBorder.Background = new ImageBrush(image)
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
            Glyph.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException) { }
        catch
        {
            Reset();
        }
    }

    private void Reset()
    {
        _loadedUrl = null;
        RootBorder.Background = (Brush?)TryFindResource("CoverFallbackBrush") ?? Brushes.DimGray;
        Glyph.Visibility = Visibility.Visible;
    }
}
