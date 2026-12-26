using System.Text;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Models;

namespace AudioRoute.App.Storage;

public sealed class RouteStore
{
    private const int BackupKeep = 3;
    private readonly AppPaths _paths;
    private readonly AppLog _log;

    public RouteStore(AppPaths paths, AppLog log)
    {
        _paths = paths;
        _log = log;
    }

    public string? LastLoadWarning { get; private set; }

    public RoutesConfig Load()
    {
        LastLoadWarning = null;
        _paths.EnsureCreated();

        var (config, warning) = TryLoadFile(_paths.RoutesPath);
        if (config is not null)
        {
            LastLoadWarning = warning;
            if (warning is not null) _log.Warn("storage", warning);
            return Normalize(config);
        }

        // Primary missing or corrupt: try newest backups.
        foreach (var backup in EnumerateBackups().OrderByDescending(File.GetLastWriteTimeUtc))
        {
            var (backupConfig, _) = TryLoadFile(backup);
            if (backupConfig is null) continue;

            QuarantineCorruptPrimary();
            LastLoadWarning = $"主配置无法读取，已从备份恢复：{Path.GetFileName(backup)}";
            _log.Warn("storage", LastLoadWarning);
            return Normalize(backupConfig);
        }

        if (File.Exists(_paths.RoutesPath))
        {
            QuarantineCorruptPrimary();
            LastLoadWarning = "配置损坏且没有可用备份，已使用默认配置（原文件已留存）。";
            _log.Error("storage", LastLoadWarning);
        }
        else
        {
            _log.Info("storage", "未找到 routes.json，使用默认配置。");
        }

        return Normalize(new RoutesConfig());
    }

    public void Save(RoutesConfig config)
    {
        Normalize(config);
        var json = AtomicJsonFile.Serialize(config);

        if (File.Exists(_paths.RoutesPath))
        {
            BackupExisting(_paths.RoutesPath, "routes");
        }

        AtomicJsonFile.WriteAllText(_paths.RoutesPath, json);
    }

    /// <summary>Checks whether persisted rules reference valid app/endpoint data. Used by tests.</summary>
    public static bool IsValid(RoutesConfig config)
        => config.Scenes.Count > 0
           && config.Scenes.All(s => !string.IsNullOrWhiteSpace(s.Id))
           && config.Scenes.SelectMany(s => s.Playback).All(r =>
               !string.IsNullOrWhiteSpace(r.App.Key) && !string.IsNullOrWhiteSpace(r.PrimaryEndpointId));

    private static RoutesConfig Normalize(RoutesConfig config)
    {
        config.SchemaVersion = 1;
        config.Scenes ??= new List<SceneConfig>();
        config.DevicePrefs ??= new DevicePrefs();
        config.DevicePrefs.HiddenPlayback ??= new List<string>();
        config.DevicePrefs.HiddenCapture ??= new List<string>();
        config.DevicePrefs.Aliases ??= new Dictionary<string, string>();

        foreach (var scene in config.Scenes)
        {
            scene.Playback ??= new List<PlaybackRule>();
            scene.Playback = scene.Playback
                .Where(r => r is not null && r.App is not null && !string.IsNullOrWhiteSpace(r.App.Key) && !string.IsNullOrWhiteSpace(r.PrimaryEndpointId))
                .ToList();
            foreach (var rule in scene.Playback)
            {
                rule.App.DisplayName ??= string.Empty;
                rule.App.Kind = string.IsNullOrWhiteSpace(rule.App.Kind) ? "exe" : rule.App.Kind;
                rule.PrimaryEndpointName ??= string.Empty;
                rule.Sends ??= new List<SendRule>();
                rule.Volume = Math.Clamp(rule.Volume, 0.0, 1.0);
            }
        }

        config.EnsureDefaultScene();
        return config;
    }

    private (RoutesConfig? Config, string? Warning) TryLoadFile(string path)
    {
        if (!File.Exists(path)) return (null, null);
        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json)) return (null, "配置文件为空");
            var config = AtomicJsonFile.Deserialize<RoutesConfig>(json);
            if (config is null) return (null, "配置文件内容为空");
            if (config.SchemaVersion > 1)
            {
                return (null, $"配置文件版本 {config.SchemaVersion} 高于当前程序支持的版本 1");
            }

            if (!IsValid(config)) return (null, "配置文件缺少必要字段");
            return (config, null);
        }
        catch (Exception ex)
        {
            _log.Warn("storage", $"读取配置失败 {Path.GetFileName(path)}: {ex.Message}");
            return (null, $"读取配置失败：{ex.Message}");
        }
    }

    private IEnumerable<string> EnumerateBackups()
    {
        if (!Directory.Exists(_paths.BackupsDir)) yield break;
        foreach (var f in Directory.EnumerateFiles(_paths.BackupsDir, "routes.*.json"))
        {
            if (!f.EndsWith(".corrupt", StringComparison.OrdinalIgnoreCase)) yield return f;
        }
    }

    private void QuarantineCorruptPrimary()
    {
        if (!File.Exists(_paths.RoutesPath)) return;
        try
        {
            var target = Path.Combine(_paths.ConfigDir, $"routes.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Move(_paths.RoutesPath, target, overwrite: true);
        }
        catch (Exception ex)
        {
            _log.Warn("storage", $"留存损坏配置失败: {ex.Message}");
        }
    }

    private void BackupExisting(string path, string stem)
    {
        try
        {
            Directory.CreateDirectory(_paths.BackupsDir);
            var name = $"{stem}.{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.json";
            var dest = Path.Combine(_paths.BackupsDir, name);
            File.Copy(path, dest, overwrite: true);

            var all = Directory.EnumerateFiles(_paths.BackupsDir, $"{stem}.*.json")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToList();
            foreach (var old in all.Skip(BackupKeep))
            {
                try { File.Delete(old); } catch { /* best effort */ }
            }
        }
        catch (Exception ex)
        {
            _log.Warn("storage", $"备份旧配置失败: {ex.Message}");
        }
    }
}
