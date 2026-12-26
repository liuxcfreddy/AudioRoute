using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AudioRoute.App.Models;

namespace AudioRoute.App.Controls;

public partial class FlyoutAppRow : UserControl
{
    private bool _updating;
    private AudioAppItem? _app;
    private double _lastPeak;
    private bool _lastActive;

    public FlyoutAppRow()
    {
        InitializeComponent();
    }

    public string AppKey { get; private set; } = string.Empty;

    public event Action<string, double>? VolumeChanged;
    public event Action<string>? MuteToggled;
    public event Action<string, FlyoutAppRow>? DeviceRequested;

    public void Bind(AudioAppItem app, string? defaultPlaybackName)
    {
        _updating = true;
        try
        {
            _app = app;
            AppKey = app.Key;

            if (app.Icon is not null)
            {
                IconImage.Source = app.Icon;
                IconImage.Visibility = Visibility.Visible;
                LetterTile.Visibility = Visibility.Collapsed;
            }
            else
            {
                IconImage.Visibility = Visibility.Collapsed;
                LetterTile.Visibility = Visibility.Visible;
                LetterText.Text = string.IsNullOrWhiteSpace(app.DisplayName) ? "?" : app.DisplayName[..1].ToUpperInvariant();
            }

            NameText.Text = app.DisplayName;
            var routeName = app.HasRoute
                ? (string.IsNullOrWhiteSpace(app.PrimaryEndpointName) ? "已保存设备" : DeviceDisplay.ShortName(app.PrimaryEndpointName))
                : "系统默认";
            DeviceText.Text = routeName;
            DeviceGlyph.Text = DeviceGlyphs.For(app.PrimaryEndpointName ?? defaultPlaybackName ?? string.Empty, AudioDeviceKind.Playback, false);

            (StatusText.Text, StatusText.Foreground) = app.RouteState switch
            {
                AudioRouteState.PendingActivation => ("重开生效", (Brush)FindResource("AR.Warning")),
                AudioRouteState.Fallback => ("已回退", (Brush)FindResource("AR.Warning")),
                AudioRouteState.TargetMissing => ("设备断开", (Brush)FindResource("AR.Danger")),
                AudioRouteState.Manual => ("需手动", (Brush)FindResource("AR.Warning")),
                AudioRouteState.Failed => ("失败", (Brush)FindResource("AR.Danger")),
                _ => (string.Empty, (Brush)FindResource("AR.Text.Tertiary"))
            };

            if (app.HasRoute)
            {
                DeviceButton.BorderBrush = app.RouteState is AudioRouteState.Routed or AudioRouteState.PendingActivation
                    ? (Brush)FindResource("AR.Accent")
                    : (Brush)FindResource("AR.Warning");
                DeviceButton.ToolTip = (string.IsNullOrWhiteSpace(app.RouteStatusText) ? "点击更改输出设备" : app.RouteStatusText + "\n点击更改输出设备")
                                       + (string.IsNullOrWhiteSpace(app.PrimaryEndpointName) ? string.Empty : "\n目标：" + app.PrimaryEndpointName);
                System.Windows.Automation.AutomationProperties.SetName(DeviceButton, $"更改输出设备：{app.DisplayName}，当前 {app.PrimaryEndpointName}");
            }
            else
            {
                DeviceButton.BorderBrush = (Brush)FindResource("AR.Border");
                DeviceButton.ToolTip = "当前跟随系统默认输出（系统默认）"
                                       + (string.IsNullOrWhiteSpace(defaultPlaybackName) ? string.Empty : "：" + defaultPlaybackName)
                                       + "\n点击选择输出设备（可保持「系统默认」或指定专用设备）";
                System.Windows.Automation.AutomationProperties.SetName(DeviceButton, $"为 {app.DisplayName} 指定输出设备，当前系统默认");
            }

            VolumeSlider.Value = Math.Round(app.Volume * 100);
            PercentText.Text = $"{Math.Round(app.Volume * 100):0}%";
            MuteButton.Content = app.Muted ? "\uE74F" : "\uE767";
            MuteButton.ToolTip = app.Muted ? "取消静音" : "静音";
            MuteButton.Foreground = app.Muted ? (Brush)FindResource("AR.Danger") : (Brush)FindResource("AR.Text.Secondary");
            System.Windows.Automation.AutomationProperties.SetName(MuteButton, app.Muted ? $"取消静音：{app.DisplayName}" : $"静音：{app.DisplayName}");
            System.Windows.Automation.AutomationProperties.SetName(VolumeSlider, $"音量：{app.DisplayName}");

            _lastPeak = 0;
            _lastActive = app.IsRunning && app.IsActive;
            Meter.SetMeter(0, _lastActive);
            RowBorder.ToolTip = app.IsRunning ? null : "应用当前未在运行，显示的是已保存的规则";
        }
        finally
        {
            _updating = false;
        }
    }

    public void UpdatePeak(double peak)
    {
        _lastPeak = peak;
        Meter.SetMeter(peak, _lastActive);
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _app is null) return;
        var value = Math.Clamp(e.NewValue / 100.0, 0.0, 1.0);
        PercentText.Text = $"{Math.Round(e.NewValue):0}%";
        VolumeChanged?.Invoke(AppKey, value);
    }

    private void MuteButton_Click(object sender, RoutedEventArgs e)
    {
        MuteToggled?.Invoke(AppKey);
    }

    private void DeviceButton_Click(object sender, RoutedEventArgs e)
    {
        DeviceRequested?.Invoke(AppKey, this);
    }
}
