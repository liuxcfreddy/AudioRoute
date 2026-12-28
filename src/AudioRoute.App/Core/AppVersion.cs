using AudioRoute.App.Updates;

namespace AudioRoute.App.Core;

public static class AppVersion
{
    public static Version Current => UpdateVersion.Normalize(typeof(AppVersion).Assembly.GetName().Version ?? new Version(0, 4, 2, 0));

    public static string Display
    {
        get
        {
            var version = Current;
            return $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public static string DisplayWithV => "v" + Display;
}
