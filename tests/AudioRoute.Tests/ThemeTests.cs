using System.IO;
using System.Xml.Linq;
using AudioRoute.App.Themes;
using Xunit;

namespace AudioRoute.Tests;

public sealed class ThemeTests
{
    [Theory]
    [InlineData(null, "dark")]
    [InlineData("", "dark")]
    [InlineData("dark", "dark")]
    [InlineData("light", "light")]
    [InlineData("LIGHT", "light")]
    [InlineData(" light ", "light")]
    [InlineData("neon", "dark")]
    public void Normalize_ReturnsSupportedThemeOnly(string? input, string expected)
    {
        Assert.Equal(expected, ThemeManager.Normalize(input));
    }

    [Fact]
    public void ThemeDictionaries_HaveMatchingResourceKeys()
    {
        var root = FindRepoRoot();
        var darkKeys = ReadResourceKeys(Path.Combine(root, "src", "AudioRoute.App", "Themes", "Theme.Dark.xaml"));
        var lightKeys = ReadResourceKeys(Path.Combine(root, "src", "AudioRoute.App", "Themes", "Theme.Light.xaml"));

        Assert.NotEmpty(darkKeys);
        Assert.Equal(darkKeys, lightKeys);
    }

    private static string[] ReadResourceKeys(string path)
    {
        var document = XDocument.Load(path);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return document.Root!
            .Elements()
            .Select(element => (string?)element.Attribute(x + "Key"))
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => key!)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AudioRoute.sln"))) return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("AudioRoute.sln not found above test output directory.");
    }
}
