using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AudioRoute.App.Controls;
using AudioRoute.App.Core;
using AudioRoute.App.Shell;
using AudioRoute.App.Themes;
using AudioRoute.App.Updates;

namespace AudioRoute.App.Views;

public partial class SettingsView : UserControl, IAudioRoutePage
{
    private readonly AudioRouteController _controller;
    private readonly AutostartService _autostart = new();
    private readonly DispatcherTimer _feedbackTimer;
    private UpdateService? _updateService;
    private UpdateCheckResult? _updateResult;
    private CancellationTokenSource? _updateCts;
    private string? _downloadedUpdatePath;
    private bool _checkingUpdate;
    private bool _downloadingUpdate;
    private bool _updating;

    public SettingsView(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();
        _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            FeedbackBanner.Visibility = Visibility.Collapsed;
        };
    }

    public void RefreshFromController()
    {
        _updating = true;
        try
        {
            var ui = _controller.GetUiSettings();
            var autostart = _autostart.IsEnabled();
            AutostartCheck.IsChecked = autostart;
            FallbackCheck.IsChecked = ui.PlaybackFallbackToDefault;
            DataDirTextBox.Text = _controller.Paths.Root;
            DataDirTextBox.ToolTip = _controller.Paths.Root;

            VersionText.Text = $"AudioRoute {AppVersion.Display}";
            UpdateCurrentVersionText.Text = $"当前版本 {AppVersion.DisplayWithV} · {(GetUpdateService().IsInstalledEdition ? "安装版" : "便携版")}";

            UpdateLogButtons(ui.LogLevel);
            UpdateThemeButtons(ui.Theme);
        }
        finally
        {
            _updating = false;
        }
    }

    private void UpdateThemeButtons(string theme)
    {
        var current = ThemeManager.Normalize(theme);
        var primary = (Style)FindResource("AR.Button.Primary");
        var secondary = (Style)FindResource("AR.Button.Secondary");
        ThemeDarkButton.Style = current == ThemeManager.Dark ? primary : secondary;
        ThemeLightButton.Style = current == ThemeManager.Light ? primary : secondary;
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string theme }) return;
        var normalized = ThemeManager.Normalize(theme);
        if (normalized == ThemeManager.Current)
        {
            UpdateThemeButtons(normalized);
            return;
        }

        _controller.SetUiSettings(ui => ui.Theme = normalized);
        ThemeManager.Apply(normalized);
        UpdateThemeButtons(normalized);
        ShowFeedback(normalized == ThemeManager.Light ? "已切换为浅色皮肤（浅蓝白 · Windows 主题蓝）。" : "已切换为深色皮肤（深蓝黑）。", warning: false);
    }

    private void UpdateLogButtons(string level)
    {
        var primary = (Style)FindResource("AR.Button.Primary");
        var secondary = (Style)FindResource("AR.Button.Secondary");
        foreach (var button in new[] { LogDebugButton, LogInfoButton, LogWarnButton })
        {
            button.Style = string.Equals((string?)button.Tag, level, StringComparison.OrdinalIgnoreCase) ? primary : secondary;
        }
    }

    private void AutostartCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var enable = AutostartCheck.IsChecked == true;
        var ok = _autostart.SetEnabled(enable);
        if (!ok)
        {
            AutostartCheck.IsChecked = _autostart.IsEnabled();
            ShowFeedback("修改开机自启失败，请检查当前用户注册表权限。", warning: true);
            return;
        }

        ShowFeedback(enable ? "已开启开机自启：登录后 AudioRoute 会静默驻留托盘。" : "已关闭开机自启。", warning: false);
    }

    private void FallbackCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var enable = FallbackCheck.IsChecked == true;
        _controller.SetUiSettings(ui => ui.PlaybackFallbackToDefault = enable);
        _controller.ReapplyAll();
        ShowFeedback(enable ? "已开启：目标设备断开时自动回退到系统默认输出。" : "已关闭自动回退：目标设备断开时将保持等待，直到设备恢复或手动改选。", warning: false);
    }

    private void LogLevel_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string level }) return;
        _controller.SetUiSettings(ui => ui.LogLevel = level);
        UpdateLogButtons(level);
        ShowFeedback($"日志级别已设为「{DisplayLevel(level)}」。", warning: false);
    }

    private static string DisplayLevel(string level) => level switch
    {
        "debug" => "调试",
        "warn" => "警告",
        _ => "信息"
    };

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _controller.Paths.EnsureCreated();
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_controller.Paths.Root}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowFeedback("无法打开数据目录：" + ex.Message, warning: true);
        }
    }

    // ---------------------------------------------------------------- updates

    private UpdateService GetUpdateService()
        => _updateService ??= new UpdateService(_controller.Paths, _controller.Log);

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingUpdate || _downloadingUpdate) return;

        _updateCts?.Dispose();
        var cts = new CancellationTokenSource();
        _updateCts = cts;
        _checkingUpdate = true;
        _updateResult = null;
        _downloadedUpdatePath = null;
        UpdateAvailablePanel.Visibility = Visibility.Collapsed;
        UpdateProgressPanel.Visibility = Visibility.Collapsed;
        SetUpdateStatus("正在检测 GitHub 连通性与下载速度（要求 ≥ 1 MB/s）…");
        ApplyUpdateControlState();
        var statusProgress = new Progress<string>(msg => SetUpdateStatus(msg));

        try
        {
            var result = await GetUpdateService().CheckForUpdatesAsync(cts.Token, statusProgress);
            if (cts.Token.IsCancellationRequested) return;
            _updateResult = result;
            ApplyUpdateResult(result);
        }
        catch (OperationCanceledException) when (cts.Token.IsCancellationRequested)
        {
            SetUpdateStatus("已取消检查更新。");
        }
        catch (OperationCanceledException)
        {
            SetUpdateStatus("检查失败：检测过程超时，请检查网络后重试。", danger: true);
            _controller.AddEvent("WARN", "update", "检查失败：检测过程超时。");
        }
        catch (Exception ex)
        {
            var message = ex.Message.StartsWith("检查失败", StringComparison.Ordinal)
                ? ex.Message
                : "检查更新失败：" + ex.Message;
            SetUpdateStatus(message, danger: true);
            _controller.AddEvent("WARN", "update", message);
        }
        finally
        {
            if (ReferenceEquals(_updateCts, cts))
            {
                _updateCts = null;
                cts.Dispose();
            }

            _checkingUpdate = false;
            ApplyUpdateControlState();
        }
    }

    private void ApplyUpdateResult(UpdateCheckResult result)
    {
        switch (result.Outcome)
        {
            case UpdateCheckOutcome.NoRelease:
                SetUpdateStatus($"{result.SourceDisplayName} 暂无已发布的版本。");
                _controller.AddEvent("INFO", "update", $"{result.SourceDisplayName} 暂无已发布的版本。");
                break;

            case UpdateCheckOutcome.UpToDate:
                SetUpdateStatus($"当前已是最新版本（最新发布 {UpdateVersion.FormatDisplay(result.LatestVersion)}）。\n{BuildSourceSummary(result)}", accent: true);
                _controller.AddEvent("INFO", "update", $"检查更新：已是最新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}（{result.SourceDisplayName}）。");
                break;

            case UpdateCheckOutcome.NewerThanLatest:
                SetUpdateStatus($"当前版本高于最新发布（{UpdateVersion.FormatDisplay(result.LatestVersion)}），无需更新。\n{BuildSourceSummary(result)}", accent: true);
                _controller.AddEvent("INFO", "update", $"当前版本 {AppVersion.Display} 高于 {result.SourceDisplayName} 最新发布 {UpdateVersion.FormatDisplay(result.LatestVersion)}。");
                break;

            case UpdateCheckOutcome.UpdateAvailable:
                ShowAvailableUpdate(result);
                break;
        }
    }

    private void ShowAvailableUpdate(UpdateCheckResult result)
    {
        var release = result.Release;
        if (release is null) return;

        UpdateAvailablePanel.Visibility = Visibility.Visible;
        UpdateLatestTitleText.Text = $"发现新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}";
        var editionText = result.IsInstalledEdition ? "安装版（MSI）" : "便携版（ZIP）";
        if (result.Asset is not null)
        {
            var size = result.Asset.Size is > 0 ? $" · {FormatBytes(result.Asset.Size.Value)}" : string.Empty;
            UpdateLatestMetaText.Text = $"当前 {AppVersion.DisplayWithV} → 最新 {UpdateVersion.FormatDisplay(result.LatestVersion)} · {editionText}\n{BuildSourceSummary(result)} · {result.Asset.Name}{size}";
            DownloadUpdateButton.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateLatestMetaText.Text = $"当前 {AppVersion.DisplayWithV} → 最新 {UpdateVersion.FormatDisplay(result.LatestVersion)}，但该版本未提供适合{editionText}的更新包，请点击「打开发布页」手动下载。";
            DownloadUpdateButton.Visibility = Visibility.Collapsed;
        }

        UpdateProgressPanel.Visibility = Visibility.Collapsed;
        var notes = release.Body.Trim();
        if (notes.Length > 4000) notes = notes[..4000] + "\n…";
        UpdateNotesText.Text = notes;
        UpdateNotesBox.Visibility = string.IsNullOrWhiteSpace(notes) ? Visibility.Collapsed : Visibility.Visible;
        SetUpdateStatus($"发现新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}，可在下方下载。\n{BuildSourceSummary(result)}", accent: true);
        _controller.AddEvent("INFO", "update", $"发现新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}（当前 {AppVersion.DisplayWithV}）。");
        ApplyUpdateControlState();
    }

    private async void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingUpdate || _downloadingUpdate) return;
        var result = _updateResult;
        var asset = result?.Asset;
        if (result is null || asset is null) return;

        if (!string.IsNullOrEmpty(_downloadedUpdatePath) && File.Exists(_downloadedUpdatePath))
        {
            CompleteUpdateDownload(result, _downloadedUpdatePath);
            return;
        }

        _updateCts?.Dispose();
        var cts = new CancellationTokenSource();
        _updateCts = cts;
        _downloadingUpdate = true;
        UpdateProgressPanel.Visibility = Visibility.Visible;
        UpdateProgressBar.Value = 0;
        UpdateProgressText.Text = "正在准备下载…";
        SetUpdateStatus($"正在从 {result.SourceDisplayName} 下载 {asset.Name}…");
        ApplyUpdateControlState();

        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            if (!_downloadingUpdate) return;
            if (p.TotalBytes is > 0)
            {
                var percent = Math.Clamp(p.ReceivedBytes * 100.0 / p.TotalBytes.Value, 0, 100);
                UpdateProgressBar.Value = percent;
                UpdateProgressText.Text = $"{FormatBytes(p.ReceivedBytes)} / {FormatBytes(p.TotalBytes.Value)}（{percent:0}%）";
            }
            else
            {
                UpdateProgressBar.Value = 0;
                UpdateProgressText.Text = $"已下载 {FormatBytes(p.ReceivedBytes)}";
            }
        });

        try
        {
            var path = await GetUpdateService().DownloadUpdateAsync(result, progress, cts.Token);
            if (cts.Token.IsCancellationRequested) return;
            _downloadedUpdatePath = path;
            UpdateProgressBar.Value = 100;
            UpdateProgressText.Text = $"下载完成：{FormatBytes(new FileInfo(path).Length)}";
            _controller.AddEvent("INFO", "update", $"已下载更新包：{path}");
            _downloadingUpdate = false;
            CompleteUpdateDownload(result, path);
        }
        catch (OperationCanceledException) when (cts.Token.IsCancellationRequested)
        {
            SetUpdateStatus("已取消下载更新。");
            UpdateProgressPanel.Visibility = Visibility.Collapsed;
            _controller.AddEvent("INFO", "update", "已取消下载更新。");
        }
        catch (OperationCanceledException)
        {
            SetUpdateStatus("下载更新超时（30 分钟），请检查网络后重试。", warning: true);
            UpdateProgressText.Text = "下载超时，可点击按钮重试。";
            _controller.AddEvent("WARN", "update", "下载更新超时。");
        }
        catch (Exception ex)
        {
            SetUpdateStatus("下载更新失败：" + ex.Message, warning: true);
            UpdateProgressText.Text = "下载失败，可点击按钮重试。";
            _controller.AddEvent("WARN", "update", "下载更新失败：" + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_updateCts, cts))
            {
                _updateCts = null;
                cts.Dispose();
            }

            _downloadingUpdate = false;
            ApplyUpdateControlState();
        }
    }

    private void CompleteUpdateDownload(UpdateCheckResult result, string path)
    {
        if (!result.IsInstalledEdition)
        {
            SetUpdateStatus($"便携版更新包已下载：{path}。请退出 AudioRoute 后解压覆盖原目录（配置与规则保留）。", accent: true);
            try
            {
                UpdateService.OpenFileLocation(path);
            }
            catch (Exception ex)
            {
                _controller.AddEvent("WARN", "update", "打开更新包所在目录失败：" + ex.Message);
            }

            ApplyUpdateControlState();
            return;
        }

        try
        {
            SetUpdateStatus("下载完成，正在启动安装程序（需要管理员权限）…", accent: true);
            UpdateService.LaunchInstaller(path);
            _controller.AddEvent("INFO", "update", "已启动安装程序，当前进程即将退出以完成更新。");
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _controller.RequestExit()));
        }
        catch (Exception ex)
        {
            SetUpdateStatus($"已下载到 {path}，但启动安装程序失败：{ex.Message}。可点击「安装更新」重试。", warning: true);
            _controller.AddEvent("WARN", "update", "启动更新安装程序失败：" + ex.Message);
        }
        finally
        {
            ApplyUpdateControlState();
        }
    }

    private void UpdateCancel_Click(object sender, RoutedEventArgs e)
    {
        if (!_downloadingUpdate) return;
        UpdateCancelButton.IsEnabled = false;
        _updateCts?.Cancel();
    }

    private void UpdateReleasePage_Click(object sender, RoutedEventArgs e)
    {
        var url = _updateResult?.ReleasePageUrl;
        if (string.IsNullOrWhiteSpace(url)) url = ReleaseApiClient.GetReleasesPageUrl(_updateResult?.Source ?? UpdateSource.GitHub);
        try
        {
            UpdateService.OpenUrl(url);
        }
        catch (Exception ex)
        {
            SetUpdateStatus("无法打开发布页：" + ex.Message, warning: true);
            _controller.AddEvent("WARN", "update", "打开发布页失败：" + ex.Message);
        }
    }

    private void ApplyUpdateControlState()
    {
        var busy = _checkingUpdate || _downloadingUpdate;
        CheckUpdateButton.IsEnabled = !busy;
        CheckUpdateButton.Content = _checkingUpdate ? "检查中…" : "检查更新";
        UpdateReleasePageButton.IsEnabled = !busy;
        UpdateCancelButton.Visibility = _downloadingUpdate ? Visibility.Visible : Visibility.Collapsed;
        UpdateCancelButton.IsEnabled = _downloadingUpdate;

        var hasAsset = _updateResult?.Asset is not null;
        DownloadUpdateButton.Visibility = hasAsset && _updateResult?.Outcome == UpdateCheckOutcome.UpdateAvailable
            ? Visibility.Visible
            : Visibility.Collapsed;
        DownloadUpdateButton.IsEnabled = !busy && hasAsset;

        if (!hasAsset || _updateResult is null) return;
        var downloaded = !string.IsNullOrEmpty(_downloadedUpdatePath) && File.Exists(_downloadedUpdatePath);
        if (_downloadingUpdate)
        {
            DownloadUpdateButton.Content = "下载中…";
        }
        else if (_updateResult.IsInstalledEdition)
        {
            DownloadUpdateButton.Content = downloaded ? "安装更新" : "下载并安装";
        }
        else
        {
            DownloadUpdateButton.Content = downloaded ? "打开所在文件夹" : "下载便携版";
        }
    }

    private void SetUpdateStatus(string message, bool warning = false, bool accent = false, bool danger = false)
    {
        UpdateStatusText.Text = message;
        UpdateStatusText.Foreground = (Brush)FindResource(danger ? "AR.Danger" : warning ? "AR.Warning" : accent ? "AR.Accent" : "AR.Text.Secondary");
    }

    private static string BuildSourceSummary(UpdateCheckResult result)
    {
        var text = $"更新源：{result.SourceDisplayName} · 测速 {UpdateService.FormatSpeed(result.SpeedBps)}";
        if (result.Source == UpdateSource.Gitee) text += "（GitHub 未达标，已自动切换）";
        return text;
    }

    internal static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L)
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
        if (bytes >= 1024)
            return (bytes / 1024.0).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " KB";
        return $"{bytes} B";
    }

    private void ShowFeedback(string message, bool warning)
    {
        FeedbackBannerStyler.Show(FeedbackBanner, FeedbackText, message, warning);
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }
}
