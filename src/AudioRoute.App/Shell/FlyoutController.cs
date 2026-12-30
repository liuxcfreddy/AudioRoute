using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using AudioRoute.App.Core;
using AudioRoute.App.Diagnostics;
using AudioRoute.App.Interop;

namespace AudioRoute.App.Shell;

/// <summary>Owns the flyout window, timers, animations and anchoring to the work-area bottom-right corner.</summary>
public sealed class FlyoutController : IDisposable
{
    private readonly AudioRouteController _controller;
    private readonly AppLog _log;
    private readonly FlyoutWindow _window;
    private readonly FlyoutStateMachine _state = new();
    private readonly bool _testDisableAutoHide = string.Equals(
        Environment.GetEnvironmentVariable("AUDIOROUTE_TEST_DISABLE_AUTOHIDE"), "1", StringComparison.Ordinal);

    private readonly DispatcherTimer _showTimer;
    private readonly DispatcherTimer _hideTimer;
    private readonly DispatcherTimer _deactivateTimer;

    private DateTime _shownAtUtc;
    private DateTime _lastAutoHideAtUtc;
    private string? _lastHideReason;
    private NativeMethods.RECT _workAreaPx;
    private uint _targetDpiX = 96;
    private uint _targetDpiY = 96;
    private double _dpiScaleX = 1.0;
    private double _dpiScaleY = 1.0;
    private bool _disposed;

    public FlyoutController(AudioRouteController controller, AppLog log)
    {
        _controller = controller;
        _log = log;
        _window = new FlyoutWindow(controller);
        _window.Deactivated += (_, _) => OnWindowDeactivated();
        _window.Activated += (_, _) => OnWindowActivated();
        _window.OverlayChanged += OnOverlayChanged;
        _window.EscapeRequested += OnEscapeRequested;
        _window.SizeChanged += (_, _) => KeepAnchored();
        _window.DpiChanged += (_, _) => KeepAnchoredAfterDpiChange();
        _window.OpenConsoleRequested += () => OpenConsoleRequested?.Invoke();
        _window.OpenSettingsRequested += () => OpenSettingsRequested?.Invoke();

        _showTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(160) };
        _showTimer.Tick += OnShowTimerTick;
        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(120) };
        _hideTimer.Tick += OnHideTimerTick;
        _deactivateTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(120) };
        _deactivateTimer.Tick += OnDeactivateTimerTick;
    }

    public event Action? OpenConsoleRequested;
    public event Action? OpenSettingsRequested;

    public FlyoutState State => _state.State;
    public bool IsOnScreen => _state.IsOnScreen;
    public FlyoutWindow Window => _window;

    /// <summary>Tray left-click. The point is the cursor position in physical screen pixels.</summary>
    public void ToggleFromTray(NativeMethods.POINT screenPoint)
    {
        if (_disposed) return;

        // Avoid the classic race where a blur-triggered hide finishes right before the tray click arrives
        // and immediately reopens the panel.
        if (_state.State == FlyoutState.Hiding
            && _lastHideReason == "deactivated"
            && (DateTime.UtcNow - _lastAutoHideAtUtc).TotalMilliseconds < 320)
        {
            _log.Debug("flyout", "ignored tray click during auto-hide animation");
            return;
        }

        var action = _state.TrayClick();
        _log.Debug("flyout", $"tray click -> state={_state.State} action={action}");
        switch (action)
        {
            case FlyoutAction.Show:
                ShowCore(new Point(screenPoint.X, screenPoint.Y), "tray");
                break;
            case FlyoutAction.HideNow:
                StartHideNow("tray");
                break;
        }
    }

    /// <summary>Show from another instance / command; no-op if already visible.</summary>
    public void ShowFromExternal(NativeMethods.POINT? screenPoint = null)
    {
        if (_disposed) return;
        var pt = screenPoint ?? GetCursorPoint();
        var action = _state.Show();
        switch (action)
        {
            case FlyoutAction.Show:
                ShowCore(new Point(pt.X, pt.Y), "external");
                break;
            case FlyoutAction.CancelScheduledHide:
                _deactivateTimer.Stop();
                break;
        }
    }

    public void HideFromExternal(string reason)
    {
        if (_disposed) return;
        var action = _state.Escape();
        if (action == FlyoutAction.HideNow) StartHideNow(reason);
    }

    public void RefreshContent()
    {
        if (_window.IsVisible) _window.RefreshFromController();
    }

    private void ShowCore(Point anchorPx, string reason)
    {
        _showTimer.Stop();
        _hideTimer.Stop();
        _deactivateTimer.Stop();
        _lastHideReason = null;

        ComputeGeometry(anchorPx);
        _window.PrepareShowVisuals();

        if (!_window.IsVisible)
        {
            _window.Show();
        }
        else
        {
            _window.Activate();
        }

        _window.UpdateLayout();
        KeepAnchored(force: true);

        var hwnd = new WindowInteropHelper(_window).Handle;
        try
        {
            _window.Activate();
            NativeMethods.SetForegroundWindow(hwnd);
        }
        catch
        {
            // foreground lock may reject; Topmost still shows the window.
        }

        _window.PlayShowAnimation();
        _shownAtUtc = DateTime.UtcNow;
        _window.RefreshFromController();
        _showTimer.Start();
        if (NativeMethods.GetWindowRect(hwnd, out var rect))
        {
            _log.Info("flyout", $"shown ({reason}) left={rect.Left} top={rect.Top} width={rect.Right - rect.Left} height={rect.Bottom - rect.Top} dpi={NativeMethods.GetDpiForWindow(hwnd)}");
        }
        else
        {
            _log.Info("flyout", $"shown ({reason}) left={_window.Left:0} top={_window.Top:0} width={_window.ActualWidth:0} height={_window.ActualHeight:0}");
        }
    }

    private void ComputeGeometry(Point anchorPx)
    {
        var point = new NativeMethods.POINT((int)Math.Round(anchorPx.X), (int)Math.Round(anchorPx.Y));
        if (!NativeMethods.TryGetMonitorWorkArea(point, out var workPx, out var dpiX, out var dpiY))
        {
            // Fallback: primary work area in DIPs, treated as 96-DPI pixels.
            var wa = SystemParameters.WorkArea;
            workPx = new NativeMethods.RECT
            {
                Left = (int)Math.Round(wa.Left),
                Top = (int)Math.Round(wa.Top),
                Right = (int)Math.Round(wa.Right),
                Bottom = (int)Math.Round(wa.Bottom)
            };
            dpiX = 96;
            dpiY = 96;
        }

        _workAreaPx = workPx;
        _targetDpiX = dpiX > 0 ? dpiX : 96u;
        _targetDpiY = dpiY > 0 ? dpiY : 96u;
        _dpiScaleX = FlyoutPlacement.DpiScale(_targetDpiX);
        _dpiScaleY = FlyoutPlacement.DpiScale(_targetDpiY);
    }

    private void KeepAnchoredAfterDpiChange()
    {
        if (_disposed) return;
        // WPF applies the new per-monitor DPI and resizes the window after WM_DPICHANGED;
        // re-anchor once that layout pass has completed.
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => KeepAnchored(force: true)));
    }

    private void KeepAnchored(bool force = false)
    {
        if (_disposed || !_window.IsVisible) return;
        if (!force && _state.State == FlyoutState.Hiding) return;
        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!NativeMethods.GetWindowRect(hwnd, out var rect)) return;

        // Window.Left/Top are DIPs converted with the window's current DPI, which can be
        // the wrong monitor's DPI before the window moves on mixed-DPI desktops.
        // Position in physical pixels with Win32 so the flyout always lands on the
        // monitor that owns the tray click and stays inside that monitor's work area.
        var currentDpi = NativeMethods.GetDpiForWindow(hwnd);
        var dpiMatches = currentDpi == 0
            || Math.Abs((int)currentDpi - (int)_targetDpiX) <= 1;
        var widthPx = rect.Right - rect.Left;
        var rectHeightPx = rect.Bottom - rect.Top;
        var leftPx = FlyoutPlacement.ComputeLeftPx(_workAreaPx, _dpiScaleX);

        if (!dpiMatches)
        {
            // The window still carries the previous monitor's DPI. Move it first so it
            // lies inside the target work area without resizing it (resizing here would
            // make WPF relayout at the old DPI and can leave the window straddling two
            // monitors). Windows then sends WM_DPICHANGED; WPF resizes the window and
            // the queued DpiChanged callback anchors it to the final corner.
            var oldHeightPx = rectHeightPx > 0 ? rectHeightPx : (int)Math.Ceiling(_window.ActualHeight * _dpiScaleY);
            if (oldHeightPx <= 0) return;
            var safeLeft = FlyoutPlacement.ClampInsideStart(leftPx, _workAreaPx.Left, _workAreaPx.Right, widthPx);
            var safeTop = FlyoutPlacement.ClampInsideStart(
                FlyoutPlacement.ComputeTopPx(_workAreaPx, _dpiScaleY, oldHeightPx),
                _workAreaPx.Top, _workAreaPx.Bottom, oldHeightPx);
            if (rect.Left == safeLeft && rect.Top == safeTop) return;
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, safeLeft, safeTop, 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            return;
        }

        // SizeChanged fires before the HWND receives its new physical size, so use the
        // freshly laid-out ActualHeight for bottom anchoring instead of the stale GetWindowRect.
        var heightPx = (int)Math.Round(_window.ActualHeight * _dpiScaleY);
        if (heightPx <= 0) heightPx = rectHeightPx;
        if (heightPx <= 0) return;
        var topPx = FlyoutPlacement.ComputeTopPx(_workAreaPx, _dpiScaleY, heightPx);

        if (rect.Left == leftPx && rect.Top == topPx) return;
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, leftPx, topPx, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    private void OnShowTimerTick(object? sender, EventArgs e)
    {
        _showTimer.Stop();
        _state.ShowingCompleted();
        // If the window already lost focus during the show animation, the pending-hide timer is already running.
    }

    private void OnWindowDeactivated()
    {
        if (_disposed) return;
        if (_testDisableAutoHide) return; // UI automation hook; never set during normal use.
        var action = _state.Deactivated();
        _log.Debug("flyout", $"deactivated -> state={_state.State} action={action}");
        if (action == FlyoutAction.ScheduleHide)
        {
            _deactivateTimer.Stop();
            _deactivateTimer.Interval = TimeSpan.FromMilliseconds(120);
            _deactivateTimer.Start();
        }
    }

    private void OnWindowActivated()
    {
        if (_disposed) return;
        if (_state.Activated() == FlyoutAction.CancelScheduledHide)
        {
            _deactivateTimer.Stop();
            _log.Debug("flyout", "reactivated -> pending hide cancelled");
        }
    }

    private void OnDeactivateTimerTick(object? sender, EventArgs e)
    {
        _deactivateTimer.Stop();
        var stillActive = _window.IsActive;
        var action = _state.HideDelayElapsed(stillActive);
        _log.Debug("flyout", $"deactivate timer -> active={stillActive} state={_state.State} action={action}");
        if (action == FlyoutAction.Hide)
        {
            StartHideNow("deactivated");
        }
    }

    private void OnOverlayChanged(bool open)
    {
        var action = _state.SetOverlay(open);
        if (action == FlyoutAction.CancelScheduledHide)
        {
            _deactivateTimer.Stop();
            _log.Debug("flyout", "overlay opened -> cancel scheduled hide");
        }
        else if (!open && _state.State == FlyoutState.Visible && !_window.IsActive)
        {
            // Closing the overlay while the window somehow is not active: schedule hide again.
            var deactivated = _state.Deactivated();
            if (deactivated == FlyoutAction.ScheduleHide)
            {
                _deactivateTimer.Stop();
                _deactivateTimer.Interval = TimeSpan.FromMilliseconds(120);
                _deactivateTimer.Start();
            }
        }
    }

    private void OnEscapeRequested()
    {
        var action = _state.Escape();
        if (action == FlyoutAction.HideNow) StartHideNow("escape");
    }

    private void StartHideNow(string reason)
    {
        _showTimer.Stop();
        _deactivateTimer.Stop();
        _hideTimer.Stop();
        _lastHideReason = reason;
        if (reason == "deactivated") _lastAutoHideAtUtc = DateTime.UtcNow;
        _window.PlayHideAnimation();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(120);
        _hideTimer.Start();
        _log.Debug("flyout", $"hide animation started ({reason})");
    }

    private void OnHideTimerTick(object? sender, EventArgs e)
    {
        _hideTimer.Stop();
        var reason = _lastHideReason ?? "unknown";
        _window.Hide();
        _window.ResetVisualState();
        _state.HideCompleted();
        _log.Info("flyout", $"hidden ({reason})");
    }

    private static NativeMethods.POINT GetCursorPoint()
    {
        return NativeMethods.GetCursorPos(out var pt) ? pt : new NativeMethods.POINT(0, 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _showTimer.Stop();
        _hideTimer.Stop();
        _deactivateTimer.Stop();
        try { _window.Close(); } catch { }
    }
}
