using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AudioRoute.App.Core;
using AudioRoute.App.Models;
using AudioRoute.App.Shell;
using AudioRoute.App.ViewModels;

namespace AudioRoute.App.Views;

public partial class DevicesView : UserControl, IAudioRoutePage
{
    private readonly AudioRouteController _controller;
    private readonly ObservableCollection<DeviceRowVm> _playback = new();
    private readonly ObservableCollection<DeviceRowVm> _capture = new();
    private readonly DispatcherTimer _feedbackTimer;
    private DateTime _feedbackUntilUtc;

    public DevicesView(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();
        PlaybackItemsControl.ItemsSource = _playback;
        CaptureItemsControl.ItemsSource = _capture;
        _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            if (DateTime.UtcNow >= _feedbackUntilUtc) FeedbackBanner.Visibility = Visibility.Collapsed;
        };
    }

    public void RefreshFromController()
    {
        if (DateTime.UtcNow >= _feedbackUntilUtc) FeedbackBanner.Visibility = Visibility.Collapsed;
        var snap = _controller.Snapshot;

        _playback.Clear();
        foreach (var d in snap.PlaybackDevices)
        {
            _playback.Add(new DeviceRowVm
            {
                Id = d.Id,
                Name = d.Name,
                Glyph = d.Glyph,
                BadgeText = d.IsDefault ? "系统默认输出" : string.Empty,
                StateText = d.IsBluetooth && d.IsOnline ? d.StateText : (d.IsOnline ? "在线" : d.StateText),
                IsHidden = d.IsHidden,
                IsOnline = d.IsOnline,
                IsDefault = d.IsDefault,
                IsPlaybackDevice = true,
                CanSetDefault = d.IsOnline && !d.IsDefault,
                DefaultAutomationName = "设为系统默认输出：" + d.Name,
                ToggleText = d.IsHidden ? "显示" : "隐藏",
                ToggleAutomationName = (d.IsHidden ? "显示" : "隐藏") + "播放设备：" + d.Name,
                ToolTip = d.IsHidden ? "重新在 AudioRoute 中显示此设备" : "在 AudioRoute 中隐藏此设备（不会影响 Windows 设备）"
            });
        }

        _capture.Clear();
        foreach (var d in snap.CaptureDevices)
        {
            string badge;
            if (d.IsDefault && d.IsDefaultCommunication) badge = "默认输入 · 默认通信";
            else if (d.IsDefault) badge = "默认输入";
            else if (d.IsDefaultCommunication) badge = "默认通信";
            else badge = string.Empty;

            _capture.Add(new DeviceRowVm
            {
                Id = d.Id,
                Name = d.Name,
                Glyph = d.Glyph,
                BadgeText = badge,
                StateText = d.IsBluetooth && d.IsOnline ? d.StateText : (d.IsOnline ? "在线" : d.StateText),
                IsHidden = d.IsHidden,
                IsOnline = d.IsOnline,
                IsDefault = d.IsDefaultAny,
                ToggleText = d.IsHidden ? "显示" : "隐藏",
                ToggleAutomationName = (d.IsHidden ? "显示" : "隐藏") + "麦克风：" + d.Name,
                ToolTip = d.IsHidden ? "重新在 AudioRoute 中显示此设备" : "在 AudioRoute 中的设备列表里隐藏（不影响 Windows 设备；当前默认麦克风仍会显示）"
            });
        }

        PlaybackCountText.Text = $"{snap.PlaybackDevices.Count} 个设备 · {snap.PlaybackDevices.Count(d => d.IsOnline)} 在线";
        CaptureCountText.Text = $"{snap.CaptureDevices.Count} 个设备 · {snap.CaptureDevices.Count(d => d.IsOnline)} 在线";
        NoPlaybackText.Visibility = snap.PlaybackDevices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NoCaptureText.Visibility = snap.CaptureDevices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ToggleHidden_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string endpointId } button) return;
        var isPlayback = IsDescendantOf(button, PlaybackItemsControl);
        var kind = isPlayback ? AudioDeviceKind.Playback : AudioDeviceKind.Microphone;

        bool hidden;
        string name;
        if (isPlayback)
        {
            var device = _controller.Snapshot.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase));
            if (device is null) return;
            hidden = !device.IsHidden;
            name = device.Name;
        }
        else
        {
            var device = _controller.Snapshot.CaptureDevices.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase));
            if (device is null) return;
            hidden = !device.IsHidden;
            name = device.Name;
        }

        button.IsEnabled = false;
        try
        {
            await Task.Run(() => _controller.SetDeviceHidden(kind, endpointId, hidden));
            ShowFeedback(hidden ? $"已在 AudioRoute 中隐藏「{name}」，可在本页重新显示。" : $"已重新显示「{name}」。");
        }
        finally
        {
            button.IsEnabled = true;
            RefreshFromController();
        }
    }

    private async void SetDefault_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string endpointId } button) return;
        var device = _controller.Snapshot.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase));
        if (device is null) return;
        if (device.IsDefault)
        {
            ShowFeedback($"{device.Name} 已经是系统默认输出。");
            return;
        }

        button.IsEnabled = false;
        try
        {
            var result = await Task.Run(() => _controller.SetDefaultPlayback(endpointId));
            ShowFeedback(result.Success ? result.Message + "。" : result.Message + (string.IsNullOrWhiteSpace(result.Detail) ? string.Empty : $"（{result.Detail}）"), warning: !result.Success);
        }
        finally
        {
            button.IsEnabled = true;
            RefreshFromController();
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        _controller.ReapplyAll();
        ShowFeedback("已刷新设备列表。");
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
            ShowFeedback("无法打开 Windows 声音设置：" + ex.Message);
        }
    }

    private void ShowFeedback(string message, bool warning = false)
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
        FeedbackBanner.Visibility = Visibility.Visible;
        _feedbackUntilUtc = DateTime.UtcNow.AddSeconds(5);
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node is not null)
        {
            if (ReferenceEquals(node, ancestor)) return true;
            node = VisualTreeHelper.GetParent(node);
        }

        return false;
    }
}
