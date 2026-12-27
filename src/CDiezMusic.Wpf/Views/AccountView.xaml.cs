using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CDiezMusic.Wpf.ViewModels;

namespace CDiezMusic.Wpf.Views;

public partial class AccountView : UserControl
{
    public AccountView()
    {
        InitializeComponent();
    }

    private async void OnUseTokenClick(object sender, RoutedEventArgs e) => await SubmitTokenAsync();

    private async void OnTokenKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await SubmitTokenAsync();
        }
    }

    private async Task SubmitTokenAsync()
    {
        if (DataContext is not AccountViewModel vm) return;
        var token = TokenBox.Password;
        if (string.IsNullOrWhiteSpace(token))
        {
            // Keep focus in the field; the VM will show a concise validation message after submit.
            UseTokenButton.Focus();
            return;
        }
        UseTokenButton.IsEnabled = false;
        try
        {
            var ok = await vm.SubmitTokenAsync(token);
            if (ok)
            {
                TokenBox.Password = "";
                TokenBox.Clear();
            }
        }
        finally
        {
            UseTokenButton.IsEnabled = true;
        }
    }
}
