using AudioRoute.App.Diagnostics;
using AudioRoute.App.Models;

namespace AudioRoute.App.Storage;

public sealed class UiSettingsStore
{
    private readonly AppPaths _paths;
    private readonly AppLog _log;

    public UiSettingsStore(AppPaths paths, AppLog log)
    {
        _paths = paths;
        _log = log;
    }

    public UiConfig Load()
    {
        _paths.EnsureCreated();
        foreach (var candidate in new[] { _paths.UiPath, _paths.UiPath + ".bak" })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var json = File.ReadAllText(candidate);
                var cfg = AtomicJsonFile.Deserialize<UiConfig>(json);
                if (cfg is not null)
                {
                    if (candidate != _paths.UiPath)
                    {
                        _log.Warn("storage", "ui.json 读取失败，已从 .bak 恢复。");
                    }

                    return Normalize(cfg);
                }
            }
            catch (Exception ex)
            {
                _log.Warn("storage", $"读取 {Path.GetFileName(candidate)} 失败: {ex.Message}");
            }
        }

        return new UiConfig();
    }

    public void Save(UiConfig config)
    {
        try
        {
            Directory.CreateDirectory(_paths.ConfigDir);
            if (File.Exists(_paths.UiPath))
            {
                File.Copy(_paths.UiPath, _paths.UiPath + ".bak", overwrite: true);
            }

            AtomicJsonFile.WriteAllText(_paths.UiPath, AtomicJsonFile.Serialize(config));
        }
        catch (Exception ex)
        {
            _log.Error("storage", $"保存 ui.json 失败: {ex.Message}");
        }
    }

    private static UiConfig Normalize(UiConfig cfg)
    {
        cfg.SchemaVersion = 1;
        cfg.Window ??= new WindowPlacementConfig();
        if (cfg.Window.Width < 960 || cfg.Window.Height < 620)
        {
            cfg.Window.Width = 1180;
            cfg.Window.Height = 760;
        }

        if (cfg.LastFlyoutTab is not ("playback" or "microphone")) cfg.LastFlyoutTab = "playback";
        if (cfg.BufferProfile is not ("stable" or "lowLatency")) cfg.BufferProfile = "stable";
        if (cfg.LogLevel is not ("debug" or "info" or "warn" or "error")) cfg.LogLevel = "info";
        if (cfg.Theme is not ("dark" or "light")) cfg.Theme = "dark";
        return cfg;
    }
}
