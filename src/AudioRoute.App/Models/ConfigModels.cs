using System.Text.Json.Serialization;

namespace AudioRoute.App.Models;

public sealed class AppIdentity
{
    public string Kind { get; set; } = "exe";
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsValid => !string.IsNullOrWhiteSpace(Key);

    public AppIdentity Clone() => new() { Kind = Kind, Key = Key, DisplayName = DisplayName };

    public bool SameAs(AppIdentity? other)
        => other is not null
           && string.Equals(Kind, other.Kind, StringComparison.OrdinalIgnoreCase)
           && string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase);
}

public sealed class SendRule
{
    public string EndpointId { get; set; } = string.Empty;
    public string EndpointName { get; set; } = string.Empty;
    public double GainDb { get; set; }
    public int DelayMs { get; set; }
}

public sealed class PlaybackRule
{
    public AppIdentity App { get; set; } = new();
    public string PrimaryEndpointId { get; set; } = string.Empty;
    public string PrimaryEndpointName { get; set; } = string.Empty;
    public double Volume { get; set; } = 1.0;
    public bool Muted { get; set; }
    public List<SendRule> Sends { get; set; } = new();
}

public sealed class SceneConfig
{
    public string Id { get; set; } = "default";
    public string Name { get; set; } = "默认";
    public List<PlaybackRule> Playback { get; set; } = new();
}

public sealed class DevicePrefs
{
    public List<string> HiddenPlayback { get; set; } = new();
    public List<string> HiddenCapture { get; set; } = new();
    public Dictionary<string, string> Aliases { get; set; } = new();
}

public sealed class RoutesConfig
{
    public int SchemaVersion { get; set; } = 1;
    public string ActiveSceneId { get; set; } = "default";
    public List<SceneConfig> Scenes { get; set; } = new();
    public DevicePrefs DevicePrefs { get; set; } = new();

    public SceneConfig EnsureDefaultScene()
    {
        if (Scenes.Count == 0)
        {
            Scenes.Add(new SceneConfig());
        }

        var active = Scenes.FirstOrDefault(s => string.Equals(s.Id, ActiveSceneId, StringComparison.OrdinalIgnoreCase));
        if (active is null)
        {
            active = Scenes.FirstOrDefault(s => s.Id == "default") ?? Scenes[0];
            ActiveSceneId = active.Id;
        }

        return active;
    }
}

public sealed class WindowPlacementConfig
{
    public double Left { get; set; } = 180;
    public double Top { get; set; } = 120;
    public double Width { get; set; } = 1180;
    public double Height { get; set; } = 760;
    public bool Maximized { get; set; }
}

public sealed class UiConfig
{
    public int SchemaVersion { get; set; } = 1;
    public bool OnboardingCompleted { get; set; }
    public string LastFlyoutTab { get; set; } = "playback";
    public WindowPlacementConfig Window { get; set; } = new();
    public bool PlaybackFallbackToDefault { get; set; } = true;
    public string BufferProfile { get; set; } = "stable";
    public string LogLevel { get; set; } = "info";
    public string Theme { get; set; } = "dark";
    public string? LastExportDirectory { get; set; }
}
