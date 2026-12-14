using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using CodeLooper.Looper;

namespace CodeLooper.App.Controls;

/// <summary>Circular loop display: waveform around the ring, progress arc and play head.</summary>
public sealed class LoopRing : FrameworkElement
{
    private const int Bins = 240;
    private readonly float[] _env = new float[Bins];
    private int _envVersion = int.MinValue;
    private int _envLength = -1;
    private bool _envReverse;
    private long _envTicks;
    private StreamGeometry? _waveGeometry;
    private static readonly Brush RingBg = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x23, 0x23, 0x23)));
    private static readonly Pen RingPen = Freeze(new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x30, 0x30, 0x30)), 1));
    private static readonly Pen SelectedPen = Freeze(new Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD4, 0xAF, 0x5A)), 2));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(LoopTrack), typeof(LoopRing), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(LoopRing), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(Brush), typeof(LoopRing), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
        nameof(IsSelected), typeof(bool), typeof(LoopRing), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PulseProperty = DependencyProperty.Register(
        nameof(Pulse), typeof(double), typeof(LoopRing), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public LoopTrack? Track { get => (LoopTrack?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Brush Color { get => (Brush)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool IsSelected { get => (bool)GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }

    /// <summary>0..1 activity pulse (recording without a known length yet).</summary>
    public double Pulse { get => (double)GetValue(PulseProperty); set => SetValue(PulseProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        double s = Math.Min(double.IsInfinity(availableSize.Width) ? 180 : availableSize.Width,
                            double.IsInfinity(availableSize.Height) ? 180 : availableSize.Height);
        return new Size(s, s);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size < 20) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double outer = size / 2 - 3;
        double inner = outer * 0.58;
        double mid = (outer + inner) / 2;
        double amp = (outer - inner) / 2 - 2;

        dc.DrawEllipse(RingBg, IsSelected && (Track?.Length ?? 0) == 0 ? SelectedPen : RingPen, c, outer, outer);
        dc.DrawEllipse(Brushes.Transparent, RingPen, c, inner, inner);

        var track = Track;
        var color = Color;
        if (track is not null && track.Length > 0)
        {
            UpdateEnvelope(track, mid, amp);
            if (_waveGeometry is not null)
            {
                var wavePen = new Pen(color, Math.Max(1.0, 2 * Math.PI * mid / Bins * 0.55)) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
                wavePen.Freeze();
                dc.PushTransform(new TranslateTransform(c.X, c.Y));
                dc.PushOpacity(0.6);
                dc.DrawGeometry(null, wavePen, _waveGeometry);
                dc.Pop();
                dc.Pop();
            }

            double p = Math.Clamp(Progress, 0, 1);
            if (p > 0.0005)
            {
                var arcPen = new Pen(color, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                arcPen.Freeze();
                dc.DrawGeometry(null, arcPen, Arc(c, outer - 2, 0, p));
            }
            double a = p * 2 * Math.PI - Math.PI / 2;
            var head1 = new Point(c.X + Math.Cos(a) * (inner - 2), c.Y + Math.Sin(a) * (inner - 2));
            var head2 = new Point(c.X + Math.Cos(a) * (outer + 1), c.Y + Math.Sin(a) * (outer + 1));
            var headPen = new Pen(Brushes.White, 2);
            headPen.Freeze();
            dc.DrawLine(headPen, head1, head2);
        }
        else
        {
            if (Pulse > 0)
            {
                var pulsePen = new Pen(color, 3 + 3 * Pulse);
                pulsePen.Freeze();
                dc.PushOpacity(0.35 + 0.6 * Pulse);
                dc.DrawEllipse(null, pulsePen, c, mid, mid);
                dc.Pop();
            }
            // A take with a set length: how much of it is recorded.
            double p = Math.Clamp(Progress, 0, 1);
            if (p > 0.0005)
            {
                var arcPen = new Pen(color, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                arcPen.Freeze();
                dc.DrawGeometry(null, arcPen, Arc(c, outer - 2, 0, p));
            }
        }
    }

    private void UpdateEnvelope(LoopTrack track, double ringRadius, double amplitude)
    {
        int version = track.Version;
        int len = track.Length;
        bool live = track.State is TrackState.Overdubbing or TrackState.Recording || track.IsFinishing;
        long now = Stopwatch.GetTimestamp();
        bool stale = version != _envVersion || len != _envLength || track.Reverse != _envReverse
                     || (live && now - _envTicks > Stopwatch.Frequency / 6);
        if (!stale && _waveGeometry is not null) return;

        _envVersion = version;
        _envLength = len;
        _envReverse = track.Reverse;
        _envTicks = now;

        var samples = track.Samples;
        if (samples.Length == 0) { _waveGeometry = null; return; }
        int n = samples.Length;
        int step = Math.Max(1, n / Bins / 64); // sample at most ~64 points per bin
        for (int b = 0; b < Bins; b++)
        {
            int from = (int)((long)b * n / Bins);
            int to = (int)((long)(b + 1) * n / Bins);
            float peak = 0;
            for (int i = from; i < to; i += step)
            {
                float v = Math.Abs(samples[i]);
                if (v > peak) peak = v;
            }
            _env[track.Reverse ? Bins - 1 - b : b] = (float)Math.Sqrt(Math.Min(1f, peak));
        }

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            for (int b = 0; b < Bins; b++)
            {
                double a = (b + 0.5) / Bins * 2 * Math.PI - Math.PI / 2;
                double e = Math.Max(0.04, _env[b]) * amplitude;
                double cos = Math.Cos(a), sin = Math.Sin(a);
                ctx.BeginFigure(new Point(cos * (ringRadius - e), sin * (ringRadius - e)), false, false);
                ctx.LineTo(new Point(cos * (ringRadius + e), sin * (ringRadius + e)), true, false);
            }
        }
        g.Freeze();
        _waveGeometry = g;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _envVersion = int.MinValue; // rebuild geometry for the new size
    }

    private static Geometry Arc(Point c, double r, double from, double to)
    {
        if (to - from >= 0.9999) return new EllipseGeometry(c, r, r);
        double a0 = from * 2 * Math.PI - Math.PI / 2, a1 = to * 2 * Math.PI - Math.PI / 2;
        var p0 = new Point(c.X + Math.Cos(a0) * r, c.Y + Math.Sin(a0) * r);
        var p1 = new Point(c.X + Math.Cos(a1) * r, c.Y + Math.Sin(a1) * r);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(p0, false, false);
            ctx.ArcTo(p1, new Size(r, r), 0, to - from > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }
}

/// <summary>Horizontal peak meter with a dB scale (-60..0 dBFS) and a clip zone.</summary>
public sealed class LevelMeter : FrameworkElement
{
    private static readonly Brush Back = Frozen(new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26)));
    private static readonly Brush Low = Frozen(new SolidColorBrush(Color.FromRgb(0x43, 0xA0, 0x47)));
    private static readonly Brush Mid = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x00)));
    private static readonly Brush High = Frozen(new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Linear peak 0..1+.</summary>
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRoundedRectangle(Back, null, new Rect(0, 0, w, h), 2, 2);
        double db = 20 * Math.Log10(Math.Max(1e-6, Level));
        double f = Math.Clamp((db + 60) / 60, 0, 1);
        if (f <= 0) return;
        double x18 = w * (42.0 / 60), x6 = w * (54.0 / 60);
        double fill = w * f;
        dc.DrawRectangle(Low, null, new Rect(0, 0, Math.Min(fill, x18), h));
        if (fill > x18) dc.DrawRectangle(Mid, null, new Rect(x18, 0, Math.Min(fill, x6) - x18, h));
        if (fill > x6) dc.DrawRectangle(High, null, new Rect(x6, 0, fill - x6, h));
    }

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }
}
