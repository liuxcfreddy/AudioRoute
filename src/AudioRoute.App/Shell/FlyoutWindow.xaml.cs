using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AudioRoute.App.Controls;
using AudioRoute.App.Core;
using AudioRoute.App.Interop;
using AudioRoute.App.Models;

namespace AudioRoute.App.Shell;

public partial class FlyoutWindow : Window
{
    public const double ShadowMargin = 14;
    public const double CardWidth = 400;

    private readonly AudioRouteController _controller;
    private readonly DispatcherTimer _meterTimer;
    private readonly Dictionary<string, FlyoutAppRow> _rows = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _rowOrder = new();
    private AppSnapshot _snapshot = AppSnapshot.Empty;
    private string _activeTab = "playback";
    private string? _pickerAppKey;
    private string _pickerMode = PickerModeApp;
    private const string PickerModeApp = "app";
    private const string PickerModeDefaultOutput = "default-output";
    private string? _footerOverride;
    private bool _footerOverrideWarning;
    private DateTime _footerOverrideUntilUtc;
    private bool _overlayOpen;
    private bool _updatingOutputVolume;
    private bool _updatingInputVolume;

    public FlyoutWindow(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();
        _activeTab = controller.GetUiSettings().LastFlyoutTab;
        _meterTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _meterTimer.Tick += (_, _) => UpdatePeaks();
        SourceInitialized += OnSourceInitialized;
        PreviewKeyDown += OnPreviewKeyDown;
        IsVisibleChanged += OnIsVisibleChanged;
        SetTabVisuals();
    }

    public event Action? OpenConsoleRequested;
    public event Action? OpenSettingsRequested;
    public event Action<bool>? OverlayChanged;
    public event Action? EscapeRequested;

    public bool IsOverlayOpen => _overlayOpen;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex = (ex | NativeMethods.WS_EX_TOOLWINDOW) & ~NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            RefreshFromController();
            _meterTimer.Start();
        }
        else
        {
            _meterTimer.Stop();
            if (_overlayOpen) CloseOverlayInternal(raiseEvent: false);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_overlayOpen)
            {
                CloseOverlay();
            }
            else
            {
                EscapeRequested?.Invoke();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            SwitchTab(_activeTab == "playback" ? "microphone" : "playback", persist: true);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------ public visuals for controller

    public void PrepareShowVisuals()
    {
        SlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        RootCard.BeginAnimation(OpacityProperty, null);
        SlideTransform.Y = 12;
        RootCard.Opacity = 0;
    }

    public void PlayShowAnimation()
    {
        var duration = TimeSpan.FromMilliseconds(160);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        RootCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        SlideTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, duration) { EasingFunction = ease });
    }

    public void PlayHideAnimation()
    {
        var duration = TimeSpan.FromMilliseconds(120);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        RootCard.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, duration) { EasingFunction = ease });
        SlideTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 8, duration) { EasingFunction = ease });
    }

    public void ResetVisualState()
    {
        RootCard.BeginAnimation(OpacityProperty, null);
        SlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        RootCard.Opacity = 1;
        SlideTransform.Y = 0;
    }

    // ------------------------------------------------------------ data refresh

    public void RefreshFromController()
    {
        _snapshot = _controller.Snapshot;
        RefreshDefaultOutput();
        RefreshEndpointVolumes();
        RefreshPlaybackRows();
        RefreshMicrophoneRows();
        RefreshFooter();
        SetTabVisuals();
        UpdatePeaks();
    }

    private void RefreshDefaultOutput()
    {
        var name = _snapshot.DefaultPlaybackName;
        var defaultDevice = _snapshot.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, _snapshot.DefaultPlaybackId, StringComparison.OrdinalIgnoreCase));
        DefaultOutputName.Text = string.IsNullOrWhiteSpace(name) ? "未检测到默认输出" : DeviceDisplay.ShortName(name);
        DefaultOutputName.ToolTip = name;
        DefaultOutputGlyph.Text = defaultDevice?.Glyph ?? "\uE767";
        var hasChoices = _snapshot.PlaybackDevices.Any(d => d.IsDefault || (d.IsOnline && !d.IsHidden));
        DefaultOutputButton.IsEnabled = _snapshot.DefaultDeviceAvailable && hasChoices;
        DefaultOutputButton.ToolTip = string.IsNullOrWhiteSpace(name)
            ? "当前没有检测到系统默认输出设备"
            : $"当前系统默认输出：{name}\n点击切换默认输出设备（对所有跟随系统默认输出的应用立即生效）";
        System.Windows.Automation.AutomationProperties.SetName(DefaultOutputButton,
            "切换系统默认输出：当前 " + (string.IsNullOrWhiteSpace(name) ? "无" : DeviceDisplay.ShortName(name)));
    }

    private void RefreshEndpointVolumes()
    {
        var snap = _snapshot;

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
                OutputMuteButton.Foreground = snap.OutputMuted ? (Brush)FindResource("AR.Danger") : (Brush)FindResource("AR.Text.Secondary");
                OutputMuteButton.ToolTip = snap.OutputMuted ? "取消静音系统输出" : "静音系统输出";
                System.Windows.Automation.AutomationProperties.SetName(OutputMuteButton, snap.OutputMuted ? "取消静音系统输出" : "静音系统输出");
                OutputVolumeSlider.ToolTip = $"{(string.IsNullOrWhiteSpace(snap.DefaultPlaybackName) ? "当前默认输出" : snap.DefaultPlaybackName)} 的总体输出音量";
            }
            else
            {
                OutputVolumeText.Text = "不可用";
                OutputMuteButton.Content = "\uE767";
                OutputMuteButton.Foreground = (Brush)FindResource("AR.Text.Tertiary");
                OutputMuteButton.ToolTip = "当前输出设备不支持静音控制";
                OutputVolumeSlider.ToolTip = "当前输出设备不支持音量控制";
            }
        }
        finally
        {
            _updatingOutputVolume = false;
        }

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
                InputVolumeText.Text = $"{Math.Round(current * 100):0}%";
                InputMuteButton.Content = snap.InputMuted ? "\uE74F" : "\uE720";
                InputMuteButton.Foreground = snap.InputMuted ? (Brush)FindResource("AR.Danger") : (Brush)FindResource("AR.Text.Secondary");
                InputMuteButton.ToolTip = snap.InputMuted ? "取消静音默认麦克风" : "静音默认麦克风";
                System.Windows.Automation.AutomationProperties.SetName(InputMuteButton, snap.InputMuted ? "取消静音默认麦克风" : "静音默认麦克风");
                InputVolumeSlider.ToolTip = $"{(string.IsNullOrWhiteSpace(snap.DefaultMicName) ? "当前默认麦克风" : snap.DefaultMicName)} 的输入音量";
            }
            else
            {
                InputVolumeText.Text = "不可用";
                InputMuteButton.Content = "\uE720";
                InputMuteButton.Foreground = (Brush)FindResource("AR.Text.Tertiary");
                InputMuteButton.ToolTip = "当前默认麦克风不支持静音控制";
                InputVolumeSlider.ToolTip = "当前默认麦克风不支持输入音量控制";
            }
        }
        finally
        {
            _updatingInputVolume = false;
        }
    }

    private void OutputVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingOutputVolume) return;
        OutputVolumeText.Text = $"{Math.Round(e.NewValue):0}%";
        var result = _controller.SetOutputVolume(Math.Clamp(e.NewValue / 100.0, 0.0, 1.0));
        if (!result.Success) ShowFooterMessage(result.Message, true, 4.0);
    }

    private void OutputMuteButton_Click(object sender, RoutedEventArgs e)
    {
        var result = _controller.SetOutputMute(!_controller.Snapshot.OutputMuted);
        if (!result.Success) ShowFooterMessage(result.Message, true, 4.0);
        RefreshFromController();
    }

    private void InputVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingInputVolume) return;
        InputVolumeText.Text = $"{Math.Round(e.NewValue):0}%";
        var result = _controller.SetInputVolume(Math.Clamp(e.NewValue / 100.0, 0.0, 1.0));
        if (!result.Success) ShowFooterMessage(result.Message, true, 4.0);
    }

    private void InputMuteButton_Click(object sender, RoutedEventArgs e)
    {
        var result = _controller.SetInputMute(!_controller.Snapshot.InputMuted);
        if (!result.Success) ShowFooterMessage(result.Message, true, 4.0);
        RefreshFromController();
    }

    private void RefreshPlaybackRows()
    {
        var apps = _snapshot.Apps.Where(a => a.IsRunning || a.HasRoute).ToList();
        if (apps.Count == 0)
        {
            PlaybackItemsPanel.Children.Clear();
            _rows.Clear();
            _rowOrder.Clear();
            return;
        }

        var keys = apps.Select(a => a.Key).ToList();
        if (!keys.SequenceEqual(_rowOrder, StringComparer.OrdinalIgnoreCase))
        {
            PlaybackItemsPanel.Children.Clear();
            _rows.Clear();
            _rowOrder = keys;
            foreach (var app in apps)
            {
                var row = new FlyoutAppRow();
                row.Bind(app, _snapshot.DefaultPlaybackName);
                row.VolumeChanged += OnRowVolumeChanged;
                row.MuteToggled += OnRowMuteToggled;
                row.DeviceRequested += OnRowDeviceRequested;
                _rows[app.Key] = row;
                PlaybackItemsPanel.Children.Add(row);
            }
        }
        else
        {
            foreach (var app in apps)
            {
                if (_rows.TryGetValue(app.Key, out var row)) row.Bind(app, _snapshot.DefaultPlaybackName);
            }
        }
    }

    private void RefreshMicrophoneRows()
    {
        MicItemsPanel.Children.Clear();
        var mics = _snapshot.CaptureDevices.Where(d => !d.IsHidden || d.IsDefaultAny).ToList();
        if (mics.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "没有检测到麦克风。",
                FontSize = 13,
                Foreground = (Brush)FindResource("AR.Text.Secondary"),
                Margin = new Thickness(4, 12, 4, 12)
            };
            MicItemsPanel.Children.Add(empty);
            return;
        }

        foreach (var mic in mics)
        {
            MicItemsPanel.Children.Add(CreateMicRow(mic));
        }
    }

    private Button CreateMicRow(MicrophoneDeviceItem mic)
    {
        var accent = (Brush)FindResource("AR.Accent");
        var tertiary = (Brush)FindResource("AR.Text.Tertiary");
        var secondary = (Brush)FindResource("AR.Text.Secondary");
        var primary = (Brush)FindResource("AR.Text.Primary");
        var warning = (Brush)FindResource("AR.Warning");

        var btn = new Button
        {
            Style = (Style)FindResource("AR.Button.Ghost"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 7, 8, 7),
            Margin = new Thickness(0, 0, 0, 2),
            Tag = mic.Id,
            ToolTip = mic.IsOnline ? $"设为系统默认麦克风：{mic.Name}" : $"{mic.Name}（{mic.StateText}，不可选）"
        };
        btn.Click += MicRow_Click;
        System.Windows.Automation.AutomationProperties.SetName(btn, $"设为默认麦克风：{mic.Name}");
        System.Windows.Automation.AutomationProperties.SetHelpText(btn, mic.IsOnline ? $"当前：{mic.BadgeText} {mic.StateText}" : mic.StateText);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new TextBlock
        {
            Text = mic.IsDefaultAny ? "\u25CF" : "\u25CB",
            FontSize = 12,
            Foreground = mic.IsDefaultAny ? accent : tertiary,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Grid.SetColumn(dot, 0);
        grid.Children.Add(dot);

        var glyph = new TextBlock
        {
            Text = mic.Glyph,
            Style = (Style)FindResource("AR.IconText"),
            FontSize = 14,
            Foreground = mic.IsOnline ? secondary : tertiary,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Grid.SetColumn(glyph, 1);
        grid.Children.Add(glyph);

        var name = new TextBlock
        {
            Text = mic.Name,
            FontSize = 13,
            FontWeight = mic.IsDefaultAny ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = mic.IsOnline ? primary : tertiary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetColumn(name, 2);
        grid.Children.Add(name);

        if (!string.IsNullOrEmpty(mic.BadgeText))
        {
            var badge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2, 7, 2),
                Background = new SolidColorBrush(Color.FromArgb(38, 76, 194, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = mic.BadgeText, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = accent }
            };
            Grid.SetColumn(badge, 3);
            grid.Children.Add(badge);
        }

        var stateText = new TextBlock
        {
            Text = mic.IsOnline ? (mic.IsBluetooth ? "蓝牙" : string.Empty) : mic.StateText,
            FontSize = 10,
            Foreground = mic.IsOnline ? tertiary : warning,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 0, 0)
        };
        Grid.SetColumn(stateText, 4);
        grid.Children.Add(stateText);

        btn.Content = grid;
        return btn;
    }

    private void RefreshFooter()
    {
        if (_footerOverride is not null && DateTime.UtcNow < _footerOverrideUntilUtc)
        {
            FooterText.Text = _footerOverride;
            FooterText.Foreground = _footerOverrideWarning ? (Brush)FindResource("AR.Warning") : (Brush)FindResource("AR.Text.Secondary");
            FooterDot.Fill = _footerOverrideWarning ? (Brush)FindResource("AR.Warning") : (Brush)FindResource("AR.Success");
            FooterRightText.Text = string.Empty;
            return;
        }

        _footerOverride = null;
        var snap = _snapshot;
        if (!snap.DefaultDeviceAvailable)
        {
            FooterDot.Fill = (Brush)FindResource("AR.Warning");
            FooterText.Foreground = (Brush)FindResource("AR.Warning");
            FooterText.Text = "默认麦克风切换接口不可用，请打开 Windows 声音设置";
        }
        else if (!snap.HasMicrophone)
        {
            FooterDot.Fill = (Brush)FindResource("AR.Warning");
            FooterText.Foreground = (Brush)FindResource("AR.Warning");
            FooterText.Text = "未检测到可用麦克风";
        }
        else
        {
            var same = string.Equals(snap.DefaultMicId, snap.DefaultCommMicId, StringComparison.OrdinalIgnoreCase);
            var defaultMicOnline = snap.CaptureDevices.Any(c => c.IsDefault && c.IsOnline);
            FooterDot.Fill = defaultMicOnline ? (Brush)FindResource("AR.Success") : (Brush)FindResource("AR.Warning");
            FooterText.Foreground = defaultMicOnline ? (Brush)FindResource("AR.Text.Secondary") : (Brush)FindResource("AR.Warning");
            FooterText.Text = same
                ? $"默认麦克风：{DeviceDisplay.ShortName(snap.DefaultMicName)}"
                : $"输入：{DeviceDisplay.ShortName(snap.DefaultMicName)}  ·  通信：{DeviceDisplay.ShortName(snap.DefaultCommMicName)}";
            FooterText.ToolTip = same
                ? snap.DefaultMicName
                : $"默认输入：{snap.DefaultMicName ?? "无"}\n默认通信输入：{snap.DefaultCommMicName ?? "无"}";
        }

        var routed = snap.Apps.Count(a => a.HasRoute);
        var running = snap.Apps.Count(a => a.IsRunning);
        FooterRightText.Text = routed > 0 ? $"{running} 个应用 · {routed} 路已路由" : $"{running} 个应用";
    }

    private void UpdatePeaks()
    {
        if (!IsVisible) return;
        foreach (var pair in _rows)
        {
            pair.Value.UpdatePeak(_controller.GetPeak(pair.Key));
        }
    }

    private void ShowFooterMessage(string message, bool warning, double seconds = 3.5)
    {
        _footerOverride = message;
        _footerOverrideWarning = warning;
        _footerOverrideUntilUtc = DateTime.UtcNow.AddSeconds(seconds);
        RefreshFooter();
    }

    // ------------------------------------------------------------ row events

    private void OnRowVolumeChanged(string appKey, double volume)
    {
        _controller.SetAppVolume(appKey, volume);
    }

    private void OnRowMuteToggled(string appKey)
    {
        var app = _snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, appKey, StringComparison.OrdinalIgnoreCase));
        if (app is null) return;
        _controller.SetAppMute(appKey, !app.Muted);
    }

    private void OnRowDeviceRequested(string appKey, FlyoutAppRow row)
    {
        OpenDevicePicker(appKey);
    }

    // ------------------------------------------------------------ device picker overlay

    private void OpenDevicePicker(string appKey)
    {
        var app = _snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, appKey, StringComparison.OrdinalIgnoreCase));
        if (app is null) return;
        if (!_snapshot.PolicyAvailable)
        {
            ShowFooterMessage("按应用改道接口不可用，请打开系统音量合成器手动选择输出", true, 5);
            return;
        }

        _pickerMode = PickerModeApp;
        _pickerAppKey = appKey;
        PickerTitle.Text = "选择输出设备";
        PickerSubtitle.Text = app.DisplayName;

        var devices = _snapshot.PlaybackDevices
            .Where(d => !d.IsHidden && d.IsOnline)
            .OrderByDescending(d => string.Equals(d.Id, app.PrimaryEndpointId, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        PopulatePicker(devices, d => string.Equals(d.Id, app.PrimaryEndpointId, StringComparison.OrdinalIgnoreCase), "把输出设为：", showDefaultBadge: true);
        PickerItemsPanel.Children.Insert(0, CreateFollowDefaultOption(app));
        PickerItemsPanel.Children.Insert(1, new Border
        {
            Height = 1,
            Background = (Brush)FindResource("AR.Divider"),
            Margin = new Thickness(2, 4, 2, 6)
        });
        OpenOverlay();
    }

    /// <summary>Top option in the per-app picker: no dedicated route, follow the Windows default output.</summary>
    private Button CreateFollowDefaultOption(AudioAppItem app)
    {
        var followsDefault = !app.HasRoute;
        var defaultLabel = string.IsNullOrWhiteSpace(_snapshot.DefaultPlaybackName)
            ? "未检测到默认输出"
            : DeviceDisplay.ShortName(_snapshot.DefaultPlaybackName);
        var btn = new Button
        {
            Style = (Style)FindResource("AR.Button.Ghost"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 9, 10, 9),
            Margin = new Thickness(0, 0, 0, 2),
            Tag = app.Key,
            Background = followsDefault ? (Brush)FindResource("AR.AccentSoft") : Brushes.Transparent
        };
        btn.Click += FollowDefault_Click;
        System.Windows.Automation.AutomationProperties.SetName(btn, "把输出设为：系统默认" + (followsDefault ? "（当前）" : string.Empty));
        System.Windows.Automation.AutomationProperties.SetHelpText(btn, "跟随系统默认输出：当前 " + (_snapshot.DefaultPlaybackName ?? "无"));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });

        var glyph = new TextBlock
        {
            Text = "\uE72C",
            Style = (Style)FindResource("AR.IconText"),
            Foreground = followsDefault ? (Brush)FindResource("AR.Accent") : (Brush)FindResource("AR.Text.Secondary")
        };
        Grid.SetColumn(glyph, 0);
        grid.Children.Add(glyph);

        var texts = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        texts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        texts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var name = new TextBlock
        {
            Text = "系统默认",
            FontSize = 13,
            FontWeight = followsDefault ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 0);
        texts.Children.Add(name);
        var hint = new TextBlock
        {
            Text = "跟随默认输出 · 当前 " + defaultLabel,
            FontSize = 10.5,
            Foreground = (Brush)FindResource("AR.Text.Tertiary"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 0, 0),
            ToolTip = _snapshot.DefaultPlaybackName
        };
        Grid.SetColumn(hint, 1);
        texts.Children.Add(hint);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);

        var check = new TextBlock
        {
            Text = followsDefault ? "\uE73E" : string.Empty,
            FontFamily = (FontFamily)FindResource("AR.Font.Icon"),
            FontSize = 12,
            Foreground = (Brush)FindResource("AR.Accent"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(check, 2);
        grid.Children.Add(check);

        btn.Content = grid;
        return btn;
    }

    private async void FollowDefault_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string appKey }) return;
        var appName = _snapshot.Apps.FirstOrDefault(a => string.Equals(a.Key, appKey, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? "应用";
        CloseOverlay();
        OperationResult result;
        try
        {
            result = await Task.Run(() => _controller.ClearRoute(appKey));
        }
        catch (Exception ex)
        {
            result = OperationResult.Fail("切换为系统默认时出错：" + ex.Message);
        }

        ShowFooterMessage(result.Success ? result.Message : $"{appName}：{result.Message}", !result.Success, result.Success ? 3.2 : 5.0);
        RefreshFromController();
    }

    private void OpenDefaultOutputPicker()
    {
        if (!_snapshot.DefaultDeviceAvailable)
        {
            ShowFooterMessage("默认设备切换接口不可用，请打开 Windows 声音设置手动切换", true, 5);
            return;
        }

        var devices = PlaybackOutputList.ForSwitcher(_snapshot.PlaybackDevices);
        if (devices.Count == 0)
        {
            ShowFooterMessage("没有可用的播放设备", true, 4);
            return;
        }

        _pickerMode = PickerModeDefaultOutput;
        _pickerAppKey = null;
        PickerTitle.Text = "切换系统默认输出";
        PickerSubtitle.Text = "当前：" + (string.IsNullOrWhiteSpace(_snapshot.DefaultPlaybackName) ? "无" : _snapshot.DefaultPlaybackName);
        PopulatePicker(devices, d => string.Equals(d.Id, _snapshot.DefaultPlaybackId, StringComparison.OrdinalIgnoreCase), "设为系统默认输出：", showDefaultBadge: false);
        OpenOverlay();
    }

    private void OpenOverlay()
    {
        _overlayOpen = true;
        OverlayLayer.Visibility = Visibility.Visible;
        OverlayChanged?.Invoke(true);
    }

    private void PopulatePicker(List<AudioDeviceItem> devices, Func<AudioDeviceItem, bool> isCurrentSelector, string automationPrefix, bool showDefaultBadge)
    {
        PickerItemsPanel.Children.Clear();
        if (devices.Count == 0)
        {
            PickerItemsPanel.Children.Add(new TextBlock
            {
                Text = "没有可用的播放设备。",
                FontSize = 13,
                Foreground = (Brush)FindResource("AR.Text.Secondary"),
                Margin = new Thickness(4, 12, 4, 12)
            });
        }

        foreach (var device in devices)
        {
            var isCurrent = isCurrentSelector(device);
            var btn = new Button
            {
                Style = (Style)FindResource("AR.Button.Ghost"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 2),
                Tag = device.Id,
                Background = isCurrent ? (Brush)FindResource("AR.AccentSoft") : Brushes.Transparent
            };
            btn.Click += PickDevice_Click;
            System.Windows.Automation.AutomationProperties.SetName(btn, automationPrefix + device.Name + (isCurrent ? "（当前）" : string.Empty));

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });

            var glyph = new TextBlock
            {
                Text = device.Glyph,
                Style = (Style)FindResource("AR.IconText"),
                Foreground = isCurrent ? (Brush)FindResource("AR.Accent") : (Brush)FindResource("AR.Text.Secondary")
            };
            Grid.SetColumn(glyph, 0);
            grid.Children.Add(glyph);

            var name = new TextBlock
            {
                Text = device.Name,
                FontSize = 13,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);

            var badges = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (showDefaultBadge && device.IsDefault)
            {
                badges.Children.Add(CreateBadge("默认设备"));
            }
            else if (!device.IsOnline)
            {
                badges.Children.Add(CreateBadge(device.StateText));
            }

            Grid.SetColumn(badges, 2);
            grid.Children.Add(badges);

            var check = new TextBlock
            {
                Text = isCurrent ? "\uE73E" : string.Empty,
                FontFamily = (FontFamily)FindResource("AR.Font.Icon"),
                FontSize = 12,
                Foreground = (Brush)FindResource("AR.Accent"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(check, 3);
            grid.Children.Add(check);

            btn.Content = grid;
            PickerItemsPanel.Children.Add(btn);
        }
    }

    private Border CreateBadge(string text)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(6, 0, 0, 0),
            Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            Child = new TextBlock { Text = text, FontSize = 10, Foreground = (Brush)FindResource("AR.Text.Secondary") }
        };
    }

    private async void PickDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string endpointId }) return;
        if (_pickerMode == PickerModeDefaultOutput)
        {
            var outputName = _snapshot.PlaybackDevices.FirstOrDefault(d => string.Equals(d.Id, endpointId, StringComparison.OrdinalIgnoreCase))?.Name ?? "目标设备";
            CloseOverlay();
            var switchResult = await Task.Run(() => _controller.SetDefaultPlayback(endpointId));
            if (switchResult.Success)
            {
                ShowFooterMessage($"已将系统默认输出切换为 {DeviceDisplay.ShortName(outputName)}", false, 3.0);
            }
            else
            {
                ShowFooterMessage(switchResult.Message, true, 5.0);
            }

            RefreshFromController();
            return;
        }

        if (_pickerAppKey is null) return;
        var appKey = _pickerAppKey;
        var deviceName = _snapshot.PlaybackDevices.FirstOrDefault(d => d.Id == endpointId)?.Name ?? "目标设备";
        CloseOverlay();

        var result = await Task.Run(() => _controller.SetPrimary(appKey, endpointId));
        if (result.Success)
        {
            var pending = result.Message.Contains("重新打开", StringComparison.Ordinal);
            ShowFooterMessage(result.Message, pending, pending ? 5.0 : 3.0);
        }
        else
        {
            ShowFooterMessage(result.Message, true, 5.0);
        }

        RefreshFromController();
    }

    private void CloseOverlay()
    {
        if (!_overlayOpen) return;
        CloseOverlayInternal(raiseEvent: true);
    }

    private void CloseOverlayInternal(bool raiseEvent)
    {
        _overlayOpen = false;
        _pickerAppKey = null;
        _pickerMode = PickerModeApp;
        OverlayLayer.Visibility = Visibility.Collapsed;
        PickerItemsPanel.Children.Clear();
        if (raiseEvent) OverlayChanged?.Invoke(false);
    }

    private void CloseOverlay_Click(object sender, RoutedEventArgs e) => CloseOverlay();

    private void OverlayCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void OverlayLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        CloseOverlay();
    }

    // ------------------------------------------------------------ tabs

    private void PlaybackTab_Click(object sender, RoutedEventArgs e) => SwitchTab("playback", persist: true);

    private void MicrophoneTab_Click(object sender, RoutedEventArgs e) => SwitchTab("microphone", persist: true);

    private void SwitchTab(string tab, bool persist)
    {
        _activeTab = tab == "microphone" ? "microphone" : "playback";
        SetTabVisuals();
        if (persist)
        {
            _controller.SetUiSettings(ui => ui.LastFlyoutTab = _activeTab);
        }
    }

    private void SetTabVisuals()
    {
        var playback = _activeTab != "microphone";
        var hasApps = _snapshot.Apps.Any(a => a.IsRunning || a.HasRoute);
        PlaybackTabButton.IsChecked = playback;
        MicrophoneTabButton.IsChecked = !playback;
        PlaybackTabPanel.Visibility = playback ? Visibility.Visible : Visibility.Collapsed;
        PlaybackEmptyPanel.Visibility = playback && !hasApps ? Visibility.Visible : Visibility.Collapsed;
        PlaybackScroll.Visibility = playback && hasApps ? Visibility.Visible : Visibility.Collapsed;
        MicrophoneScroll.Visibility = playback ? Visibility.Collapsed : Visibility.Visible;
        HeaderSubText.Text = playback ? "快控面板 · 默认输出与播放路由" : "快控面板 · 默认麦克风";
    }

    private void DefaultOutputButton_Click(object sender, RoutedEventArgs e) => OpenDefaultOutputPicker();

    // ------------------------------------------------------------ mic click

    private async void MicRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string endpointId }) return;
        var mic = _snapshot.CaptureDevices.FirstOrDefault(m => string.Equals(m.Id, endpointId, StringComparison.OrdinalIgnoreCase));
        if (mic is null) return;
        if (!mic.IsOnline)
        {
            ShowFooterMessage($"{mic.Name} 当前不可用（{mic.StateText}）", true, 3.5);
            return;
        }

        var result = await Task.Run(() => _controller.SetDefaultMicrophone(endpointId));
        if (result.Success)
        {
            ShowFooterMessage($"已将系统默认麦克风切换为 {mic.Name}", false, 3.0);
        }
        else
        {
            ShowFooterMessage(result.Message, true, 5.0);
        }

        RefreshFromController();
    }

    // ------------------------------------------------------------ header buttons

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettingsRequested?.Invoke();

    private void OpenConsoleButton_Click(object sender, RoutedEventArgs e) => OpenConsoleRequested?.Invoke();
}
