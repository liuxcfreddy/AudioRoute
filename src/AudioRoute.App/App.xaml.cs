using System.Windows;
using System.Windows.Threading;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;
using AudioRoute.App.Models;
using AudioRoute.App.Shell;
using AudioRoute.App.Storage;
using AudioRoute.App.Themes;
using AudioRoute.App.Updates;

namespace AudioRoute.App;

public partial class App : Application
{
    private AppPaths? _paths;
    private AppLog? _log;
    private EventRing? _events;
    private AudioRouteController? _controller;
    private SingleInstanceService? _singleInstance;
    private MainWindow? _mainWindow;
    private FlyoutController? _flyoutController;
    private TrayIconService? _trayIcon;
    private AutostartService? _autostart;
    private CancellationTokenSource? _startupUpdateCts;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = e.Args ?? Array.Empty<string>();
        var isAutostart = HasArg(args, "--autostart");
        var isShowFlyout = HasArg(args, "--show-flyout");
        var isExitSignal = HasArg(args, "--exit");
        var startPage = GetArgValue(args, "--page");

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.IsFirstInstance)
        {
            if (isExitSignal) _singleInstance.SignalExit();
            else if (isShowFlyout) _singleInstance.SignalShowFlyout();
            else if (!isAutostart) _singleInstance.SignalShowMain();
            Shutdown(0);
            return;
        }

        try
        {
            _paths = new AppPaths();
            _log = new AppLog(_paths);
            _log.SetComponent("app");
            _events = new EventRing();
            _autostart = new AutostartService();

            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += (_, args2) =>
            {
                try { _log?.Error("Unhandled exception: " + args2.ExceptionObject); } catch { }
            };
            TaskScheduler.UnobservedTaskException += (_, args2) =>
            {
                try { _log?.Warn("Unobserved task exception: " + args2.Exception.GetBaseException().Message); } catch { }
                args2.SetObserved();
            };

            _controller = new AudioRouteController(_paths, _log, _events);
            _controller.StateChanged += OnControllerStateChanged;
            _controller.ExitRequested += ExitApplication;

            ThemeManager.Apply(_controller.GetUiSettings().Theme);
            _mainWindow = new MainWindow(_controller);
            _flyoutController = new FlyoutController(_controller, _log);
            ThemeManager.ThemeChanged += () => _flyoutController?.RefreshContent();
            _mainWindow.IsVisibleChanged += (_, _) => UpdateMeteringState();
            _flyoutController.Window.IsVisibleChanged += (_, _) => UpdateMeteringState();
            UpdateMeteringState();
            _flyoutController.OpenConsoleRequested += () =>
            {
                _flyoutController.HideFromExternal("open-console");
                ShowMainWindow();
            };
            _flyoutController.OpenSettingsRequested += () =>
            {
                _flyoutController.HideFromExternal("open-settings");
                ShowMainWindow("settings");
            };

            _trayIcon = new TrayIconService(_log);
            _trayIcon.LeftClick += point => _flyoutController.ToggleFromTray(point);
            _trayIcon.NotificationClicked += () => Dispatcher.BeginInvoke(() => ShowMainWindow("settings"));
            _trayIcon.MenuBuilder = BuildTrayMenu;
            _trayIcon.SetTooltip(BuildTrayTooltip());

            _singleInstance.StartListening(
                showMain: () => Dispatcher.BeginInvoke(() => ShowMainWindow()),
                showFlyout: () => Dispatcher.BeginInvoke(ShowFlyoutFromExternal),
                exit: () => Dispatcher.BeginInvoke(ExitApplication));

            if (!isAutostart)
            {
                ShowMainWindow(startPage);
            }

            if (isShowFlyout)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ShowFlyoutFromExternal));
            }

            _startupUpdateCts = new CancellationTokenSource();
            _ = CheckForUpdatesOnStartupAsync(_paths, _log, _startupUpdateCts.Token);

            _log.Info("app", $"Started. autostart={isAutostart} showFlyout={isShowFlyout} dataDir={_paths.Root}");
        }
        catch (Exception ex)
        {
            try { _log?.Error("Startup failed: " + ex); } catch { }
            MessageBox.Show("AudioRoute 启动失败：\n" + ex.Message, "AudioRoute", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static bool HasArg(string[] args, string flag)
        => args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? GetArgValue(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }

        return null;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            _log?.Error("UI exception: " + e.Exception);
        }
        catch
        {
            // ignore
        }

        // Keep the tray application alive after unexpected UI errors; the action itself has failed.
        e.Handled = true;
    }

    private void OnControllerStateChanged()
    {
        if (_exiting) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (_exiting) return;
            // Hidden windows do not need to rebuild their visual trees every refresh tick; they refresh on show.
            if (_mainWindow?.IsVisible == true) _mainWindow.RefreshFromController();
            _flyoutController?.RefreshContent();
            UpdateTrayTooltip();
        }));
    }

    private void UpdateMeteringState()
    {
        if (_controller is null) return;
        _controller.MeteringActive = (_mainWindow?.IsVisible == true) || (_flyoutController?.Window.IsVisible == true);
    }

    private void ShowMainWindow(string? pageKey = null)
    {
        if (_exiting || _mainWindow is null) return;
        _mainWindow.ShowAndActivate(pageKey);
        UpdateMeteringState();
    }

    private void ShowFlyoutFromExternal()
    {
        if (_exiting || _flyoutController is null) return;
        _flyoutController.ShowFromExternal();
    }

    private async Task CheckForUpdatesOnStartupAsync(AppPaths paths, AppLog log, CancellationToken cancellationToken)
    {
        try
        {
            var service = new UpdateService(paths, log);
            var result = await service.CheckForUpdatesOnStartupAsync(cancellationToken).ConfigureAwait(false);
            if (result is null || cancellationToken.IsCancellationRequested) return;
            var notification = UpdateService.CreateStartupUpdateNotification(result);
            if (notification is null) return;

            await Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_exiting || cancellationToken.IsCancellationRequested) return;
                if (_trayIcon?.ShowNotification(notification.Title, notification.Body) == true)
                {
                    log.Info("update", $"已通过 Windows 通知提醒新版本 {UpdateVersion.FormatDisplay(result.LatestVersion)}。");
                }
            }));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Application is exiting.
        }
        catch (Exception ex)
        {
            try { log.Debug("update", "启动检查异常：" + ex.Message); } catch { }
        }
    }

    private IReadOnlyList<TrayMenuEntry> BuildTrayMenu()
    {
        var autoStart = _autostart?.IsEnabled() ?? false;
        var entries = new List<TrayMenuEntry>
        {
            new("打开控制台", () => ShowMainWindow()),
            new(string.Empty, IsSeparator: true)
        };

        var snap = _controller?.Snapshot;
        if (snap is not null && snap.DefaultDeviceAvailable)
        {
            var outputs = PlaybackOutputList.ForSwitcher(snap.PlaybackDevices);
            if (outputs.Count > 0)
            {
                entries.Add(new TrayMenuEntry("系统默认输出", IsEnabled: false));
                foreach (var device in outputs)
                {
                    var id = device.Id;
                    var name = device.Name;
                    var label = "  " + DeviceDisplay.ShortName(device.Name) + (device.IsOnline ? string.Empty : $"（{device.StateText}）");
                    entries.Add(new TrayMenuEntry(label, () => _ = SwitchDefaultOutputFromTrayAsync(id, name), IsChecked: device.IsDefault, IsEnabled: device.IsOnline || device.IsDefault));
                }

                entries.Add(new TrayMenuEntry(string.Empty, IsSeparator: true));
            }
        }

        entries.Add(new TrayMenuEntry(autoStart ? "开机自启（已开启）" : "开机自启", ToggleAutostart, IsChecked: autoStart));
        entries.Add(new TrayMenuEntry(string.Empty, IsSeparator: true));
        entries.Add(new TrayMenuEntry("退出 AudioRoute", ExitApplication));
        return entries;
    }

    private async Task SwitchDefaultOutputFromTrayAsync(string endpointId, string deviceName)
    {
        if (_controller is null) return;
        try
        {
            var result = await Task.Run(() => _controller.SetDefaultPlayback(endpointId));
            if (!result.Success)
            {
                _log?.Warn("app", $"Tray switch default output failed: {result.Message}");
            }
            else
            {
                _log?.Info("app", $"Tray switched default output to {deviceName}.");
            }
        }
        catch (Exception ex)
        {
            _log?.Warn("app", "Tray switch default output error: " + ex.Message);
        }

        UpdateTrayTooltip();
        _mainWindow?.RefreshFromController();
        _flyoutController?.RefreshContent();
    }

    private void ToggleAutostart()
    {
        if (_autostart is null) return;
        var enable = !_autostart.IsEnabled();
        var ok = _autostart.SetEnabled(enable);
        if (!ok)
        {
            _log?.Warn("app", "Failed to change autostart setting.");
        }
        else
        {
            _log?.Info("app", enable ? "Autostart enabled." : "Autostart disabled.");
        }

        UpdateTrayTooltip();
        _mainWindow?.RefreshFromController();
        _flyoutController?.RefreshContent();
    }

    private string BuildTrayTooltip()
    {
        var snap = _controller?.Snapshot;
        if (snap is null) return "AudioRoute";
        var output = DeviceDisplay.ShortName(snap.DefaultPlaybackName);
        var mic = DeviceDisplay.ShortName(snap.DefaultMicName);
        var routed = snap.Apps.Count(a => a.HasRoute);
        return routed > 0
            ? $"AudioRoute — 输出：{output} · 麦克风：{mic} · {routed} 路路由"
            : $"AudioRoute — 输出：{output} · 麦克风：{mic}";
    }

    private void UpdateTrayTooltip()
    {
        _trayIcon?.SetTooltip(BuildTrayTooltip());
    }

    private void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
            _log?.Info("app", "Exit requested.");
            _mainWindow?.SavePlacement();
        }
        catch
        {
            // ignore
        }

        try { _startupUpdateCts?.Cancel(); } catch { }
        try { _trayIcon?.Dispose(); } catch { }
        _trayIcon = null;
        try { _flyoutController?.Dispose(); } catch { }
        _flyoutController = null;
        try
        {
            _controller?.Dispose();
        }
        catch (Exception ex)
        {
            try { _log?.Error("Controller dispose failed: " + ex.Message); } catch { }
        }

        _controller = null;
        try { _singleInstance?.Dispose(); } catch { }
        _singleInstance = null;

        if (_mainWindow is not null)
        {
            _mainWindow.AllowClose = true;
            try { _mainWindow.Close(); } catch { }
        }

        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_exiting)
        {
            _exiting = true;
            try { _startupUpdateCts?.Cancel(); } catch { }
            try { _trayIcon?.Dispose(); } catch { }
            try { _flyoutController?.Dispose(); } catch { }
            try { _controller?.Dispose(); } catch { }
            try { _singleInstance?.Dispose(); } catch { }
        }

        base.OnExit(e);
    }
}
