using Avalonia;
using Avalonia.Styling;

namespace BkysFiles.Services;

public static class ThemeService
{
    public static void Apply(string theme)
    {
        if (Application.Current is null) return;

        Application.Current.RequestedThemeVariant = theme switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public static string Toggle()
    {
        var current = Application.Current?.ActualThemeVariant;
        var next = current == ThemeVariant.Dark ? "Light" : "Dark";
        Apply(next);
        return next;
    }

    public static string CurrentName
    {
        get
        {
            var current = Application.Current?.ActualThemeVariant;
            return current == ThemeVariant.Dark ? "Dark" : "Light";
        }
    }
}
