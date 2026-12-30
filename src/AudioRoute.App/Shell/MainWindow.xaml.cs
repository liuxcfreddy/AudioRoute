using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AudioRoute.App.Core;
using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using AudioRoute.App.Themes;
using AudioRoute.App.Views;

namespace AudioRoute.App.Shell;

public partial class MainWindow : Window
{
    private static readonly Dictionary<string, (string Title, string Subtitle)> PageMeta = new()
    {
        ["playback"] = ("播放路由", "把每个应用的播放输出定向到它该去的设备；音量、静音与实时电平和系统音量合成器保持同步。"),
        ["microphone"] = ("麦克风", "一键切换 Windows 的系统默认麦克风，等同于在系统声音设置中选择默认输入设备。"),
        ["devices"] = ("设备管理", "选择哪些播放和采集设备显示在 AudioRoute 里；不会禁用或修改 Windows 设备本身。"),
        ["settings"] = ("设置", "启动方式、回退策略、日志级别、数据位置与更新检查。"),
        ["diagnostics"] = ("诊断", "查看系统接口状态、最近事件，导出诊断包或在需要时还原所有系统修改。")
    };

    private readonly AudioRouteController _controller;
    private readonly AutostartService _autostart = new();
    private readonly Dictionary<string, IAudioRoutePage> _pages = new();
    private string _currentPageKey = "playback";
    private bool _loaded;

    public MainWindow(AudioRouteController controller)
    {
        _controller = controller;
        InitializeComponent();
        SidebarVersionText.Text = $"{AppVersion.DisplayWithV} · MIT";

        _pages["playback"] = new PlaybackRoutesView(controller);
        _pages["microphone"] = new MicrophoneView(controller);
        _pages["devices"] = new DevicesView(controller);
        _pages["settings"] = new SettingsView(controller);
        _pages["diagnostics"] = new DiagnosticsView(controller);

        LoadIcon();
        RestorePlacement();
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        StateChanged += OnWindowStateChanged;
        ThemeManager.ThemeChanged += OnThemeChanged;
        NavigateTo("playback", persist: false);
    }

    public bool AllowClose { get; set; }

    private void LoadIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(iconPath))
            {
                var frame = BitmapFrame.Create(new Uri(iconPath, UriKind.Absolute));
                Icon = frame;
                BrandImage.Source = frame;
            }
        }
        catch
        {
            // Icon is optional.
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetDwmAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ThemeManager.IsDark ? 1 : 0);
        NativeMethods.SetDwmAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, NativeMethods.DWMWCP_ROUND);
    }

    private void OnThemeChanged()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetDwmAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ThemeManager.IsDark ? 1 : 0);
        if (_loaded) RefreshFromController();
    }

    private void RestorePlacement()
    {
        var placement = _controller.GetUiSettings().Window;
        var vx = SystemParameters.VirtualScreenLeft;
        var vy = SystemParameters.VirtualScreenTop;
        var vw = SystemParameters.VirtualScreenWidth;
        var vh = SystemParameters.VirtualScreenHeight;

        var width = Math.Clamp(placement.Width, MinWidth, Math.Max(MinWidth, vw));
        var height = Math.Clamp(placement.Height, MinHeight, Math.Max(MinHeight, vh));
        var left = placement.Left;
        var top = placement.Top;

        // Ensure a reasonable part of the window is on a visible virtual screen.
        var visible = left + width - 120 >= vx && left + 120 <= vx + vw && top + height - 80 >= vy && top + 40 <= vy + vh;
        if (!visible)
        {
            left = vx + (vw - width) / 2;
            top = vy + (vh - height) / 2;
        }

        Width = width;
        Height = height;
        Left = Math.Max(vx - width + 160, left);
        Top = Math.Max(vy, top);
        if (placement.Maximized) WindowState = WindowState.Maximized;
    }

    public void SavePlacement()
    {
        if (!_loaded) return;
        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;
        if (bounds.IsEmpty || bounds.Width < MinWidth || bounds.Height < MinHeight) return;
        _controller.SetUiSettings(ui =>
        {
            ui.Window.Left = bounds.Left;
            ui.Window.Top = bounds.Top;
            ui.Window.Width = bounds.Width;
            ui.Window.Height = bounds.Height;
            ui.Window.Maximized = WindowState == WindowState.Maximized;
        });
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loaded = true;
        RefreshFromController();
        if (!_controller.GetUiSettings().OnboardingCompleted)
        {
            ShowOnboarding();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        SavePlacement();
        if (AllowClose) return;
        e.Cancel = true;
        Hide();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    public void ShowAndActivate(string? pageKey = null)
    {
        if (pageKey is not null && PageMeta.ContainsKey(pageKey))
        {
            NavigateTo(pageKey, persist: false);
        }

        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetForegroundWindow(hwnd);
        if (_loaded)
        {
            RefreshFromController();
            if (!_controller.GetUiSettings().OnboardingCompleted) ShowOnboarding();
        }
    }

    public void NavigateTo(string pageKey, bool persist = false)
    {
        if (!PageMeta.ContainsKey(pageKey)) pageKey = "playback";
        _currentPageKey = pageKey;
        var navs = new Dictionary<string, ToggleButton>
        {
            ["playback"] = NavPlayback,
            ["microphone"] = NavMicrophone,
            ["devices"] = NavDevices,
            ["settings"] = NavSettings,
            ["diagnostics"] = NavDiagnostics
        };
        foreach (var pair in navs) pair.Value.IsChecked = pair.Key == pageKey;
        var meta = PageMeta[pageKey];
        PageTitleText.Text = meta.Title;
        PageSubtitleText.Text = meta.Subtitle;
        PageHost.Content = _pages[pageKey];
        if (_loaded) _pages[pageKey].RefreshFromController();
    }

    public void RefreshFromController()
    {
        var snap = _controller.Snapshot;
        UpdateHeader(snap);
        if (_pages.TryGetValue(_currentPageKey, out var page) && IsLoaded)
        {
            page.RefreshFromController();
        }
    }

    private void UpdateHeader(AppSnapshot snap)
    {
        if (!snap.PolicyAvailable)
        {
            HeaderStatusDot.Fill = (Brush)FindResource("AR.Warning");
            HeaderStatusText.Text = "按应用改道不可用";
            HeaderStatusText.Foreground = (Brush)FindResource("AR.Warning");
        }
        else if (!snap.DefaultDeviceAvailable)
        {
            HeaderStatusDot.Fill = (Brush)FindResource("AR.Warning");
            HeaderStatusText.Text = "默认输出/麦克风切换不可用";
            HeaderStatusText.Foreground = (Brush)FindResource("AR.Warning");
        }
        else
        {
            HeaderStatusDot.Fill = (Brush)FindResource("AR.Success");
            HeaderStatusText.Text = "运行中";
            HeaderStatusText.Foreground = (Brush)FindResource("AR.Text.Secondary");
        }

        SidebarOutputText.Text = string.IsNullOrWhiteSpace(snap.DefaultPlaybackName) ? "未检测到默认输出" : DeviceDisplay.ShortName(snap.DefaultPlaybackName);
        SidebarOutputText.ToolTip = snap.DefaultPlaybackName ?? "未检测到默认输出";
        SidebarOutputText.Foreground = snap.PlaybackDevices.Any(d => d.IsDefault && d.IsOnline)
            ? (Brush)FindResource("AR.Text.Secondary")
            : (Brush)FindResource("AR.Warning");
        SidebarOutputButton.ToolTip = "当前系统默认输出：" + (snap.DefaultPlaybackName ?? "无") + "\n点击打开播放路由页切换默认输出";

        SidebarMicText.Text = string.IsNullOrWhiteSpace(snap.DefaultMicName) ? "未检测到默认麦克风" : DeviceDisplay.ShortName(snap.DefaultMicName);
        SidebarMicText.ToolTip = snap.DefaultMicName ?? "未检测到默认麦克风";
        SidebarMicText.Foreground = snap.CaptureDevices.Any(c => c.IsDefault && c.IsOnline)
            ? (Brush)FindResource("AR.Text.Secondary")
            : (Brush)FindResource("AR.Warning");
        SidebarMicButton.ToolTip = "当前系统默认麦克风：" + (snap.DefaultMicName ?? "无") + "\n点击打开麦克风页";
    }

    private void SidebarOutput_Click(object sender, RoutedEventArgs e) => NavigateTo("playback");

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, NavPlayback)) NavigateTo("playback");
        else if (ReferenceEquals(sender, NavMicrophone)) NavigateTo("microphone");
        else if (ReferenceEquals(sender, NavDevices)) NavigateTo("devices");
        else if (ReferenceEquals(sender, NavSettings)) NavigateTo("settings");
        else if (ReferenceEquals(sender, NavDiagnostics)) NavigateTo("diagnostics");
    }

    private void SidebarMic_Click(object sender, RoutedEventArgs e) => NavigateTo("microphone");

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { /* ignore */ }
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    // ------------------------------------------------------------ onboarding

    private void ShowOnboarding()
    {
        OnboardingAutostartCheck.IsChecked = true;
        OnboardingOverlay.Visibility = Visibility.Visible;
    }

    private void OnboardingStart_Click(object sender, RoutedEventArgs e)
    {
        var autostart = OnboardingAutostartCheck.IsChecked == true;
        _autostart.SetEnabled(autostart);
        _controller.SetUiSettings(ui => ui.OnboardingCompleted = true);
        OnboardingOverlay.Visibility = Visibility.Collapsed;
        RefreshFromController();
    }

    private void OnboardingSkip_Click(object sender, RoutedEventArgs e)
    {
        _controller.SetUiSettings(ui => ui.OnboardingCompleted = true);
        OnboardingOverlay.Visibility = Visibility.Collapsed;
    }
}
