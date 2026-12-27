using System.Windows;
using Microsoft.Win32;

namespace CDiezMusic.Wpf.Services;

public sealed class ThemeService
{
    public string EffectiveTheme { get; private set; } = "Dark";

    public string Apply(string requested)
    {
        var normalized = string.Equals(requested, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" :
            string.Equals(requested, "System", StringComparison.OrdinalIgnoreCase) ? "System" : "Dark";
        var effective = normalized switch
        {
            "Light" => "Light",
            "System" => IsSystemLight() ? "Light" : "Dark",
            _ => "Dark"
        };
        var app = Application.Current;
        if (app is not null)
        {
            var uri = new Uri($"Themes/{effective}.xaml", UriKind.Relative);
            var dictionary = new ResourceDictionary { Source = uri };
            if (app.Resources.MergedDictionaries.Count > 0)
                app.Resources.MergedDictionaries[0] = dictionary;
            else
                app.Resources.MergedDictionaries.Add(dictionary);
        }
        EffectiveTheme = effective;
        return effective;
    }

    public static bool IsSystemLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value) return value != 0;
        }
        catch { }
        return false;
    }
}
