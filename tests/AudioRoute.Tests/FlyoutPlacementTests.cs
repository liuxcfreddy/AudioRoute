using AudioRoute.App.Interop;
using AudioRoute.App.Shell;
using Xunit;

namespace AudioRoute.Tests;

public sealed class FlyoutPlacementTests
{
    [Fact]
    public void Primary96Dpi_AnchorsCardToBottomRightInsideWorkArea()
    {
        var work = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1032 };
        var scale = FlyoutPlacement.DpiScale(96);

        var left = FlyoutPlacement.ComputeLeftPx(work, scale);
        var top = FlyoutPlacement.ComputeTopPx(work, scale, heightPx: 404);

        Assert.Equal(1494, left);
        Assert.Equal(630, top);
    }

    [Fact]
    public void Secondary192Dpi_UsesTargetMonitorScaleAndWorkArea()
    {
        var work = new NativeMethods.RECT { Left = 1920, Top = -410, Right = 5120, Bottom = 1494 };
        var scale = FlyoutPlacement.DpiScale(192);

        var left = FlyoutPlacement.ComputeLeftPx(work, scale);
        var top = FlyoutPlacement.ComputeTopPx(work, scale, heightPx: 809);

        Assert.Equal(4268, left);
        Assert.Equal(689, top);
    }

    [Fact]
    public void ReusedWindow_FromHigherDpiMonitor_ClampsInsideTargetWorkArea()
    {
        var work = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1032 };
        var targetLeft = 1494;
        var targetTop = FlyoutPlacement.ComputeTopPx(work, 1.0, heightPx: 809);

        var safeLeft = FlyoutPlacement.ClampInsideStart(targetLeft, work.Left, work.Right, sizePx: 856);
        var safeTop = FlyoutPlacement.ClampInsideStart(targetTop, work.Top, work.Bottom, sizePx: 809);

        Assert.Equal(1064, safeLeft);
        Assert.Equal(223, safeTop);
    }

    [Fact]
    public void BottomAnchored_TabHeightChanges_KeepBottomEdgeAndRestoreTop()
    {
        var work = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1032 };
        var scale = FlyoutPlacement.DpiScale(96);

        Assert.Equal(560, FlyoutPlacement.ComputeTopPx(work, scale, heightPx: 474));
        Assert.Equal(623, FlyoutPlacement.ComputeTopPx(work, scale, heightPx: 411));
        Assert.Equal(560, FlyoutPlacement.ComputeTopPx(work, scale, heightPx: 474));
    }

    [Fact]
    public void ClampInsideStart_ToleratesOversizedWindow()
    {
        var work = new NativeMethods.RECT { Left = -1920, Top = -300, Right = 0, Bottom = 700 };
        Assert.Equal(-1920, FlyoutPlacement.ClampInsideStart(-100, work.Left, work.Right, sizePx: 2400));
        Assert.Equal(-300, FlyoutPlacement.ClampInsideStart(200, work.Top, work.Bottom, sizePx: 1200));
    }
}
