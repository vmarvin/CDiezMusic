using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CDiezMusic.Wpf.Helpers;
using CDiezMusic.Wpf.ViewModels;

namespace CDiezMusic.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private bool _closingHandled;
    private readonly DispatcherTimer _geometrySaveTimer;
    private bool _restoringGeometry = true;
    private WindowState _lastNonMinimizedState = WindowState.Normal;

    public MainWindow(MainViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        WindowMaximizeFix.Attach(this);
        _geometrySaveTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _geometrySaveTimer.Tick += (_, _) =>
        {
            _geometrySaveTimer.Stop();
            SaveWindowGeometry();
        };
        RestoreWindowGeometry();
        _restoringGeometry = false;
        LocationChanged += (_, _) => ScheduleWindowGeometrySave();
        SizeChanged += (_, _) => ScheduleWindowGeometrySave();
        Loaded += OnLoaded;
        PreviewKeyDown += OnPreviewKeyDown;
        UpdateWindowGlyphs();
    }

    /// <summary>
    /// Restore the last normal window rectangle and maximized flag. The saved rectangle is
    /// validated against the current work area / virtual screen so a disconnected monitor or
    /// changed DPI cannot place the window off-screen. First run keeps the centered default.
    /// </summary>
    private void RestoreWindowGeometry()
    {
        var workArea = SystemParameters.WorkArea;
        var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var multiMonitor = virtualScreen.Width > SystemParameters.PrimaryScreenWidth + 1
                           || virtualScreen.Height > SystemParameters.PrimaryScreenHeight + 1;
        var saved = _vm.Services.State.Window;

        if (saved is { HasBounds: true })
        {
            var width = Math.Max(MinWidth, saved.Width);
            var height = Math.Max(MinHeight, saved.Height);
            double left, top;
            if (multiMonitor)
            {
                width = Math.Min(width, Math.Max(MinWidth, virtualScreen.Width));
                height = Math.Min(height, Math.Max(MinHeight, virtualScreen.Height));
                left = saved.Left;
                top = saved.Top;
                // Keep at least a usable strip/title bar reachable on the virtual desktop.
                if (left > virtualScreen.Right - 180) left = virtualScreen.Right - 180;
                if (left + width < virtualScreen.Left + 180) left = virtualScreen.Left + 180 - width;
                if (top > virtualScreen.Bottom - 80) top = virtualScreen.Bottom - 80;
                if (top + height < virtualScreen.Top + 80) top = virtualScreen.Top + 80 - height;
            }
            else
            {
                width = Math.Min(width, Math.Max(MinWidth, workArea.Width));
                height = Math.Min(height, Math.Max(MinHeight, workArea.Height));
                left = Math.Clamp(saved.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - width));
                top = Math.Clamp(saved.Top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - height));
            }
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
            Width = width;
            Height = height;
            if (saved.IsMaximized) WindowState = WindowState.Maximized;
            _lastNonMinimizedState = saved.IsMaximized ? WindowState.Maximized : WindowState.Normal;
            return;
        }

        // First run or discarded geometry: keep the centered default, clamped to the taskbar-aware work area.
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 24));
        Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 24));
        WindowState = WindowState.Normal;
        _lastNonMinimizedState = WindowState.Normal;
    }

    private void ScheduleWindowGeometrySave()
    {
        if (_restoringGeometry) return;
        _geometrySaveTimer.Stop();
        _geometrySaveTimer.Start();
    }

    /// <summary>
    /// Persist normal window bounds (restore bounds when maximized/minimized) and the maximized
    /// flag. Called debounced on move/size/state changes and synchronously while closing.
    /// </summary>
    private void SaveWindowGeometry()
    {
        if (_restoringGeometry) return;
        try
        {
            var normal = WindowState == WindowState.Normal;
            var bounds = normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            if (bounds.Width < 1 || bounds.Height < 1 || double.IsNaN(bounds.Width) || double.IsNaN(bounds.Height)) return;
            var state = _vm.Services.State.Window;
            state.HasBounds = true;
            state.Left = bounds.Left;
            state.Top = bounds.Top;
            state.Width = bounds.Width;
            state.Height = bounds.Height;
            state.IsMaximized = WindowState == WindowState.Maximized
                                || (WindowState == WindowState.Minimized && _lastNonMinimizedState == WindowState.Maximized);
            _vm.Services.SaveState();
        }
        catch { /* geometry persistence must never break closing or resizing */ }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _vm.InitializeAsync();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control ||
            e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocusWithin)
        {
            if (_vm.HasSearchText) _vm.ClearSearchCommand.Execute(null);
            else Keyboard.ClearFocus();
            e.Handled = true;
        }
        else if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None)
        {
            _vm.RefreshCurrentPageCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None && !SearchBox.IsKeyboardFocusWithin && !(Keyboard.FocusedElement is System.Windows.Controls.TextBox) && !(Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase))
        {
            if (_vm.Player.HasTrack) { _vm.Player.PlayPauseCommand.Execute(null); e.Handled = true; }
        }
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            e.Handled = true;
            return;
        }
        if (WindowState == WindowState.Maximized)
        {
            // Allow dragging a maximized window down to restore it, as a normal title bar does.
            var mouse = e.GetPosition(this);
            var ratio = mouse.X / Math.Max(1, ActualWidth);
            var restoreWidth = RestoreBounds.Width > 0 ? RestoreBounds.Width : Width;
            var restoreHeight = RestoreBounds.Height > 0 ? RestoreBounds.Height : Height;
            WindowState = WindowState.Normal;
            Left = PointToScreen(mouse).X / VisualDpi() - restoreWidth * ratio;
            Top = 0;
            Width = restoreWidth;
            Height = restoreHeight;
        }
        try { DragMove(); } catch { /* not fatal */ }
    }

    private double VisualDpi()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _vm.SearchCommand.Execute(null);
        }
        else if (e.Key == Key.Down)
        {
            e.Handled = true;
            _vm.FocusContentCommand.Execute(null);
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        UpdateWindowGlyphs();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        UpdateWindowGlyphs();
        if (WindowState != WindowState.Minimized) _lastNonMinimizedState = WindowState;
        ScheduleWindowGeometrySave();
    }

    private void UpdateWindowGlyphs()
    {
        if (MaximizeGlyph is null || RestoreGlyph is null) return;
        var maximized = WindowState == WindowState.Maximized;
        MaximizeGlyph.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreGlyph.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_closingHandled) return;
        _closingHandled = true;
        _geometrySaveTimer.Stop();
        SaveWindowGeometry();
        _vm.SaveOnClose();
    }
}
