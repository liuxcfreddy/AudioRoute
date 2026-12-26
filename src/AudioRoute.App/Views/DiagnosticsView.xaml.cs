using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Models;
using AudioRoute.App.Shell;

namespace AudioRoute.App.Views;

public partial class DiagnosticsView : UserControl, IAudioRoutePage
{
    private readonly AudioRouteController _controller;
    private readonly ObservableCollection<RouteEventItem> _events = new();
    private readonly DispatcherTimer _feedbackTimer;
    private string? _lastExportPath;

    public DiagnosticsView(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();
        EventsItemsControl.ItemsSource = _events;
        _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            FeedbackBanner.Visibility = Visibility.Collapsed;
        };
    }

    public void RefreshFromController()
    {
        var snap = _controller.Snapshot;
        var accent = (Brush)FindResource("AR.Accent");
        var success = (Brush)FindResource("AR.Success");
        var warning = (Brush)FindResource("AR.Warning");

        PolicyDot.Fill = snap.PolicyAvailable ? success : warning;
        PolicyDetail.Text = snap.PolicyAvailable
            ? $"可用（{snap.PolicyStatusText}）· 用于播放路由的按应用输出定向。"
            : $"不可用（{snap.PolicyStatusText}）· 播放矩阵将进入手动模式。";
        PolicyDetail.Foreground = snap.PolicyAvailable ? (Brush)FindResource("AR.Text.Secondary") : warning;

        MicSwitchDot.Fill = snap.DefaultDeviceAvailable ? success : warning;
        MicSwitchDetail.Text = snap.DefaultDeviceAvailable
            ? $"可用（{snap.DefaultDeviceStatusText}）· 用于全局切换默认输出与默认麦克风（主窗口、快控小窗、托盘菜单）。"
            : $"不可用（{snap.DefaultDeviceStatusText}）· 请使用 Windows 声音设置手动切换。";
        MicSwitchDetail.Foreground = snap.DefaultDeviceAvailable ? (Brush)FindResource("AR.Text.Secondary") : warning;

        var outputSame = string.Equals(snap.DefaultPlaybackId, snap.DefaultPlaybackCommId, StringComparison.OrdinalIgnoreCase)
                         && string.Equals(snap.DefaultPlaybackId, snap.DefaultPlaybackMultimediaId, StringComparison.OrdinalIgnoreCase);
        var outputDevice = snap.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, snap.DefaultPlaybackId, StringComparison.OrdinalIgnoreCase));
        var outputState = outputDevice is null ? string.Empty : (outputDevice.IsOnline ? " · 在线" : $" · {outputDevice.StateText}");
        DefaultOutputDetail.Text = (snap.DefaultPlaybackName ?? "无") + outputState + (outputSame ? "（默认输出、默认多媒体输出与默认通信输出）" : "（部分角色与其他输出设备不同）");
        DefaultOutputDetail.ToolTip = DefaultOutputDetail.Text;

        DefaultMicDetail.Text = string.Equals(snap.DefaultMicId, snap.DefaultCommMicId, StringComparison.OrdinalIgnoreCase)
            ? $"{snap.DefaultMicName ?? "无"}（默认输入与默认通信输入）"
            : $"默认输入：{snap.DefaultMicName ?? "无"}  ·  默认通信：{snap.DefaultCommMicName ?? "无"}";
        DefaultMicDetail.ToolTip = DefaultMicDetail.Text;

        _events.Clear();
        var events = _controller.Snapshot is null ? Array.Empty<RouteEventItem>() : GetEvents();
        foreach (var ev in events) _events.Add(ev);
        EventCountText.Text = $"{_events.Count} 条";
        NoEventsText.Visibility = _events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DataDirText.Text = "数据目录：" + _controller.Paths.Root;
        DataDirText.ToolTip = _controller.Paths.Root;
    }

    private IReadOnlyList<RouteEventItem> GetEvents()
    {
        // Controller events are exposed through the snapshot pipeline; keep a small helper that reads via a diagnostic zip-free path.
        return _controller.GetRecentEvents();
    }

    private void ReapplyButton_Click(object sender, RoutedEventArgs e)
    {
        var result = _controller.ReapplyAll();
        ShowFeedback(result.Message, warning: !result.Success, showFolder: false);
        RefreshFromController();
    }

    private async void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        var button = sender as Button;
        if (button is not null) button.IsEnabled = false;
        try
        {
            var path = await Task.Run(() => _controller.CreateDiagnosticsZip());
            _lastExportPath = path;
            _controller.SetUiSettings(ui => ui.LastExportDirectory = Path.GetDirectoryName(path));
            ShowFeedback("诊断包已导出：" + path, warning: false, showFolder: true);
        }
        catch (Exception ex)
        {
            ShowFeedback("导出诊断包失败：" + ex.Message, warning: true, showFolder: false);
        }
        finally
        {
            if (button is not null) button.IsEnabled = true;
        }
    }

    private void OpenExportFolder_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastExportPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_lastExportPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowFeedback("无法打开文件夹：" + ex.Message, warning: true, showFolder: false);
        }
    }

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "将清除所有已保存的播放路由，并清除 Windows 中按应用保存的输出端点覆盖。\n\n系统默认麦克风不会被修改。\n\n确定继续吗？",
            "还原所有系统修改",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        if (confirm != MessageBoxResult.OK) return;

        var result = await Task.Run(() => _controller.RestoreAllSystemChanges());
        ShowFeedback(result.Message, warning: !result.Success, showFolder: false);
        RefreshFromController();
    }

    private void OpenSoundSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowFeedback("无法打开 Windows 声音设置：" + ex.Message, warning: true, showFolder: false);
        }
    }

    private void OpenVolumeMixer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowFeedback("无法打开系统音量合成器：" + ex.Message, warning: true, showFolder: false);
        }
    }

    private void ShowFeedback(string message, bool warning, bool showFolder)
    {
        FeedbackText.Text = message;
        if (warning)
        {
            FeedbackBanner.Background = (Brush)FindResource("AR.WarningSoft");
            FeedbackBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFB, 0xBF, 0x24));
            FeedbackText.Foreground = (Brush)FindResource("AR.Warning");
        }
        else
        {
            FeedbackBanner.Background = (Brush)FindResource("AR.SuccessSoft");
            FeedbackBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0x4A, 0xDE, 0x80));
            FeedbackText.Foreground = (Brush)FindResource("AR.Success");
        }

        FeedbackBanner.BorderThickness = new Thickness(1);
        OpenExportFolderButton.Visibility = showFolder ? Visibility.Visible : Visibility.Collapsed;
        FeedbackBanner.Visibility = Visibility.Visible;
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }
}
