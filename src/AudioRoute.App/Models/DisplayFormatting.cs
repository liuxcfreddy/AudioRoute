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

/// <summary>Ordering shared by every global default-output switcher (flyout, matrix strip, tray menu).</summary>
public static class PlaybackOutputList
{
    /// <summary>
    /// Online, non-hidden playback devices plus the current default (even if it is hidden or offline),
    /// with the current default first so every switcher shows where sound goes right now.
    /// </summary>
    public static List<AudioDeviceItem> ForSwitcher(IEnumerable<AudioDeviceItem> devices)
    {
        return devices
            .Where(d => d.IsDefault || (d.IsOnline && !d.IsHidden))
            .OrderByDescending(d => d.IsDefault)
            .ThenByDescending(d => d.IsOnline)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
