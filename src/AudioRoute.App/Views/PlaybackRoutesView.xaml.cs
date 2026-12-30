using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AudioRoute.App.Controls;
using AudioRoute.App.Core;
using AudioRoute.App.Models;
using AudioRoute.App.Shell;
using AudioRoute.App.Themes;

namespace AudioRoute.App.Views;

public partial class PlaybackRoutesView : UserControl, IAudioRoutePage
{
    private sealed class RouteCellUi
    {
        public required Button Button { get; init; }
        public required TextBlock Label { get; init; }
        public required string DeviceId { get; init; }
        public required string DeviceName { get; init; }
    }

    private sealed class RowUi
    {
        public required string AppKey { get; init; }
        public Image? IconImage { get; init; }
        public Border? LetterTile { get; init; }
        public TextBlock? LetterText { get; init; }
        public TextBlock? NameText { get; init; }
        public TextBlock? StatusText { get; init; }
        public TextBlock? PercentText { get; init; }
        public Button? MuteButton { get; init; }
        public Button? ClearButton { get; init; }
        public Button? DefaultCellButton { get; init; }
        public TextBlock? DefaultCellLabel { get; init; }
        public Slider? VolumeSlider { get; init; }
        public MeterBar? Meter { get; init; }
        public Dictionary<string, RouteCellUi> Cells { get; } = new(StringComparer.OrdinalIgnoreCase);
        public AudioAppItem? App { get; set; }
        public bool Updating { get; set; }
        public bool IsActive { get; set; }
        public double SmoothedPeak { get; set; }
    }

    private const double SourceColumnWidth = 286;
    private const double DefaultColumnWidth = 120;
    private const double DeviceColumnWidth = 158;
    private const double HeaderHeight = 72;
    private const double RowHeight = 84;

    private readonly AudioRouteController _controller;
    private readonly DispatcherTimer _meterTimer;
    private readonly List<RowUi> _rows = new();
    private List<AudioDeviceItem> _devices = new();
    private AppSnapshot _snapshot = AppSnapshot.Empty;
    private string _signature = string.Empty;
    private string _outputPillsSignature = string.Empty;
    private bool _updatingOutputVolume;
    private string? _transientError;

    public PlaybackRoutesView(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();

        _meterTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _meterTimer.Tick += (_, _) => UpdateMeters();
        Loaded += (_, _) => UpdateMeterTimer();
        Unloaded += (_, _) => _meterTimer.Stop();
        IsVisibleChanged += (_, _) => UpdateMeterTimer();
    }

    private void UpdateMeterTimer()
    {
        if (IsVisible && IsLoaded) _meterTimer.Start();
        else _meterTimer.Stop();
    }

    public void RefreshFromController()
    {
        var snap = _controller.Snapshot;
        _snapshot = snap;
        UpdateBanners(snap);
        RefreshDefaultOutput(snap);
        RefreshOutputVolume(snap);

        var devices = snap.PlaybackDevices
            .Where(d => !d.IsHidden && d.IsOnline)
            .ToList();

        var query = SearchBox.Text.Trim();
        var onlyRouted = OnlyRoutedCheck.IsChecked == true;
        var apps = snap.Apps
            .Where(a => a.IsRunning || a.HasRoute)
            .Where(a => !onlyRouted || a.HasRoute)
            .Where(a => query.Length == 0
                        || a.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                        || a.Key.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Leave room for the vertical scrollbar so three devices still fit without a horizontal scrollbar.
        var available = ActualWidth > 700 ? ActualWidth - 22 : 1100;
        var deviceWidth = devices.Count == 0
            ? DeviceColumnWidth
            : Math.Clamp((available - SourceColumnWidth - DefaultColumnWidth) / devices.Count, DeviceColumnWidth, 420);

        var signature = BuildSignature(devices, apps, deviceWidth, snap.DefaultPlaybackName);
        if (!string.Equals(signature, _signature, StringComparison.Ordinal) || (_rows.Count == 0 && apps.Count > 0))
        {
            _signature = signature;
            RebuildMatrix(apps, devices, deviceWidth);
        }
        else
        {
            foreach (var app in apps)
            {
                var row = _rows.FirstOrDefault(r => string.Equals(r.AppKey, app.Key, StringComparison.OrdinalIgnoreCase));
                if (row is not null) UpdateRow(row, app, devices, snap);
            }
        }

        SummaryText.Text = apps.Count == 0 ? string.Empty : $"{apps.Count} 个应用 · {devices.Count} 个可用输出";

        var noDevices = devices.Count == 0;
        var noApps = apps.Count == 0;
        EmptyStatePanel.Visibility = noDevices || noApps ? Visibility.Visible : Visibility.Collapsed;
        MatrixScroll.Visibility = noDevices || noApps ? Visibility.Collapsed : Visibility.Visible;
        if (noDevices)
        {
            EmptyGlyph.Text = "\uE7F4";
            EmptyTitle.Text = "没有可用的播放设备";
            EmptySubText.Text = "请检查扬声器、耳机或显示器音频是否已连接并在 Windows 中启用。";
        }
        else if (noApps)
        {
            EmptyGlyph.Text = "\uE8D6";
            EmptyTitle.Text = query.Length > 0 || onlyRouted ? "没有匹配的应用" : "当前没有正在发声的应用";
            EmptySubText.Text = query.Length > 0 || onlyRouted
                ? "换个关键词，或取消筛选后再试。"
                : "播放点声音试试，应用开始发声后会自动出现在这里。";
        }
    }

    private static string BuildSignature(List<AudioDeviceItem> devices, List<AudioAppItem> apps, double deviceWidth, string? defaultPlaybackName)
    {
        return string.Join("|", devices.Select(d => d.Id + (d.IsDefault ? "*" : string.Empty))) + "@" + ((int)Math.Round(deviceWidth))
               + "##" + string.Join("|", apps.Select(a => a.Key + ":" + a.IsRunning))
               + "##" + (defaultPlaybackName ?? string.Empty)
               + "##theme=" + ThemeManager.Current;
    }

    private void RefreshOutputVolume(AppSnapshot snap)
    {
        _updatingOutputVolume = true;
        try
        {
            var available = snap.OutputVolumeAvailable;
            OutputVolumeSlider.IsEnabled = available;
            OutputMuteButton.IsEnabled = available;
            if (available)
            {
                if (!OutputVolumeSlider.IsMouseCaptureWithin && Math.Abs(OutputVolumeSlider.Value - snap.OutputVolume * 100.0) > 0.5)
                {
                    OutputVolumeSlider.Value = Math.Round(snap.OutputVolume * 100.0);
                }

                var current = OutputVolumeSlider.IsMouseCaptureWithin ? OutputVolumeSlider.Value / 100.0 : snap.OutputVolume;
                OutputVolumeText.Text = $"{Math.Round(current * 100):0}%";
                OutputMuteButton.Content = snap.OutputMuted ? "\uE74F" : "\uE767";
                OutputMuteButton.Foreground = snap.OutputMuted ? Res("AR.Danger") : Res("AR.Text.Secondary");
                OutputMuteButton.ToolTip = snap.OutputMuted ? "取消静音系统输出" : "静音系统输出";
                System.Windows.Automation.AutomationProperties.SetName(OutputMuteButton, snap.OutputMuted ? "取消静音系统输出" : "静音系统输出");
                var deviceName = string.IsNullOrWhiteSpace(snap.DefaultPlaybackName) ? "当前默认输出" : snap.DefaultPlaybackName;
                OutputVolumeSlider.ToolTip = $"{deviceName} 的总体输出音量（等同于 Windows 音量合成器的输出设备主音量）";
            }
            else
            {
                OutputVolumeText.Text = "不可用";
                OutputMuteButton.Content = "\uE767";
                OutputMuteButton.Foreground = Res("AR.Text.Tertiary");
                OutputMuteButton.ToolTip = "当前输出设备不支持静音控制";
                OutputVolumeSlider.ToolTip = "当前输出设备不支持音量控制";
            }
        }
        finally
        {
            _updatingOutputVolume = false;
        }
    }

    private void OutputVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingOutputVolume) return;
        OutputVolumeText.Text = $"{Math.Round(e.NewValue):0}%";
        var result = _controller.SetOutputVolume(Math.Clamp(e.NewValue / 100.0, 0.0, 1.0));
        _transientError = result.Success ? null : result.Message;
        if (!result.Success) UpdateBanners(_controller.Snapshot);
    }

    private void OutputMuteButton_Click(object sender, RoutedEventArgs e)
    {
        var snap = _controller.Snapshot;
        var result = _controller.SetOutputMute(!snap.OutputMuted);
        _transientError = result.Success ? null : result.Message;
        RefreshFromController();
    }

    private void RefreshDefaultOutput(AppSnapshot snap)
    {
        var currentName = string.IsNullOrWhiteSpace(snap.DefaultPlaybackName) ? "无" : DeviceDisplay.ShortName(snap.DefaultPlaybackName);
        var currentDevice = snap.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, snap.DefaultPlaybackId, StringComparison.OrdinalIgnoreCase));
        DefaultOutputBadgeText.Text = currentDevice?.IsBluetooth == true ? $"{currentName} · 蓝牙" : currentName;
        DefaultOutputBadge.ToolTip = string.IsNullOrWhiteSpace(snap.DefaultPlaybackName) ? "当前没有检测到默认输出设备" : snap.DefaultPlaybackName;
        DefaultOutputBadge.Background = currentDevice?.IsOnline == true
            ? Res("AR.AccentSoft")
            : Res("AR.WarningSoft");

        var outputs = PlaybackOutputList.ForSwitcher(snap.PlaybackDevices);
        var signature = string.Join("|", outputs.Select(d => d.Id + ":" + (d.IsOnline ? "1" : "0") + (d.IsDefault ? "*" : string.Empty)))
                        + ":" + snap.DefaultDeviceAvailable + ":" + snap.DefaultPlaybackId
                        + ":" + ThemeManager.Current;
        if (string.Equals(signature, _outputPillsSignature, StringComparison.Ordinal)) return;
        _outputPillsSignature = signature;

        DefaultOutputPanel.Children.Clear();
        foreach (var device in outputs)
        {
            DefaultOutputPanel.Children.Add(CreateOutputPill(device, snap.DefaultDeviceAvailable));
        }
    }

    private Button CreateOutputPill(AudioDeviceItem device, bool serviceAvailable)
    {
        var isCurrent = device.IsDefault;
        var btn = new Button
        {
            Style = (Style)FindResource("OutputPillButtonStyle"),
            Tag = device.Id,
            IsEnabled = isCurrent || (device.IsOnline && serviceAvailable),
            Cursor = isCurrent ? Cursors.Arrow : Cursors.Hand,
            ToolTip = !device.IsOnline
                ? $"{device.Name}（{device.StateText}，不可用）"
                : isCurrent
                    ? $"{device.Name}\n当前系统默认输出"
                    : $"{device.Name}\n点击设为系统默认输出（同时设置默认输出、默认多媒体输出与默认通信输出）"
        };

        if (isCurrent)
        {
            btn.Background = Res("AR.AccentSoft");
            btn.BorderBrush = Res("AR.Accent");
            btn.Foreground = Res("AR.Accent");
            btn.FontWeight = FontWeights.SemiBold;
        }

        var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = isCurrent ? "\uE73E" : device.Glyph,
            FontFamily = (FontFamily)FindResource("AR.Font.Icon"),
            FontSize = 12,
            Foreground = isCurrent ? Res("AR.Accent") : Res("AR.Text.Secondary"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        stack.Children.Add(new TextBlock
        {
            Text = DeviceDisplay.ShortName(device.Name),
            FontSize = 12,
            FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = isCurrent ? Res("AR.Accent") : (device.IsOnline ? Res("AR.Text.Secondary") : Res("AR.Text.Tertiary")),
            VerticalAlignment = VerticalAlignment.Center
        });
        btn.Content = stack;
        System.Windows.Automation.AutomationProperties.SetName(btn,
            isCurrent ? $"系统默认输出（当前）：{device.Name}" : $"设为系统默认输出：{device.Name}");

        if (!isCurrent)
        {
            btn.Click += async (_, _) =>
            {
                btn.IsEnabled = false;
                try
                {
                    var result = await Task.Run(() => _controller.SetDefaultPlayback(device.Id));
                    _transientError = result.Success ? null : result.Message;
                }
                catch (Exception ex)
                {
                    _transientError = "切换默认输出时出错：" + ex.Message;
                }
                finally
                {
                    RefreshFromController();
                }
            };
        }

        return btn;
    }

    private void UpdateBanners(AppSnapshot snap)
    {
        ConfigWarningBanner.Visibility = string.IsNullOrWhiteSpace(snap.ConfigWarning) ? Visibility.Collapsed : Visibility.Visible;
        ConfigWarningText.Text = snap.ConfigWarning ?? string.Empty;

        var showWarning = !snap.PolicyAvailable || _transientError is not null;
        PolicyWarningBanner.Visibility = showWarning ? Visibility.Visible : Visibility.Collapsed;
        if (showWarning)
        {
            PolicyWarningText.Text = _transientError
                ?? "Windows 的按应用播放端点接口当前不可用，播放矩阵为只读。你可以打开系统音量合成器手动为应用选择输出设备。";
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        RefreshFromController();
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        RefreshFromController();
    }

    private void OpenVolumeMixer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _controller.Log.Warn("open volume mixer failed: " + ex.Message);
        }
    }

    private Brush Res(string key) => (Brush)FindResource(key);
}
