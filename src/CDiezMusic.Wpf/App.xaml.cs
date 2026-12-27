using System.IO;
using System.Windows;
using System.Windows.Threading;
using CDiezMusic.Core;
using CDiezMusic.Wpf.Services;
using CDiezMusic.Wpf.ViewModels;

namespace CDiezMusic.Wpf;

public partial class App : Application
{
    private AppServices? _services;
    private MainViewModel? _vm;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) TryLog(ex);
        };

        try
        {
            // AppServices performs the one-time legacy data migration before creating any
            // directories/files (migration requires the new data directory to be absent/empty).
            _services = new AppServices();
            _services.Theme.Apply(_services.Settings.Theme);
            _vm = new MainViewModel(_services);
            var window = new MainWindow(_vm);
            MainWindow = window;
            window.Show();
        }
        catch (ProxyConfigurationException ex)
        {
            TryLog(ex);
            MessageBox.Show(
                "The Windows system proxy configuration cannot be used.\n\n" +
                ex.Message + "\n\n" +
                "This client fails closed instead of silently bypassing your proxy. " +
                "Set a static HTTP/SOCKS system proxy in Windows Settings (or configure a custom proxy), then start the app again.",
                "C-Diez Music — proxy configuration error",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(2);
        }
        catch (Exception ex)
        {
            TryLog(ex);
            MessageBox.Show(
                "C-Diez Music could not start.\n\n" + ex.Message,
                "C-Diez Music — startup error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryLog(e.Exception);
        e.Handled = true;
        try
        {
            _vm?.ShowToast("Something went wrong. Details were written to the local error log.");
        }
        catch { }
    }

    private static void TryLog(Exception ex)
    {
        try
        {
            var dir = Path.Combine(UiPaths.DataDirectory, "logs");
            Directory.CreateDirectory(dir);
            var line = $"[{DateTimeOffset.Now:O}] {ex.GetType().FullName}: {ex.Message}\n{ex}\n\n";
            File.AppendAllText(Path.Combine(dir, "error.log"), line);
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _vm?.Dispose(); } catch { }
        try { _services?.Dispose(); } catch { }
        base.OnExit(e);
    }
}
