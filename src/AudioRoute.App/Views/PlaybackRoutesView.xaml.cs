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
               + "##" + (defaultPlaybackName ?? string.Empty);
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
            ? new SolidColorBrush(Color.FromArgb(38, 76, 194, 255))
            : (Brush)FindResource("AR.WarningSoft");

        var outputs = PlaybackOutputList.ForSwitcher(snap.PlaybackDevices);
        var signature = string.Join("|", outputs.Select(d => d.Id + ":" + (d.IsOnline ? "1" : "0") + (d.IsDefault ? "*" : string.Empty)))
                        + ":" + snap.DefaultDeviceAvailable + ":" + snap.DefaultPlaybackId;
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

    private void RebuildMatrix(List<AudioAppItem> apps, List<AudioDeviceItem> devices, double deviceWidth)
    {
        _devices = devices;
        MatrixGrid.Children.Clear();
        MatrixGrid.RowDefinitions.Clear();
        MatrixGrid.ColumnDefinitions.Clear();
        _rows.Clear();

        MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SourceColumnWidth) });
        MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DefaultColumnWidth) });
        foreach (var _ in devices) MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(deviceWidth) });

        MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderHeight) });
        foreach (var _ in apps) MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });

        // Header: source column
        var sourceHeader = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1)
        };
        var shStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 12, 0) };
        shStack.Children.Add(new TextBlock { Text = "音源 / 输出", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Res("AR.Text.Primary") });
        shStack.Children.Add(new TextBlock { Text = "音量、静音与实时电平", FontSize = 11, Foreground = Res("AR.Text.Tertiary"), Margin = new Thickness(0, 4, 0, 0) });
        sourceHeader.Child = shStack;
        Grid.SetRow(sourceHeader, 0);
        Grid.SetColumn(sourceHeader, 0);
        MatrixGrid.Children.Add(sourceHeader);

        // Header: follow system default column
        var defaultHeader = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            ToolTip = "「系统默认」让应用跟随 Windows 默认输出；切换顶部「系统默认输出」时，这些应用会一起改用新设备。"
                      + (string.IsNullOrWhiteSpace(_snapshot.DefaultPlaybackName) ? string.Empty : "\n当前系统默认输出：" + _snapshot.DefaultPlaybackName)
        };
        var dhStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
        var dhLine = new StackPanel { Orientation = Orientation.Horizontal };
        dhLine.Children.Add(new TextBlock
        {
            Text = "\uE72C",
            Style = (Style)FindResource("AR.IconText"),
            FontSize = 14,
            Foreground = Res("AR.Accent"),
            Margin = new Thickness(0, 0, 7, 0)
        });
        dhLine.Children.Add(new TextBlock
        {
            Text = "系统默认",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        dhStack.Children.Add(dhLine);
        dhStack.Children.Add(new TextBlock
        {
            Text = "跟随系统默认输出",
            FontSize = 11,
            Foreground = Res("AR.Text.Tertiary"),
            Margin = new Thickness(0, 4, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        defaultHeader.Child = dhStack;
        Grid.SetRow(defaultHeader, 0);
        Grid.SetColumn(defaultHeader, 1);
        MatrixGrid.Children.Add(defaultHeader);

        // Header: device columns
        for (var j = 0; j < devices.Count; j++)
        {
            var device = devices[j];
            var header = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
                BorderBrush = Res("AR.Divider"),
                BorderThickness = new Thickness(0, 0, 1, 1)
            };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock
            {
                Text = device.Glyph,
                Style = (Style)FindResource("AR.IconText"),
                FontSize = 14,
                Foreground = Res("AR.Accent"),
                Margin = new Thickness(0, 0, 5, 0)
            });
            line.Children.Add(new TextBlock
            {
                Text = DeviceDisplay.ShortName(device.Name),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(70, deviceWidth - 34),
                ToolTip = device.Name,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(line);
            var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            if (device.IsDefault)
            {
                sub.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(7, 2, 7, 2),
                    Background = new SolidColorBrush(Color.FromArgb(34, 76, 194, 255)),
                    Child = new TextBlock { Text = "默认输出", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Res("AR.Accent") }
                });
            }
            else
            {
                sub.Children.Add(new TextBlock { Text = "在线", FontSize = 11, Foreground = Res("AR.Text.Tertiary") });
            }

            if (device.IsBluetooth)
            {
                sub.Children.Add(new TextBlock { Text = " · 蓝牙", FontSize = 11, Foreground = Res("AR.Text.Tertiary"), VerticalAlignment = VerticalAlignment.Center });
            }

            stack.Children.Add(sub);
            header.Child = stack;
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, j + 2);
            MatrixGrid.Children.Add(header);
        }

        // App rows
        for (var i = 0; i < apps.Count; i++)
        {
            var row = BuildRow(apps[i], devices, i + 1, deviceWidth);
            _rows.Add(row);
            UpdateRow(row, apps[i], devices, _snapshot, forceSlider: true);
        }
    }

    private RowUi BuildRow(AudioAppItem app, List<AudioDeviceItem> devices, int gridRow, double deviceWidth)
    {
        var rowBg = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255));
        var appKey = app.Key;

        // Source cell
        var sourceBorder = new Border
        {
            Background = rowBg,
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1)
        };
        var outer = new Grid { Margin = new Thickness(14, 9, 8, 9) };
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

        var iconGrid = new Grid { Width = 34, Height = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        var letterTile = new Border
        {
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            Child = null
        };
        var letterText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Res("AR.Text.Primary")
        };
        letterTile.Child = letterText;
        var iconImage = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(iconImage, BitmapScalingMode.HighQuality);
        iconGrid.Children.Add(letterTile);
        iconGrid.Children.Add(iconImage);
        Grid.SetColumn(iconGrid, 0);
        outer.Children.Add(iconGrid);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameText = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("AR.Text.Primary"),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        info.Children.Add(nameText);

        var sliderRow = new Grid { Margin = new Thickness(0, 5, 0, 0), Height = 24 };
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        var meter = new MeterBar { Height = 6, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(meter, 0);
        sliderRow.Children.Add(meter);
        var slider = new Slider
        {
            Style = (Style)FindResource("AR.Slider"),
            SmallChange = 1,
            LargeChange = 10,
            Tag = appKey
        };
        Grid.SetColumn(slider, 2);
        sliderRow.Children.Add(slider);
        var percentText = new TextBlock
        {
            FontSize = 11,
            TextAlignment = TextAlignment.Right,
            Foreground = Res("AR.Text.Secondary"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(percentText, 3);
        sliderRow.Children.Add(percentText);
        info.Children.Add(sliderRow);

        var statusRow = new Grid { Margin = new Thickness(0, 2, 0, 0), Height = 19 };
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var statusText = new TextBlock
        {
            FontSize = 11,
            Foreground = Res("AR.Text.Tertiary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(statusText, 0);
        statusRow.Children.Add(statusText);
        var clearButton = new Button
        {
            Style = (Style)FindResource("MiniLinkButtonStyle"),
            Content = "清除路由",
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        Grid.SetColumn(clearButton, 1);
        statusRow.Children.Add(clearButton);
        info.Children.Add(statusRow);

        Grid.SetColumn(info, 2);
        outer.Children.Add(info);

        var muteButton = new Button
        {
            Style = (Style)FindResource("AR.Button.Icon"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(muteButton, $"静音：{app.DisplayName}");
        System.Windows.Automation.AutomationProperties.SetName(slider, $"音量：{app.DisplayName}");
        System.Windows.Automation.AutomationProperties.SetName(clearButton, $"清除 {app.DisplayName} 的路由");
        Grid.SetColumn(muteButton, 3);
        outer.Children.Add(muteButton);

        sourceBorder.Child = outer;
        Grid.SetRow(sourceBorder, gridRow);
        Grid.SetColumn(sourceBorder, 0);
        MatrixGrid.Children.Add(sourceBorder);

        var defaultLabel = new TextBlock { Text = string.Empty };
        var defaultButton = new Button
        {
            Style = (Style)FindResource("RouteCellButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Content = defaultLabel,
            Background = Brushes.Transparent,
            BorderBrush = Res("AR.Border"),
            BorderThickness = new Thickness(1),
            Foreground = Res("AR.Text.Secondary")
        };

        var row = new RowUi
        {
            AppKey = appKey,
            IconImage = iconImage,
            LetterTile = letterTile,
            LetterText = letterText,
            NameText = nameText,
            StatusText = statusText,
            PercentText = percentText,
            MuteButton = muteButton,
            ClearButton = clearButton,
            DefaultCellButton = defaultButton,
            DefaultCellLabel = defaultLabel,
            VolumeSlider = slider,
            Meter = meter
        };

        slider.ValueChanged += (_, e) =>
        {
            if (row.Updating) return;
            percentText.Text = $"{Math.Round(e.NewValue):0}%";
            _controller.SetAppVolume(row.AppKey, Math.Clamp(e.NewValue / 100.0, 0.0, 1.0));
        };
        muteButton.Click += (_, _) =>
        {
            var current = _controller.Snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, row.AppKey, StringComparison.OrdinalIgnoreCase));
            if (current is not null) _controller.SetAppMute(row.AppKey, !current.Muted);
        };
        clearButton.Click += async (_, _) =>
        {
            clearButton.IsEnabled = false;
            try
            {
                var result = await Task.Run(() => _controller.ClearRoute(row.AppKey));
                _transientError = result.Success ? null : result.Message;
            }
            finally
            {
                clearButton.IsEnabled = true;
                RefreshFromController();
            }
        };

        // Follow system default cell (column 1)
        var defaultBorder = new Border
        {
            BorderBrush = Res("AR.Divider"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Background = rowBg
        };
        defaultButton.Click += async (_, _) =>
        {
            if (row.App is null || !row.App.HasRoute) return;
            defaultButton.IsEnabled = false;
            try
            {
                var result = await Task.Run(() => _controller.ClearRoute(row.AppKey));
                _transientError = result.Success ? null : result.Message;
            }
            catch (Exception ex)
            {
                _transientError = "切换为系统默认时出错：" + ex.Message;
            }
            finally
            {
                RefreshFromController();
            }
        };
        defaultBorder.Child = defaultButton;
        Grid.SetRow(defaultBorder, gridRow);
        Grid.SetColumn(defaultBorder, 1);
        MatrixGrid.Children.Add(defaultBorder);

        // Route cells
        for (var j = 0; j < devices.Count; j++)
        {
            var device = devices[j];
            var cellBorder = new Border
            {
                BorderBrush = Res("AR.Divider"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Background = rowBg
            };
            var label = new TextBlock { Text = string.Empty };
            var button = new Button
            {
                Style = (Style)FindResource("RouteCellButtonStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Content = label,
                Background = Brushes.Transparent,
                BorderBrush = Res("AR.Border"),
                BorderThickness = new Thickness(1),
                Foreground = Res("AR.Text.Secondary")
            };
            button.Click += async (_, _) =>
            {
                if (row.App?.HasRoute == true && string.Equals(row.App.PrimaryEndpointId, device.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                button.IsEnabled = false;
                try
                {
                    var result = await Task.Run(() => _controller.SetPrimary(row.AppKey, device.Id));
                    _transientError = result.Success ? null : result.Message;
                }
                catch (Exception ex)
                {
                    _transientError = "设置路由时出错：" + ex.Message;
                }
                finally
                {
                    button.IsEnabled = _controller.Snapshot.PolicyAvailable;
                    RefreshFromController();
                }
            };

            cellBorder.Child = button;
            Grid.SetRow(cellBorder, gridRow);
            Grid.SetColumn(cellBorder, j + 2);
            MatrixGrid.Children.Add(cellBorder);

            row.Cells[device.Id] = new RouteCellUi
            {
                Button = button,
                Label = label,
                DeviceId = device.Id,
                DeviceName = device.Name
            };
        }

        return row;
    }

    private void UpdateRow(RowUi row, AudioAppItem app, List<AudioDeviceItem> devices, AppSnapshot snap, bool forceSlider = false)
    {
        row.App = app;
        row.IsActive = app.IsRunning && app.IsActive;
        row.Updating = true;
        try
        {
            if (row.IconImage is not null && row.LetterTile is not null && row.LetterText is not null)
            {
                if (app.Icon is not null)
                {
                    row.IconImage.Source = app.Icon;
                    row.IconImage.Visibility = Visibility.Visible;
                    row.LetterTile.Visibility = Visibility.Collapsed;
                }
                else
                {
                    row.IconImage.Visibility = Visibility.Collapsed;
                    row.LetterTile.Visibility = Visibility.Visible;
                    row.LetterText.Text = string.IsNullOrWhiteSpace(app.DisplayName) ? "?" : app.DisplayName[..1].ToUpperInvariant();
                }
            }

            if (row.NameText is not null)
            {
                row.NameText.Text = app.DisplayName;
                row.NameText.ToolTip = app.Key + (app.IsRunning ? string.Empty : "\n（应用当前未运行，规则已保存）");
                row.NameText.Opacity = app.IsRunning ? 1.0 : 0.65;
            }

            if (row.VolumeSlider is not null)
            {
                if ((forceSlider || !row.VolumeSlider.IsMouseCaptureWithin) && Math.Abs(row.VolumeSlider.Value - app.Volume * 100.0) > 0.05)
                {
                    row.VolumeSlider.Value = Math.Round(app.Volume * 100.0);
                }

                if (row.PercentText is not null) row.PercentText.Text = $"{Math.Round(app.Volume * 100):0}%";
            }

            if (row.MuteButton is not null)
            {
                row.MuteButton.Content = app.Muted ? "\uE74F" : "\uE767";
                row.MuteButton.Foreground = app.Muted ? Res("AR.Danger") : Res("AR.Text.Secondary");
                row.MuteButton.ToolTip = app.Muted ? "取消静音" : "静音";
            }

            if (row.StatusText is not null)
            {
                if (!app.HasRoute)
                {
                    row.StatusText.Text = app.IsRunning ? "跟随系统默认输出" : "未在运行";
                    row.StatusText.Foreground = Res("AR.Text.Tertiary");
                    row.StatusText.ToolTip = "当前为「系统默认」：跟随 Windows 默认输出；点击右侧设备列的「设为主输出」可改用专用设备";
                }
                else if (app.RouteState == AudioRouteState.Routed)
                {
                    var shortTarget = DeviceDisplay.ShortName(app.PrimaryEndpointName);
                    row.StatusText.Text = app.IsRunning ? $"已定向到 {shortTarget}" : $"已保存输出：{shortTarget}";
                    row.StatusText.Foreground = app.IsRunning ? Res("AR.Text.Secondary") : Res("AR.Text.Tertiary");
                    row.StatusText.ToolTip = app.RouteStatusText + (string.IsNullOrWhiteSpace(app.PrimaryEndpointName) ? string.Empty : "\n目标：" + app.PrimaryEndpointName);
                }
                else if (app.RouteState == AudioRouteState.PendingActivation)
                {
                    row.StatusText.Text = "已设为默认输出；重新打开应用声音后生效";
                    row.StatusText.Foreground = Res("AR.Warning");
                    row.StatusText.ToolTip = app.RouteStatusText + "\n已保存的默认输出会在应用下一次打开音频流时应用；无需再次点击。";
                }
                else
                {
                    row.StatusText.Text = app.RouteState switch
                    {
                        AudioRouteState.Fallback => $"已回退到默认输出（原目标：{app.PrimaryEndpointName}）",
                        AudioRouteState.TargetMissing => $"目标不可用：{app.PrimaryEndpointName}",
                        AudioRouteState.Manual => "需要手动选择输出（点击查看说明）",
                        _ => app.RouteStatusText
                    };
                    row.StatusText.Foreground = Res("AR.Warning");
                    row.StatusText.ToolTip = app.RouteStatusText + "\n点击右侧其它输出可重新指定；无法自动改道时请用系统音量合成器。";
                }
            }

            if (row.ClearButton is not null)
            {
                row.ClearButton.Visibility = app.HasRoute ? Visibility.Visible : Visibility.Collapsed;
                row.ClearButton.ToolTip = "让应用恢复跟随 Windows 默认输出（等同于选择「系统默认」）";
            }

            if (row.DefaultCellButton is not null && row.DefaultCellLabel is not null)
            {
                if (!app.HasRoute)
                {
                    var defaultName = _snapshot.DefaultPlaybackName ?? "未检测到默认输出";
                    row.DefaultCellButton.Style = (Style)FindResource("ActiveRouteCellStyle");
                    row.DefaultCellButton.Background = Res("AR.AccentGradient");
                    row.DefaultCellButton.Foreground = Res("AR.Text.OnAccent");
                    row.DefaultCellButton.BorderThickness = new Thickness(0);
                    row.DefaultCellButton.FontWeight = FontWeights.SemiBold;
                    row.DefaultCellLabel.Text = "✓  系统默认";
                    row.DefaultCellButton.IsEnabled = true;
                    row.DefaultCellButton.Cursor = Cursors.Arrow;
                    row.DefaultCellButton.ToolTip = $"{app.DisplayName} 当前跟随系统默认输出：{defaultName}\n切换顶部「系统默认输出」后，此应用会一起改用新设备。";
                    System.Windows.Automation.AutomationProperties.SetName(row.DefaultCellButton, $"{app.DisplayName} 当前为系统默认输出");
                }
                else
                {
                    row.DefaultCellButton.Style = (Style)FindResource("RouteCellButtonStyle");
                    row.DefaultCellButton.Background = Brushes.Transparent;
                    row.DefaultCellButton.Foreground = Res("AR.Text.Secondary");
                    row.DefaultCellButton.BorderThickness = new Thickness(1);
                    row.DefaultCellButton.FontWeight = FontWeights.Normal;
                    row.DefaultCellLabel.Text = "＋  设为系统默认";
                    row.DefaultCellButton.IsEnabled = true;
                    row.DefaultCellButton.Cursor = Cursors.Hand;
                    row.DefaultCellButton.ToolTip = $"让 {app.DisplayName} 跟随 Windows 系统默认输出\n（清除为它单独指定的输出设备；当前系统默认：{_snapshot.DefaultPlaybackName ?? "无"}）";
                    System.Windows.Automation.AutomationProperties.SetName(row.DefaultCellButton, $"将 {app.DisplayName} 设为跟随系统默认输出");
                }
            }

            foreach (var cell in row.Cells.Values)
            {
                var deviceOnline = devices.Any(d => string.Equals(d.Id, cell.DeviceId, StringComparison.OrdinalIgnoreCase));
                var isPrimary = app.HasRoute && string.Equals(app.PrimaryEndpointId, cell.DeviceId, StringComparison.OrdinalIgnoreCase);
                if (isPrimary)
                {
                    cell.Button.Style = (Style)FindResource("ActiveRouteCellStyle");
                    cell.Button.Background = Res("AR.AccentGradient");
                    cell.Button.Foreground = Res("AR.Text.OnAccent");
                    cell.Button.BorderThickness = new Thickness(0);
                    cell.Button.FontWeight = FontWeights.SemiBold;
                    cell.Label.Text = "✓  主输出";
                    cell.Button.IsEnabled = true;
                    cell.Button.ToolTip = $"{app.DisplayName} 的主输出：{cell.DeviceName}\n{app.RouteStatusText}\n如需跟随系统默认，请点击「系统默认」列或「清除路由」。";
                    cell.Button.Cursor = Cursors.Arrow;
                    System.Windows.Automation.AutomationProperties.SetName(cell.Button, $"{app.DisplayName} 的主输出：{cell.DeviceName}");
                }
                else
                {
                    cell.Button.Style = (Style)FindResource("RouteCellButtonStyle");
                    cell.Button.Background = Brushes.Transparent;
                    cell.Button.Foreground = Res("AR.Text.Secondary");
                    cell.Button.BorderThickness = new Thickness(1);
                    cell.Button.FontWeight = FontWeights.Normal;
                    cell.Label.Text = "＋  设为主输出";
                    cell.Button.IsEnabled = snap.PolicyAvailable && deviceOnline;
                    cell.Button.ToolTip = snap.PolicyAvailable
                        ? $"把 {app.DisplayName} 的输出设为：{cell.DeviceName}"
                        : "按应用改道接口不可用，请打开系统音量合成器手动设置";
                    cell.Button.Cursor = Cursors.Hand;
                    System.Windows.Automation.AutomationProperties.SetName(cell.Button, $"将 {app.DisplayName} 的输出设为：{cell.DeviceName}");
                }
            }
        }
        finally
        {
            row.Updating = false;
        }
    }

    private void UpdateMeters()
    {
        if (!IsVisible) return;
        foreach (var row in _rows)
        {
            if (row.Meter is null) continue;
            var peak = _controller.GetPeak(row.AppKey);
            row.SmoothedPeak = peak >= row.SmoothedPeak ? peak : Math.Max(peak, row.SmoothedPeak * 0.84);
            if (row.SmoothedPeak < 0.0005) row.SmoothedPeak = 0;
            row.Meter.SetMeter(row.SmoothedPeak, row.IsActive && !(row.App?.Muted ?? false));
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
