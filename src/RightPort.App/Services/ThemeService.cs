using System.Windows;
using RightPort.Core.Models;

namespace RightPort.App.Services;

public static class ThemeService
{
    public static void ApplyTheme(bool isDark)
    {
        var app = Application.Current;
        if (app == null) return;

        var dicts = app.Resources.MergedDictionaries;
        var existing = dicts.FirstOrDefault(d =>
            d.Source?.OriginalString.Contains("Colors.Dark.xaml", StringComparison.OrdinalIgnoreCase) == true ||
            d.Source?.OriginalString.Contains("Colors.Light.xaml", StringComparison.OrdinalIgnoreCase) == true);

        var next = new ResourceDictionary
        {
            Source = new Uri(isDark ? "Themes/Colors.Dark.xaml" : "Themes/Colors.Light.xaml", UriKind.Relative)
        };

        if (existing != null)
        {
            int idx = dicts.IndexOf(existing);
            dicts[idx] = next;
        }
        else
        {
            dicts.Insert(0, next);
        }
    }
}
