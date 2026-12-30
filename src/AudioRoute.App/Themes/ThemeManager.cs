using System.Windows;

namespace AudioRoute.App.Themes;

/// <summary>Swaps the active color resource dictionary at runtime.</summary>
public static class ThemeManager
{
    public const string Dark = "dark";
    public const string Light = "light";

    public static string Current { get; private set; } = Dark;
    public static bool IsDark => !string.Equals(Current, Light, StringComparison.Ordinal);
    public static event Action? ThemeChanged;

    public static string Normalize(string? theme)
        => string.Equals(theme?.Trim(), Light, StringComparison.OrdinalIgnoreCase) ? Light : Dark;

    public static void Apply(string? theme)
    {
        var normalized = Normalize(theme);
        var app = Application.Current;
        if (app is null)
        {
            Current = normalized;
            return;
        }

        var dictionaries = app.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/AudioRoute;component/Themes/Theme.{(normalized == Light ? "Light" : "Dark")}.xaml",
                UriKind.Absolute)
        };

        var index = -1;
        for (var i = 0; i < dictionaries.Count; i++)
        {
            var source = dictionaries[i].Source?.OriginalString;
            if (source is not null
                && (source.EndsWith("Theme.Dark.xaml", StringComparison.OrdinalIgnoreCase)
                    || source.EndsWith("Theme.Light.xaml", StringComparison.OrdinalIgnoreCase)))
            {
                index = i;
                break;
            }
        }

        if (index >= 0) dictionaries[index] = replacement;
        else dictionaries.Add(replacement);

        Current = normalized;
        try
        {
            ThemeChanged?.Invoke();
        }
        catch
        {
            // A visual refresh failure must not break the theme switch itself.
        }
    }
}
