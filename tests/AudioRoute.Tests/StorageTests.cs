using System.IO;
using System.Text;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Models;
using AudioRoute.App.Storage;
using Xunit;

namespace AudioRoute.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _root;

    public StorageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "audioroute-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private (AppPaths Paths, AppLog Log) NewEnvironment()
    {
        var paths = new AppPaths(Path.Combine(_root, "data-" + Guid.NewGuid().ToString("N")[..6]));
        var log = new AppLog(paths);
        return (paths, log);
    }

    private static PlaybackRule NewRule(string appKey, string endpointId, string endpointName = "Device")
        => new()
        {
            App = new AppIdentity { Kind = "exe", Key = appKey, DisplayName = Path.GetFileNameWithoutExtension(appKey) },
            PrimaryEndpointId = endpointId,
            PrimaryEndpointName = endpointName,
            Volume = 0.8,
            Muted = false
        };

    [Fact]
    public void AtomicJsonFile_WritesAndReadsWithoutLeavingTempFile()
    {
        var path = Path.Combine(_root, "nested", "data.json");
        var payload = new UiConfig { OnboardingCompleted = true, LastFlyoutTab = "microphone", LogLevel = "debug" };

        AtomicJsonFile.WriteAllText(path, AtomicJsonFile.Serialize(payload));

        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Contains("麦克风", AtomicJsonFile.Serialize(new { text = "麦克风" }));
        var roundTrip = AtomicJsonFile.Deserialize<UiConfig>(File.ReadAllText(path, Encoding.UTF8));
        Assert.NotNull(roundTrip);
        Assert.True(roundTrip!.OnboardingCompleted);
        Assert.Equal("microphone", roundTrip.LastFlyoutTab);
        Assert.Equal("debug", roundTrip.LogLevel);
    }

    [Fact]
    public void RouteStore_LoadWithoutFile_ReturnsNormalizedDefaults()
    {
        var (paths, log) = NewEnvironment();
        var store = new RouteStore(paths, log);

        var cfg = store.Load();

        Assert.Equal(1, cfg.SchemaVersion);
        Assert.Single(cfg.Scenes);
        Assert.Equal("default", cfg.Scenes[0].Id);
        Assert.Equal("default", cfg.ActiveSceneId);
        Assert.Empty(cfg.Scenes[0].Playback);
        Assert.NotNull(cfg.DevicePrefs);
        Assert.Null(store.LastLoadWarning);
    }

    [Fact]
    public void RouteStore_SaveThenLoad_RoundTripsRules()
    {
        var (paths, log) = NewEnvironment();
        var store = new RouteStore(paths, log);
        var cfg = new RoutesConfig();
        var scene = cfg.EnsureDefaultScene();
        scene.Playback.Add(NewRule(@"C:\Apps\Music\player.exe", "{0.0.0.00000000}.{aaa}", "扬声器 (JBL PS3300)"));
        cfg.DevicePrefs.HiddenPlayback.Add("{hidden}");
        store.Save(cfg);

        var loaded = new RouteStore(paths, log).Load();

        var rule = Assert.Single(loaded.EnsureDefaultScene().Playback);
        Assert.Equal(@"C:\Apps\Music\player.exe", rule.App.Key);
        Assert.Equal("{0.0.0.00000000}.{aaa}", rule.PrimaryEndpointId);
        Assert.Equal("扬声器 (JBL PS3300)", rule.PrimaryEndpointName);
        Assert.Equal(0.8, rule.Volume, 3);
        Assert.Contains("{hidden}", loaded.DevicePrefs.HiddenPlayback);
        Assert.True(File.Exists(paths.RoutesPath));
    }

    [Fact]
    public void RouteStore_CorruptPrimary_RestoresFromBackupAndQuarantinesBadFile()
    {
        var (paths, log) = NewEnvironment();
        var store = new RouteStore(paths, log);
        var cfg = new RoutesConfig();
        cfg.EnsureDefaultScene().Playback.Add(NewRule(@"C:\Apps\a.exe", "ep-first"));
        store.Save(cfg);
        cfg.EnsureDefaultScene().Playback[0].PrimaryEndpointId = "ep-second";
        store.Save(cfg); // backup now holds ep-first
        File.WriteAllText(paths.RoutesPath, "{ this is not valid json");

        var loaded = store.Load();

        Assert.NotNull(store.LastLoadWarning);
        Assert.Contains("备份", store.LastLoadWarning);
        Assert.Equal("ep-first", loaded.EnsureDefaultScene().Playback[0].PrimaryEndpointId);
        Assert.Single(Directory.GetFiles(paths.ConfigDir, "routes.corrupt-*.json"));
    }

    [Fact]
    public void RouteStore_CorruptEverything_FallsBackToDefaultWithoutThrowing()
    {
        var (paths, log) = NewEnvironment();
        var store = new RouteStore(paths, log);
        var cfg = new RoutesConfig();
        cfg.EnsureDefaultScene().Playback.Add(NewRule(@"C:\Apps\a.exe", "ep-first"));
        store.Save(cfg);
        cfg.EnsureDefaultScene().Playback[0].PrimaryEndpointId = "ep-second";
        store.Save(cfg);
        File.WriteAllText(paths.RoutesPath, "not json");
        foreach (var backup in Directory.GetFiles(paths.BackupsDir, "routes.*.json")) File.WriteAllText(backup, "bad");

        var loaded = store.Load();

        Assert.NotNull(store.LastLoadWarning);
        Assert.Empty(loaded.EnsureDefaultScene().Playback);
        Assert.Single(loaded.Scenes);
    }

    [Fact]
    public void RouteStore_InvalidRuleShape_IsTreatedAsCorrupt()
    {
        var (paths, log) = NewEnvironment();
        paths.EnsureCreated();
        var store = new RouteStore(paths, log);
        File.WriteAllText(paths.RoutesPath, """
            {"schemaVersion":1,"activeSceneId":"default","scenes":[{"id":"default","name":"x","playback":[{"app":{"kind":"exe","key":"a.exe","displayName":"A"},"primaryEndpointId":""}]}]}
            """);

        var loaded = store.Load();

        Assert.NotNull(store.LastLoadWarning);
        Assert.Empty(loaded.EnsureDefaultScene().Playback);
    }

    [Fact]
    public void RouteStore_FutureSchema_IsRejectedGracefully()
    {
        var (paths, log) = NewEnvironment();
        paths.EnsureCreated();
        var store = new RouteStore(paths, log);
        File.WriteAllText(paths.RoutesPath, """{"schemaVersion":99,"scenes":[]}""");

        var loaded = store.Load();

        Assert.NotNull(store.LastLoadWarning);
        Assert.Equal(1, loaded.SchemaVersion);
    }

    [Fact]
    public void RouteStore_BackupsRotateToAtMostThree()
    {
        var (paths, log) = NewEnvironment();
        var store = new RouteStore(paths, log);
        var cfg = new RoutesConfig();
        var rule = NewRule(@"C:\Apps\a.exe", "ep-0");
        cfg.EnsureDefaultScene().Playback.Add(rule);
        for (var i = 0; i < 7; i++)
        {
            rule.PrimaryEndpointId = "ep-" + i;
            store.Save(cfg);
            Thread.Sleep(20);
        }

        var backups = Directory.GetFiles(paths.BackupsDir, "routes.*.json");
        Assert.InRange(backups.Length, 1, 3);
    }

    [Fact]
    public void RouteStore_Normalize_DeduplicatesActiveScenePickAndDropsBadRules()
    {
        var (paths, log) = NewEnvironment();
        var store = new RouteStore(paths, log);
        var cfg = new RoutesConfig
        {
            ActiveSceneId = "missing",
            Scenes =
            {
                new SceneConfig
                {
                    Id = "other",
                    Name = "Other",
                    Playback =
                    {
                        new PlaybackRule { App = new AppIdentity { Key = "" }, PrimaryEndpointId = "ep" },
                        new PlaybackRule { App = new AppIdentity { Key = "x.exe" }, PrimaryEndpointId = "" }
                    }
                }
            }
        };
        store.Save(cfg);

        var loaded = store.Load();
        Assert.NotNull(loaded);
        Assert.Equal("other", loaded.ActiveSceneId);
        Assert.Empty(loaded.Scenes[0].Playback);
    }

    [Fact]
    public void UiSettingsStore_RoundTripAndNormalizesBadValues()
    {
        var (paths, log) = NewEnvironment();
        var store = new UiSettingsStore(paths, log);
        var cfg = store.Load();
        Assert.False(cfg.OnboardingCompleted);
        Assert.Equal("playback", cfg.LastFlyoutTab);
        Assert.Equal("dark", cfg.Theme);

        cfg.OnboardingCompleted = true;
        cfg.LastFlyoutTab = "microphone";
        cfg.LogLevel = "debug";
        cfg.Theme = "light";
        cfg.Window.Width = 1280;
        cfg.Window.Height = 800;
        store.Save(cfg);

        var loaded = new UiSettingsStore(paths, log).Load();
        Assert.True(loaded.OnboardingCompleted);
        Assert.Equal("microphone", loaded.LastFlyoutTab);
        Assert.Equal("debug", loaded.LogLevel);
        Assert.Equal("light", loaded.Theme);
        Assert.Equal(1280, loaded.Window.Width);

        // Force invalid values in the file and expect normalization.
        File.WriteAllText(paths.UiPath, """{"onboardingCompleted":true,"lastFlyoutTab":"bogus","logLevel":"nope","bufferProfile":"weird","theme":"neon","window":{"width":10,"height":10}}""");
        var normalized = new UiSettingsStore(paths, log).Load();
        Assert.Equal("playback", normalized.LastFlyoutTab);
        Assert.Equal("info", normalized.LogLevel);
        Assert.Equal("stable", normalized.BufferProfile);
        Assert.Equal("dark", normalized.Theme);
        Assert.Equal(1180, normalized.Window.Width);
        Assert.Equal(760, normalized.Window.Height);
    }

    [Fact]
    public void UiSettingsStore_CorruptPrimary_UsesBak()
    {
        var (paths, log) = NewEnvironment();
        var store = new UiSettingsStore(paths, log);
        store.Save(new UiConfig { OnboardingCompleted = false, LastFlyoutTab = "playback" });
        store.Save(new UiConfig { OnboardingCompleted = true, LastFlyoutTab = "microphone" }); // .bak holds previous
        File.WriteAllText(paths.UiPath, "bad json");

        var loaded = store.Load();

        Assert.False(loaded.OnboardingCompleted);
        Assert.Equal("playback", loaded.LastFlyoutTab);
    }

    [Fact]
    public void UiSettingsStore_CorruptEverything_ReturnsDefaults()
    {
        var (paths, log) = NewEnvironment();
        paths.EnsureCreated();
        File.WriteAllText(paths.UiPath, "bad");
        File.WriteAllText(paths.UiPath + ".bak", "also bad");

        var loaded = new UiSettingsStore(paths, log).Load();

        Assert.False(loaded.OnboardingCompleted);
        Assert.Equal("playback", loaded.LastFlyoutTab);
        Assert.Equal("info", loaded.LogLevel);
    }
}
