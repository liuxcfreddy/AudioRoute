namespace AudioRoute.App.Shell;

public enum FlyoutState
{
    Hidden,
    Showing,
    Visible,
    PendingHide,
    Hiding
}

public enum FlyoutAction
{
    None,
    Show,
    HideNow,
    ScheduleHide,
    CancelScheduledHide,
    CompleteShow,
    Hide,
    CompleteHide
}

/// <summary>
/// Pure state machine for the tray flyout. UI timers and animations are driven by FlyoutController;
/// this class decides transitions so they can be unit-tested without a real window.
/// </summary>
public sealed class FlyoutStateMachine
{
    public FlyoutState State { get; private set; } = FlyoutState.Hidden;
    public bool OverlayOpen { get; private set; }

    public bool IsOnScreen => State != FlyoutState.Hidden;

    /// <summary>Request to show from tray/activation. Returns Show when the window should be shown.</summary>
    public FlyoutAction Show()
    {
        switch (State)
        {
            case FlyoutState.Hidden:
                State = FlyoutState.Showing;
                return FlyoutAction.Show;
            case FlyoutState.Hiding:
                State = FlyoutState.Showing;
                return FlyoutAction.Show;
            case FlyoutState.PendingHide:
                State = FlyoutState.Visible;
                return FlyoutAction.CancelScheduledHide;
            default:
                return FlyoutAction.None;
        }
    }

    /// <summary>Tray left-click: toggle visibility.</summary>
    public FlyoutAction TrayClick()
    {
        switch (State)
        {
            case FlyoutState.Hidden:
                State = FlyoutState.Showing;
                return FlyoutAction.Show;
            case FlyoutState.Hiding:
                // Clicking during the hide animation re-opens it.
                State = FlyoutState.Showing;
                return FlyoutAction.Show;
            case FlyoutState.PendingHide:
                State = FlyoutState.Hiding;
                return FlyoutAction.HideNow;
            case FlyoutState.Visible:
            case FlyoutState.Showing:
                State = FlyoutState.Hiding;
                return FlyoutAction.HideNow;
            default:
                return FlyoutAction.None;
        }
    }

    /// <summary>Window lost focus (or Esc pressed with no overlay). Schedules a delayed hide.</summary>
    public FlyoutAction Deactivated()
    {
        if (OverlayOpen) return FlyoutAction.None;
        if (State is FlyoutState.Visible or FlyoutState.Showing)
        {
            State = FlyoutState.PendingHide;
            return FlyoutAction.ScheduleHide;
        }

        return FlyoutAction.None;
    }

    public FlyoutAction ShowingCompleted()
    {
        if (State != FlyoutState.Showing) return FlyoutAction.None;
        State = FlyoutState.Visible;
        return FlyoutAction.CompleteShow;
    }

    /// <summary>Hide timer fired after the blur delay. Returns Hide when actually still unfocused/no overlay.</summary>
    public FlyoutAction HideDelayElapsed(bool windowStillActive)
    {
        if (State != FlyoutState.PendingHide) return FlyoutAction.None;
        if (OverlayOpen || windowStillActive)
        {
            State = FlyoutState.Visible;
            return FlyoutAction.CancelScheduledHide;
        }

        State = FlyoutState.Hiding;
        return FlyoutAction.Hide;
    }

    public FlyoutAction HideCompleted()
    {
        if (State != FlyoutState.Hiding) return FlyoutAction.None;
        State = FlyoutState.Hidden;
        return FlyoutAction.CompleteHide;
    }

    /// <summary>Esc without overlay: hide immediately.</summary>
    public FlyoutAction Escape()
    {
        if (OverlayOpen) return FlyoutAction.None;
        if (State is FlyoutState.Visible or FlyoutState.PendingHide or FlyoutState.Showing)
        {
            State = FlyoutState.Hiding;
            return FlyoutAction.HideNow;
        }

        return FlyoutAction.None;
    }

    public FlyoutAction SetOverlay(bool open)
    {
        OverlayOpen = open;
        if (open && State == FlyoutState.PendingHide)
        {
            State = FlyoutState.Visible;
            return FlyoutAction.CancelScheduledHide;
        }

        return FlyoutAction.None;
    }

    /// <summary>Window was activated while a hide was scheduled.</summary>
    public FlyoutAction Activated()
    {
        if (State == FlyoutState.PendingHide)
        {
            State = FlyoutState.Visible;
            return FlyoutAction.CancelScheduledHide;
        }

        return FlyoutAction.None;
    }

    /// <summary>Force reset when switching desktop / locking / display removed.</summary>
    public void ForceHidden()
    {
        State = FlyoutState.Hidden;
        OverlayOpen = false;
    }
}
