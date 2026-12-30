using AudioRoute.App.Interop;

namespace AudioRoute.App.Shell;

/// <summary>Pure physical-pixel anchor math for the tray flyout on mixed-DPI desktops.</summary>
internal static class FlyoutPlacement
{
    public const double WorkAreaMargin = 12;

    public static double DpiScale(uint dpi) => (dpi > 0 ? dpi : 96u) / 96.0;

    public static int ComputeLeftPx(NativeMethods.RECT workAreaPx, double scaleX)
        => (int)Math.Round(Math.Max(
            workAreaPx.Left - FlyoutWindow.ShadowMargin * scaleX,
            workAreaPx.Right - (WorkAreaMargin + FlyoutWindow.CardWidth + FlyoutWindow.ShadowMargin) * scaleX));

    public static int ComputeTopPx(NativeMethods.RECT workAreaPx, double scaleY, int heightPx)
        => (int)Math.Round(Math.Max(
            workAreaPx.Top,
            workAreaPx.Bottom + (FlyoutWindow.ShadowMargin - WorkAreaMargin) * scaleY - heightPx));

    public static int ClampInsideStart(int targetPx, int workStartPx, int workEndPx, int sizePx)
        => Math.Clamp(targetPx, workStartPx, Math.Max(workStartPx, workEndPx - sizePx));
}
