using System.Windows;
using System.Windows.Controls;

namespace CDiezMusic.Wpf.Controls;

/// <summary>
/// Shuffle action button whose accent highlight follows the player's shuffle flag
/// (<see cref="ViewModels.PlayerViewModel.IsShuffleOn"/>) rather than its own click state.
/// </summary>
public sealed class ShuffleButton : Button
{
    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(ShuffleButton), new PropertyMetadata(false));

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }
}
