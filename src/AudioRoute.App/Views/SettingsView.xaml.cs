using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AudioRoute.App.Core;
using AudioRoute.App.Shell;


namespace AudioRoute.App.Views;

public partial class SettingsView : UserControl, IAudioRoutePage
{
    private readonly AudioRouteController _controller;
    private readonly AutostartService _autostart = new();
    private readonly DispatcherTimer _feedbackTimer;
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

            var version = Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = $"AudioRoute {(version is null ? "0.2.0" : $"{version.Major}.{version.Minor}.{version.Build}")}";

            UpdateLogButtons(ui.LogLevel);
        }
        finally
        {
            _updating = false;
        }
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

    private void ShowFeedback(string message, bool warning)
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
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }
}
