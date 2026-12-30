using System.Diagnostics;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Storage;
using Microsoft.Win32;

namespace AudioRoute.App.Updates;

public sealed class UpdateService
{
    private readonly AppPaths _paths;
    private readonly AppLog _log;
    private readonly IUpdateReleaseClient _client;

    public UpdateService(AppPaths paths, AppLog log, bool? installedEdition = null)
        : this(paths, log, new ReleaseApiClient(), installedEdition)
    {
    }

    public UpdateService(AppPaths paths, AppLog log, IUpdateReleaseClient client, bool? installedEdition = null)
    {
        _paths = paths;
        _log = log;
        _client = client;
        IsInstalledEdition = installedEdition ?? DetectInstalledEdition();
    }

    public bool IsInstalledEdition { get; }

    /// <summary>
    /// Lightweight startup check: query GitHub first, fall back to Gitee.
    /// Does not run the download speed probe or surface errors to the user.
    /// </summary>
    public async Task<UpdateCheckResult?> CheckForUpdatesOnStartupAsync(CancellationToken cancellationToken = default)
    {
        foreach (var source in new[] { UpdateSource.GitHub, UpdateSource.Gitee })
        {
            var name = UpdateSources.DisplayName(source);
            try
            {
                var release = await _client.GetLatestAsync(source, cancellationToken).ConfigureAwait(false);
                if (release is null)
                {
                    _log.Debug("update", $"启动检查：{name} 暂无已发布版本。");
                    continue;
                }

                var result = Evaluate(AppVersion.Current, release, IsInstalledEdition, source);
                var message = result.Outcome switch
                {
                    UpdateCheckOutcome.UpToDate => $"已是最新版本（{UpdateVersion.FormatDisplay(result.LatestVersion)}，源：{name}）。",
                    UpdateCheckOutcome.NewerThanLatest => $"当前版本 {AppVersion.DisplayWithV} 高于 {name} 最新发布 {UpdateVersion.FormatDisplay(result.LatestVersion)}。",
                    _ => $"发现新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}（源：{name}）。"
                };
                _log.Info("update", "启动检查：" + message);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _log.Debug("update", $"启动检查（{name}）失败：{ex.Message}");
            }
        }

        return null;
    }

    public static UpdateNotification? CreateStartupUpdateNotification(UpdateCheckResult result)
    {
        if (result.Outcome != UpdateCheckOutcome.UpdateAvailable || result.LatestVersion is null) return null;
        var latest = UpdateVersion.FormatDisplay(result.LatestVersion);
        var current = UpdateVersion.FormatDisplay(result.CurrentVersion);
        return new UpdateNotification(
            "AudioRoute 有新版本可用",
            $"{latest} 已发布（当前 {current}）。点击此通知打开设置页检查更新。");
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default, IProgress<string>? status = null)
    {
        _log.Info("update", $"开始检查更新（当前版本 {AppVersion.Display}，{(IsInstalledEdition ? "安装版" : "便携版")}）。");
        var probes = new List<SourceProbeResult>();
        var candidates = new[] { UpdateSource.GitHub, UpdateSource.Gitee };

        foreach (var source in candidates)
        {
            var name = UpdateSources.DisplayName(source);
            var threshold = UpdateSources.MinSpeedBps(source);
            status?.Report(source == UpdateSource.GitHub
                ? "正在检测 GitHub 连通性与下载速度（要求 ≥ 1 MB/s）…"
                : "GitHub 未达标，正在检测 Gitee 镜像（要求 ≥ 500 KB/s）…");

            try
            {
                var release = await _client.GetLatestAsync(source, cancellationToken).ConfigureAwait(false);
                if (release is null)
                {
                    var reason = "暂无已发布版本，无法测速";
                    probes.Add(new SourceProbeResult { Source = source, Success = false, SpeedBps = 0, Message = reason });
                    _log.Warn("update", $"{name} 未达标：{reason}");
                    continue;
                }

                var asset = UpdateAssetSelector.Select(release.Assets, IsInstalledEdition);
                if (asset is null)
                {
                    var reason = "未找到适合当前版本的更新包，无法测速";
                    probes.Add(new SourceProbeResult { Source = source, Success = false, SpeedBps = 0, Message = reason });
                    _log.Warn("update", $"{name} 未达标：{reason}");
                    continue;
                }

                status?.Report($"{name} 可访问，正在实测下载速度…");
                var speed = await _client.MeasureDownloadSpeedBpsAsync(source, asset.DownloadUrl, cancellationToken).ConfigureAwait(false);
                if (IsSourceSpeedAcceptable(source, speed))
                {
                    probes.Add(new SourceProbeResult
                    {
                        Source = source,
                        Success = true,
                        SpeedBps = speed,
                        Message = $"测速 {FormatSpeed(speed)}，达标"
                    });
                    _log.Info("update", $"选用更新源 {name}，测速 {FormatSpeed(speed)}（阈值 ≥ {UpdateSources.ThresholdLabel(source)}）。");
                    var result = Evaluate(AppVersion.Current, release, IsInstalledEdition, source, speed, probes);
                    _log.Info("update", result.Outcome switch
                    {
                        UpdateCheckOutcome.UpToDate => $"已是最新版本（{UpdateVersion.FormatDisplay(result.LatestVersion)}，源：{result.SourceDisplayName}）。",
                        UpdateCheckOutcome.NewerThanLatest => $"当前版本 {AppVersion.Display} 高于 {result.SourceDisplayName} 最新发布 {UpdateVersion.FormatDisplay(result.LatestVersion)}。",
                        _ => $"发现新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}（源：{result.SourceDisplayName}）。"
                    });
                    return result;
                }

                var failReason = speed <= 0
                    ? $"测速失败（未获得有效速度，要求 ≥ {UpdateSources.ThresholdLabel(source)}）"
                    : $"下载速度 {FormatSpeed(speed)}，低于要求的 {UpdateSources.ThresholdLabel(source)}";
                probes.Add(new SourceProbeResult { Source = source, Success = false, SpeedBps = speed, Message = failReason });
                _log.Warn("update", $"{name} 未达标：{failReason}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var message = ex is OperationCanceledException ? "连接或测速超时" : ex.Message;
                probes.Add(new SourceProbeResult { Source = source, Success = false, SpeedBps = 0, Message = message });
                _log.Warn("update", $"{name} 检测失败：{message}");
            }
        }

        var summary = string.Join("；", probes.Select(p => $"{p.DisplayName}：{p.Message}"));
        _log.Warn("update", "检查失败：" + summary);
        throw new UpdateException("检查失败：" + summary);
    }

    public async Task<string> DownloadUpdateAsync(UpdateCheckResult result, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken = default)
    {
        var asset = result.Asset ?? throw new InvalidOperationException("没有可下载的更新包。");
        var fileName = SanitizeFileName(asset.Name);
        if (string.IsNullOrWhiteSpace(fileName)) throw new UpdateException("更新包文件名无效。");
        Directory.CreateDirectory(_paths.UpdatesDir);
        var destination = Path.Combine(_paths.UpdatesDir, fileName);
        _log.Info("update", $"开始下载更新包（源：{result.SourceDisplayName}）：{fileName}");
        await _client.DownloadAsync(asset, destination, progress, cancellationToken).ConfigureAwait(false);
        _log.Info("update", $"更新包下载完成：{destination}");
        return destination;
    }

    public static UpdateCheckResult Evaluate(
        Version currentVersion,
        ReleaseInfo? release,
        bool installedEdition,
        UpdateSource source = UpdateSource.Gitee,
        double speedBps = 0,
        IReadOnlyList<SourceProbeResult>? probes = null)
    {
        var current = UpdateVersion.Normalize(currentVersion);
        if (release is null)
        {
            return new UpdateCheckResult
            {
                Outcome = UpdateCheckOutcome.NoRelease,
                CurrentVersion = current,
                IsInstalledEdition = installedEdition,
                ReleasePageUrl = ReleaseApiClient.GetReleasesPageUrl(source),
                Source = source,
                SpeedBps = speedBps,
                ProbeResults = probes ?? Array.Empty<SourceProbeResult>()
            };
        }

        if (!UpdateVersion.TryParseTag(release.TagName, out var latest))
        {
            throw new UpdateException($"无法识别更新源的 Release 版本号：{release.TagName}");
        }

        var pageUrl = string.IsNullOrWhiteSpace(release.HtmlUrl) ? ReleaseApiClient.GetReleasesPageUrl(source) : release.HtmlUrl;
        var comparison = current.CompareTo(latest);
        if (comparison < 0)
        {
            return new UpdateCheckResult
            {
                Outcome = UpdateCheckOutcome.UpdateAvailable,
                CurrentVersion = current,
                LatestVersion = latest,
                Release = release,
                Asset = UpdateAssetSelector.Select(release.Assets, installedEdition),
                IsInstalledEdition = installedEdition,
                ReleasePageUrl = pageUrl,
                Source = source,
                SpeedBps = speedBps,
                ProbeResults = probes ?? Array.Empty<SourceProbeResult>()
            };
        }

        return new UpdateCheckResult
        {
            Outcome = comparison > 0 ? UpdateCheckOutcome.NewerThanLatest : UpdateCheckOutcome.UpToDate,
            CurrentVersion = current,
            LatestVersion = latest,
            Release = release,
            IsInstalledEdition = installedEdition,
            ReleasePageUrl = pageUrl,
            Source = source,
            SpeedBps = speedBps,
            ProbeResults = probes ?? Array.Empty<SourceProbeResult>()
        };
    }

    public static bool IsSourceSpeedAcceptable(UpdateSource source, double speedBps)
        => speedBps > 0 && speedBps >= UpdateSources.MinSpeedBps(source);

    public static string FormatSpeed(double bytesPerSecond)
    {
        var value = Math.Max(0, bytesPerSecond);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return value < 1024.0 * 1024.0
            ? (value / 1024.0).ToString("0", culture) + " KB/s"
            : (value / (1024.0 * 1024.0)).ToString("0.00", culture) + " MB/s";
    }

    public static bool DetectInstalledEdition()
    {
        try
        {
            var baseDir = NormalizeDirectory(AppContext.BaseDirectory);
            if (string.IsNullOrEmpty(baseDir)) return false;

            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null) return false;
            foreach (var name in uninstall.GetSubKeyNames())
            {
                try
                {
                    using var sub = uninstall.OpenSubKey(name);
                    if (sub?.GetValue("DisplayName") is not string displayName) continue;
                    if (!string.Equals(displayName.Trim(), "AudioRoute", StringComparison.OrdinalIgnoreCase)) continue;
                    if (sub.GetValue("InstallLocation") is not string location) continue;
                    if (string.Equals(NormalizeDirectory(location), baseDir, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch
                {
                    // Skip malformed ARP entries.
                }
            }
        }
        catch
        {
            // Registry unavailable; fall back to portable behavior.
        }

        return false;
    }

    public static void LaunchInstaller(string msiPath)
    {
        if (!File.Exists(msiPath)) throw new FileNotFoundException("更新安装包不存在。", msiPath);
        var startInfo = new ProcessStartInfo("msiexec.exe")
        {
            Arguments = $"/i \"{msiPath}\"",
            UseShellExecute = true,
            Verb = "runas"
        };
        Process.Start(startInfo);
    }

    public static void OpenFileLocation(string path)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new UpdateException("链接地址无效。");
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private static string SanitizeFileName(string name)
    {
        var file = Path.GetFileName(name.Trim());
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            file = file.Replace(c, '_');
        }

        return file;
    }

    private static string NormalizeDirectory(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }
        catch
        {
            return string.Empty;
        }
    }
}
