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

public partial class MicrophoneView : UserControl, IAudioRoutePage
{
    private readonly AudioRouteController _controller;
    private readonly ObservableCollection<MicRowVm> _items = new();
    private readonly DispatcherTimer _feedbackTimer;
    private DateTime _feedbackUntilUtc;
    private bool _updatingInputVolume;

    public MicrophoneView(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();
        MicItemsControl.ItemsSource = _items;
        _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            if (DateTime.UtcNow >= _feedbackUntilUtc) FeedbackBanner.Visibility = Visibility.Collapsed;
        };
    }

    public void RefreshFromController()
    {
        var snap = _controller.Snapshot;

        if (DateTime.UtcNow >= _feedbackUntilUtc)
        {
            FeedbackBanner.Visibility = Visibility.Collapsed;
        }

        UnavailableBanner.Visibility = snap.DefaultDeviceAvailable ? Visibility.Collapsed : Visibility.Visible;
        UnavailableText.Text = "Windows 默认设备切换接口当前不可用，你仍可以用下方按钮打开 Windows 声音设置手动切换；界面会继续跟随系统变化。";

        var inputDevice = snap.CaptureDevices.FirstOrDefault(d => string.Equals(d.Id, snap.DefaultMicId, StringComparison.OrdinalIgnoreCase));
        var commDevice = snap.CaptureDevices.FirstOrDefault(d => string.Equals(d.Id, snap.DefaultCommMicId, StringComparison.OrdinalIgnoreCase));
        var same = string.Equals(snap.DefaultMicId, snap.DefaultCommMicId, StringComparison.OrdinalIgnoreCase);

        DefaultInputName.Text = snap.DefaultMicName ?? "未检测到默认麦克风";
        DefaultCommName.Text = snap.DefaultCommMicName ?? "未检测到默认通信麦克风";

        DefaultInputStatus.Text = inputDevice is null ? (snap.DefaultMicId is null ? "Windows 当前没有默认输入设备" : "默认设备当前不可用") : StatusLine(inputDevice.IsOnline, inputDevice.IsBluetooth, same ? "与默认通信输入相同" : "与默认通信输入不同");
        DefaultCommStatus.Text = commDevice is null ? (snap.DefaultCommMicId is null ? "Windows 当前没有默认通信输入设备" : "默认设备当前不可用") : StatusLine(commDevice.IsOnline, commDevice.IsBluetooth, same ? "与默认输入相同" : "与默认输入不同");

        DefaultInputStatus.Foreground = inputDevice?.IsOnline == true ? (Brush)FindResource("AR.Text.Secondary") : (Brush)FindResource("AR.Warning");
        DefaultCommStatus.Foreground = commDevice?.IsOnline == true ? (Brush)FindResource("AR.Text.Secondary") : (Brush)FindResource("AR.Warning");

        RefreshInputVolume(snap);

        _items.Clear();
        var devices = snap.CaptureDevices
            .Where(d => !d.IsHidden || d.IsDefaultAny)
            .ToList();
        foreach (var d in devices)
        {
            var stateText = d.IsOnline ? (d.IsBluetooth ? "蓝牙" : string.Empty) : d.StateText;
            string tooltip;
            if (!d.IsOnline) tooltip = $"{d.Name}（{d.StateText}，当前不可用）";
            else if (!snap.DefaultDeviceAvailable) tooltip = "默认设备切换接口不可用";
            else if (d.IsDefault && d.IsDefaultCommunication) tooltip = $"{d.Name}（已是默认输入与默认通信输入；点击可再次应用）";
            else tooltip = $"把 {d.Name} 设为 Windows 默认输入与默认通信输入";

            _items.Add(new MicRowVm
            {
                Id = d.Id,
                Name = d.Name,
                Glyph = d.Glyph,
                BadgeText = d.BadgeText,
                StateText = stateText,
                IsDefaultAny = d.IsDefaultAny,
                IsOnline = d.IsOnline,
                IsBluetooth = d.IsBluetooth,
                IsSelectable = d.IsOnline && snap.DefaultDeviceAvailable,
                ToolTip = tooltip,
                AutomationName = $"设为系统默认麦克风：{d.Name}"
            });
        }

        MicCountText.Text = $"{devices.Count} 个麦克风";
        EmptyMicPanel.Visibility = devices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MicItemsControl.Visibility = devices.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshInputVolume(AppSnapshot snap)
    {
        _updatingInputVolume = true;
        try
        {
            var available = snap.InputVolumeAvailable;
            InputVolumeSlider.IsEnabled = available;
            InputMuteButton.IsEnabled = available;
            if (available)
            {
                if (!InputVolumeSlider.IsMouseCaptureWithin && Math.Abs(InputVolumeSlider.Value - snap.InputVolume * 100.0) > 0.5)
                {
                    InputVolumeSlider.Value = Math.Round(snap.InputVolume * 100.0);
                }

                var current = InputVolumeSlider.IsMouseCaptureWithin ? InputVolumeSlider.Value / 100.0 : snap.InputVolume;
                InputVolumePercent.Text = $"{Math.Round(current * 100):0}%";
                InputMuteButton.Content = snap.InputMuted ? "\uE74F" : "\uE720";
                InputMuteButton.Foreground = snap.InputMuted ? (Brush)FindResource("AR.Danger") : (Brush)FindResource("AR.Text.Secondary");
                InputMuteButton.ToolTip = snap.InputMuted ? "取消静音默认麦克风" : "静音默认麦克风";
                System.Windows.Automation.AutomationProperties.SetName(InputMuteButton, snap.InputMuted ? "取消静音默认麦克风" : "静音默认麦克风");
                InputVolumeSubText.Text = "控制当前系统默认麦克风的输入音量，等同于 Windows 声音设置中的麦克风音量。"
                                          + (string.IsNullOrWhiteSpace(snap.DefaultMicName) ? string.Empty : $" 当前设备：{snap.DefaultMicName}");
                InputVolumeSlider.ToolTip = $"{(string.IsNullOrWhiteSpace(snap.DefaultMicName) ? "当前默认麦克风" : snap.DefaultMicName)} 的输入音量";
            }
            else
            {
                InputVolumePercent.Text = "不可用";
                InputMuteButton.Content = "\uE720";
                InputMuteButton.Foreground = (Brush)FindResource("AR.Text.Tertiary");
                InputMuteButton.ToolTip = "当前默认麦克风不支持静音控制";
                InputVolumeSlider.ToolTip = "当前默认麦克风不支持输入音量控制";
                InputVolumeSubText.Text = "当前默认麦克风不支持输入音量控制（部分蓝牙免提或专用采集设备由驱动自行管理音量）。";
            }
        }
        finally
        {
            _updatingInputVolume = false;
        }
    }

    private void InputVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingInputVolume) return;
        InputVolumePercent.Text = $"{Math.Round(e.NewValue):0}%";
        var result = _controller.SetInputVolume(Math.Clamp(e.NewValue / 100.0, 0.0, 1.0));
        if (!result.Success) ShowFeedback(result.Message + "。", warning: true);
    }

    private void InputMuteButton_Click(object sender, RoutedEventArgs e)
    {
        var snap = _controller.Snapshot;
        var result = _controller.SetInputMute(!snap.InputMuted);
        if (!result.Success) ShowFeedback(result.Message + "。", warning: true);
        RefreshFromController();
    }

    private static string StatusLine(bool online, bool bluetooth, string relation)
    {
        var state = online ? (bluetooth ? "在线 · 蓝牙" : "在线") : "当前不可用";
        return $"{state} · {relation}";
    }

    private async void MicRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string endpointId }) return;
        var mic = _controller.Snapshot.CaptureDevices.FirstOrDefault(m => string.Equals(m.Id, endpointId, StringComparison.OrdinalIgnoreCase));
        if (mic is null) return;
        if (!mic.IsOnline)
        {
            ShowFeedback($"{mic.Name} 当前不可用（{mic.StateText}）。", warning: true);
            return;
        }

        var result = await Task.Run(() => _controller.SetDefaultMicrophone(endpointId));
        if (result.Success)
        {
            ShowFeedback($"已将系统默认麦克风切换为 {mic.Name}。默认输入与默认通信输入均已更新。", warning: false);
        }
        else
        {
            ShowFeedback(result.Message + (string.IsNullOrWhiteSpace(result.Detail) ? string.Empty : $"（{result.Detail}）"), warning: true);
        }

        RefreshFromController();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        _controller.ReapplyAll();
        ShowFeedback("已刷新设备与路由状态。", warning: false);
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
            ShowFeedback("无法打开 Windows 声音设置：" + ex.Message, warning: true);
        }
    }

    private void ShowFeedback(string message, bool warning)
    {
        FeedbackText.Text = message;
        if (warning)
        {
            FeedbackBanner.Background = (Brush)FindResource("AR.WarningSoft");
            FeedbackBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFB, 0xBF, 0x24));
            FeedbackBanner.BorderThickness = new Thickness(1);
            FeedbackText.Foreground = (Brush)FindResource("AR.Warning");
        }
        else
        {
            FeedbackBanner.Background = (Brush)FindResource("AR.SuccessSoft");
            FeedbackBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0x4A, 0xDE, 0x80));
            FeedbackBanner.BorderThickness = new Thickness(1);
            FeedbackText.Foreground = (Brush)FindResource("AR.Success");
        }

        FeedbackBanner.Visibility = Visibility.Visible;
        _feedbackUntilUtc = DateTime.UtcNow.AddSeconds(5);
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }
}
