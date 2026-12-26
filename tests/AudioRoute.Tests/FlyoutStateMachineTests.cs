using AudioRoute.App.Shell;
using Xunit;

namespace AudioRoute.Tests;

public class FlyoutStateMachineTests
{
    [Fact]
    public void FullLifecycle_TrayClickShow_Complete_Blur_Hide()
    {
        var m = new FlyoutStateMachine();
        Assert.Equal(FlyoutState.Hidden, m.State);

        var a = m.TrayClick();
        Assert.Equal(FlyoutAction.Show, a);
        Assert.Equal(FlyoutState.Showing, m.State);

        Assert.Equal(FlyoutAction.CompleteShow, m.ShowingCompleted());
        Assert.Equal(FlyoutState.Visible, m.State);

        Assert.Equal(FlyoutAction.ScheduleHide, m.Deactivated());
        Assert.Equal(FlyoutState.PendingHide, m.State);

        Assert.Equal(FlyoutAction.CancelScheduledHide, m.Activated());
        Assert.Equal(FlyoutState.Visible, m.State);

        Assert.Equal(FlyoutAction.ScheduleHide, m.Deactivated());
        Assert.Equal(FlyoutAction.Hide, m.HideDelayElapsed(windowStillActive: false));
        Assert.Equal(FlyoutState.Hiding, m.State);

        Assert.Equal(FlyoutAction.CompleteHide, m.HideCompleted());
        Assert.Equal(FlyoutState.Hidden, m.State);
    }

    [Fact]
    public void TrayClick_WhenVisible_HidesImmediately_WithoutWaitingForDeactivation()
    {
        var m = new FlyoutStateMachine();
        m.TrayClick();
        m.ShowingCompleted();

        Assert.Equal(FlyoutAction.HideNow, m.TrayClick());
        Assert.Equal(FlyoutState.Hiding, m.State);
    }

    [Fact]
    public void TrayClick_RapidToggles_AreStable()
    {
        var m = new FlyoutStateMachine();
        for (var i = 0; i < 10; i++)
        {
            var expected = i % 2 == 0 ? FlyoutState.Showing : FlyoutState.Hiding;
            m.TrayClick();
            Assert.Equal(expected, m.State);
        }
    }

    [Fact]
    public void TrayClick_WhileHidingAnimation_RestartsShow()
    {
        var m = new FlyoutStateMachine();
        m.TrayClick();
        m.ShowingCompleted();
        m.TrayClick(); // start hide
        Assert.Equal(FlyoutState.Hiding, m.State);

        Assert.Equal(FlyoutAction.Show, m.TrayClick());
        Assert.Equal(FlyoutState.Showing, m.State);
        Assert.Equal(FlyoutState.Visible, CompleteShow(m));
    }

    [Fact]
    public void Deactivated_WhileOverlayOpen_IsIgnored()
    {
        var m = new FlyoutStateMachine();
        Show(m);
        m.SetOverlay(true);

        Assert.Equal(FlyoutAction.None, m.Deactivated());
        Assert.Equal(FlyoutState.Visible, m.State);
    }

    [Fact]
    public void OverlayOpening_DuringPendingHide_CancelsHide()
    {
        var m = new FlyoutStateMachine();
        Show(m);
        Assert.Equal(FlyoutAction.ScheduleHide, m.Deactivated());
        Assert.Equal(FlyoutState.PendingHide, m.State);

        Assert.Equal(FlyoutAction.CancelScheduledHide, m.SetOverlay(true));
        Assert.Equal(FlyoutState.Visible, m.State);
        Assert.Equal(FlyoutAction.None, m.HideDelayElapsed(windowStillActive: false));
    }

    [Fact]
    public void HideDelay_WhenWindowBecameActiveAgain_CancelsHide()
    {
        var m = new FlyoutStateMachine();
        Show(m);
        m.Deactivated();

        Assert.Equal(FlyoutAction.CancelScheduledHide, m.HideDelayElapsed(windowStillActive: true));
        Assert.Equal(FlyoutState.Visible, m.State);
    }

    [Fact]
    public void Deactivated_DuringShowAnimation_StillSchedulesHide()
    {
        var m = new FlyoutStateMachine();
        m.TrayClick();
        Assert.Equal(FlyoutState.Showing, m.State);

        Assert.Equal(FlyoutAction.ScheduleHide, m.Deactivated());
        Assert.Equal(FlyoutState.PendingHide, m.State);
        Assert.Equal(FlyoutAction.Hide, m.HideDelayElapsed(windowStillActive: false));
        Assert.Equal(FlyoutState.Hiding, m.State);
    }

    [Fact]
    public void Escape_WithoutOverlay_HidesImmediately_WithOverlay_DoesNothing()
    {
        var m = new FlyoutStateMachine();
        Show(m);
        m.SetOverlay(true);
        Assert.Equal(FlyoutAction.None, m.Escape());
        Assert.Equal(FlyoutState.Visible, m.State);

        m.SetOverlay(false);
        Assert.Equal(FlyoutAction.HideNow, m.Escape());
        Assert.Equal(FlyoutState.Hiding, m.State);
    }

    [Fact]
    public void ForceHidden_ResetsEverything()
    {
        var m = new FlyoutStateMachine();
        Show(m);
        m.SetOverlay(true);
        m.ForceHidden();
        Assert.Equal(FlyoutState.Hidden, m.State);
        Assert.False(m.OverlayOpen);
        Assert.False(m.IsOnScreen);
    }

    private static void Show(FlyoutStateMachine m)
    {
        Assert.Equal(FlyoutAction.Show, m.Show());
        Assert.Equal(FlyoutAction.CompleteShow, m.ShowingCompleted());
    }

    private static FlyoutState CompleteShow(FlyoutStateMachine m)
    {
        Assert.Equal(FlyoutAction.CompleteShow, m.ShowingCompleted());
        return m.State;
    }
}
