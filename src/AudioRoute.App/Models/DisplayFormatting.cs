using System.Text.RegularExpressions;

namespace AudioRoute.App.Models;

public static class DeviceDisplay
{
    private static readonly string[] GenericTokens =
    {
        "high definition", "realtek", "amd ", "usb audio", "audio device", "hands-free", "handsfree"
    };

    /// <summary>Compact display form for tight UI spots; full names stay in tooltips.</summary>
    public static string ShortName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "未知设备";
        var s = name.Trim();

        var idx = s.LastIndexOf(" (", StringComparison.Ordinal);
        if (idx > 0 && s.EndsWith(")", StringComparison.Ordinal))
        {
            var inside = s[(idx + 2)..^1];
            if (GenericTokens.Any(t => inside.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                s = s[..idx];
            }
        }

        s = Regex.Replace(s, @"^\d+\s*-\s*", string.Empty);
        return string.IsNullOrWhiteSpace(s) ? name.Trim() : s.Trim();
    }
}
