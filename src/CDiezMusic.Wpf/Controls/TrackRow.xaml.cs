using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CDiezMusic.Core;
using CDiezMusic.Wpf.ViewModels;

namespace CDiezMusic.Wpf.Controls;

public partial class TrackRow : UserControl
{
    public TrackRow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Single left click anywhere on the row (cover, title, index, empty area) starts playback
    /// immediately on mouse-down, like the original TrackButton click. Preview (tunnelling) is used
    /// so a ListViewItem cannot swallow the event through selection/mouse capture. Explicit child
    /// buttons (like, artist link) keep their own action and do not start playback.
    /// </summary>
    private void OnRowPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (DataContext is TrackItemViewModel vm)
        {
            vm.PlayCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        for (var current = source; current is not null;)
        {
            if (current is ButtonBase) return true;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    /// <summary>Open the "add to playlist" menu for this row. Editing requires the server-sync opt-in.</summary>
    private void OnAddToPlaylistClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TrackItemViewModel vm || sender is not Button button) return;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        if (TryFindResource("BgBrush") is Brush background) menu.Background = background;
        if (TryFindResource("PrimaryTextBrush") is Brush foreground) menu.Foreground = foreground;
        if (!vm.CanManagePlaylists)
        {
            menu.Items.Add(new MenuItem { Header = "Enable Server library & playlist sync in Settings", IsEnabled = false });
        }
        else if (vm.OwnedPlaylists.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "No playlists yet — create one in Playlists", IsEnabled = false });
        }
        else
        {
            foreach (var playlist in vm.OwnedPlaylists)
            {
                var target = playlist;
                var item = new MenuItem { Header = string.IsNullOrWhiteSpace(target.Title) ? "Untitled playlist" : target.Title };
                item.Click += async (_, _) => await vm.AddToPlaylistAsync(target);
                menu.Items.Add(item);
            }
        }
        button.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TrackItemViewModel vm) await vm.ExportTrackAsync();
    }

    private async void OnOfflineClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TrackItemViewModel vm) await vm.ToggleOfflineAsync();
    }
}
