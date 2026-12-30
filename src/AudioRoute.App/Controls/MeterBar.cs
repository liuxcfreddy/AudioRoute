using System.Windows;
using System.Windows.Media;

namespace AudioRoute.App.Controls;

public sealed class MeterBar : FrameworkElement
{
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(MeterBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PeakBrushProperty = DependencyProperty.Register(
        nameof(PeakBrush), typeof(Brush), typeof(MeterBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly LinearGradientBrush LevelBrush = Freeze(new LinearGradientBrush
    {
        StartPoint = new Point(0, 0.5),
        EndPoint = new Point(1, 0.5),
        GradientStops = new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(255, 74, 222, 128), 0.0),
            new GradientStop(Color.FromArgb(255, 163, 230, 53), 0.45),
            new GradientStop(Color.FromArgb(255, 251, 191, 36), 0.72),
            new GradientStop(Color.FromArgb(255, 248, 113, 113), 1.0)
        }
    });

    private double _peak;
    private bool _active;

    public MeterBar()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        SetResourceReference(TrackBrushProperty, "AR.MeterTrack");
        SetResourceReference(PeakBrushProperty, "AR.MeterPeak");
    }

    public Brush? TrackBrush
    {
        get => (Brush?)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush? PeakBrush
    {
        get => (Brush?)GetValue(PeakBrushProperty);
        set => SetValue(PeakBrushProperty, value);
    }

    public void SetMeter(double peak, bool active)
    {
        peak = Math.Clamp(peak, 0.0, 1.0);
        if (Math.Abs(peak - _peak) < 0.0005 && active == _active) return;
        _peak = peak;
        _active = active;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var r = h / 2.0;
        drawingContext.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, w, h), r, r);

        if (!_active || _peak <= 0.0008) return;

        var level = Math.Pow(Math.Clamp(_peak * 1.8, 0.0, 1.0), 0.62);
        var fillW = Math.Max(h, w * level);
        drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, fillW, h)));
        drawingContext.DrawRoundedRectangle(LevelBrush, null, new Rect(0, 0, w, h), r, r);

        // Peak marker
        var peakX = Math.Clamp(w * Math.Pow(Math.Clamp(_peak * 1.8, 0.0, 1.0), 0.62), 1, w - 1);
        drawingContext.DrawRoundedRectangle(PeakBrush, null, new Rect(peakX - 1, 0, 2, h), 1, 1);
        drawingContext.Pop();
    }

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
