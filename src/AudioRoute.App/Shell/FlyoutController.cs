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
    private const double WorkAreaMargin = 12;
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
    private double _leftDip;
    private double _bottomAnchorDip;
    private double _topLimitDip;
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
        _window.Left = _leftDip;
        _window.Top = _topLimitDip;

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
        _log.Info("flyout", $"shown ({reason}) left={_window.Left:0} top={_window.Top:0} width={_window.ActualWidth:0} height={_window.ActualHeight:0}");
    }

    private void ComputeGeometry(Point anchorPx)
    {
        var point = new NativeMethods.POINT((int)Math.Round(anchorPx.X), (int)Math.Round(anchorPx.Y));
        if (!NativeMethods.TryGetMonitorWorkArea(point, out var workPx, out var dpiX, out var dpiY))
        {
            // Fallback: primary work area in DIPs.
            var wa = SystemParameters.WorkArea;
            _leftDip = wa.Right - WorkAreaMargin - FlyoutWindow.CardWidth - FlyoutWindow.ShadowMargin;
            _bottomAnchorDip = wa.Bottom - WorkAreaMargin + FlyoutWindow.ShadowMargin;
            _topLimitDip = wa.Top;
            return;
        }

        var sx = 96.0 / Math.Max(1, dpiX);
        var sy = 96.0 / Math.Max(1, dpiY);
        var workLeft = workPx.Left * sx;
        var workRight = workPx.Right * sx;
        var workTop = workPx.Top * sy;
        var workBottom = workPx.Bottom * sy;

        _leftDip = Math.Max(workLeft - FlyoutWindow.ShadowMargin, workRight - WorkAreaMargin - FlyoutWindow.CardWidth - FlyoutWindow.ShadowMargin);
        _bottomAnchorDip = workBottom - WorkAreaMargin + FlyoutWindow.ShadowMargin;
        _topLimitDip = workTop;
    }

    private void KeepAnchored(bool force = false)
    {
        if (_disposed || !_window.IsVisible) return;
        if (!force && _state.State == FlyoutState.Hiding) return;
        var top = Math.Max(_topLimitDip, _bottomAnchorDip - _window.ActualHeight);
        if (Math.Abs(_window.Left - _leftDip) > 0.3) _window.Left = _leftDip;
        if (Math.Abs(_window.Top - top) > 0.3) _window.Top = top;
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
