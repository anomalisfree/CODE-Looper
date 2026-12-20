using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CodeLooper.Looper;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Controls;

/// <summary>
/// Circular loop display: waveform around the ring, progress arc and play head. Moved one to one from the WPF
/// control (CodeLooper.App/Controls/LoopRing.cs): the drawing is the same.
/// </summary>
public sealed class LoopRing : Avalonia.Controls.Control
{
    private const int Bins = 240;
    private readonly float[] _env = new float[Bins];
    private int _envVersion = int.MinValue;
    private int _envLength = -1;
    private bool _envReverse;
    private long _envTicks;
    private StreamGeometry? _waveGeometry;
    private static readonly IBrush RingBg = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x23, 0x23, 0x23));
    private static readonly IPen RingPen = new ImmutablePen(new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x30, 0x30, 0x30)), 1);
    private static readonly IPen SelectedPen = new ImmutablePen(new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xD4, 0xAF, 0x5A)), 2);
    private static readonly IPen HeadPen = new ImmutablePen(Brushes.White, 2);

    public static readonly StyledProperty<LoopTrack?> TrackProperty = AvaloniaProperty.Register<LoopRing, LoopTrack?>(nameof(Track));
    public static readonly StyledProperty<double> ProgressProperty = AvaloniaProperty.Register<LoopRing, double>(nameof(Progress));
    public static readonly StyledProperty<IBrush> ColorProperty = AvaloniaProperty.Register<LoopRing, IBrush>(nameof(Color), Brushes.Gray);
    public static readonly StyledProperty<bool> IsSelectedProperty = AvaloniaProperty.Register<LoopRing, bool>(nameof(IsSelected));
    public static readonly StyledProperty<double> PulseProperty = AvaloniaProperty.Register<LoopRing, double>(nameof(Pulse));

    static LoopRing() => AffectsRender<LoopRing>(TrackProperty, ProgressProperty, ColorProperty, IsSelectedProperty, PulseProperty);

    public LoopTrack? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public IBrush Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }

    /// <summary>0..1 activity pulse (recording without a known length yet).</summary>
    public double Pulse { get => GetValue(PulseProperty); set => SetValue(PulseProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        double s = Math.Min(double.IsInfinity(availableSize.Width) ? 180 : availableSize.Width,
                            double.IsInfinity(availableSize.Height) ? 180 : availableSize.Height);
        return new Size(s, s);
    }

    public override void Render(DrawingContext dc)
    {
        double width = Bounds.Width, height = Bounds.Height;
        double size = Math.Min(width, height);
        if (size < 20) return;
        var c = new Point(width / 2, height / 2);
        double outer = size / 2 - 3;
        double inner = outer * 0.58;
        double mid = (outer + inner) / 2;
        double amp = (outer - inner) / 2 - 2;

        dc.DrawEllipse(RingBg, IsSelected && (Track?.Length ?? 0) == 0 ? SelectedPen : RingPen, c, outer, outer);
        dc.DrawEllipse(null, RingPen, c, inner, inner);

        var track = Track;
        var color = Color;
        if (track is not null && track.Length > 0)
        {
            UpdateEnvelope(track, mid, amp);
            if (_waveGeometry is not null)
            {
                var wavePen = new Pen(color, Math.Max(1.0, 2 * Math.PI * mid / Bins * 0.55), lineCap: PenLineCap.Flat);
                using (dc.PushTransform(Matrix.CreateTranslation(c.X, c.Y)))
                using (dc.PushOpacity(0.6))
                    dc.DrawGeometry(null, wavePen, _waveGeometry);
            }

            double p = Math.Clamp(Progress, 0, 1);
            if (p > 0.0005)
                dc.DrawGeometry(null, new Pen(color, 4, lineCap: PenLineCap.Round), Arc(c, outer - 2, 0, p));
            double a = p * 2 * Math.PI - Math.PI / 2;
            var head1 = new Point(c.X + Math.Cos(a) * (inner - 2), c.Y + Math.Sin(a) * (inner - 2));
            var head2 = new Point(c.X + Math.Cos(a) * (outer + 1), c.Y + Math.Sin(a) * (outer + 1));
            dc.DrawLine(HeadPen, head1, head2);
        }
        else
        {
            if (Pulse > 0)
            {
                using (dc.PushOpacity(0.35 + 0.6 * Pulse))
                    dc.DrawEllipse(null, new Pen(color, 3 + 3 * Pulse), c, mid, mid);
            }
            // A take with a set length: how much of it is recorded.
            double p = Math.Clamp(Progress, 0, 1);
            if (p > 0.0005)
                dc.DrawGeometry(null, new Pen(color, 4, lineCap: PenLineCap.Round), Arc(c, outer - 2, 0, p));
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
                ctx.BeginFigure(new Point(cos * (ringRadius - e), sin * (ringRadius - e)), false);
                ctx.LineTo(new Point(cos * (ringRadius + e), sin * (ringRadius + e)));
                ctx.EndFigure(false);
            }
        }
        _waveGeometry = g;
    }

    protected override void OnSizeChanged(Avalonia.Controls.SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _envVersion = int.MinValue; // rebuild geometry for the new size
    }

    private static Geometry Arc(Point c, double r, double from, double to)
    {
        if (to - from >= 0.9999) return new EllipseGeometry(new Rect(c.X - r, c.Y - r, 2 * r, 2 * r));
        double a0 = from * 2 * Math.PI - Math.PI / 2, a1 = to * 2 * Math.PI - Math.PI / 2;
        var p0 = new Point(c.X + Math.Cos(a0) * r, c.Y + Math.Sin(a0) * r);
        var p1 = new Point(c.X + Math.Cos(a1) * r, c.Y + Math.Sin(a1) * r);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(p0, false);
            ctx.ArcTo(p1, new Size(r, r), 0, to - from > 0.5, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        return g;
    }
}

/// <summary>Horizontal peak meter with a dB scale (-60..0 dBFS) and a clip zone.</summary>
public sealed class LevelMeter : Avalonia.Controls.Control
{
    private static readonly IBrush Back = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x26, 0x26, 0x26));
    private static readonly IBrush Low = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x43, 0xA0, 0x47));
    private static readonly IBrush Mid = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xFF, 0xB3, 0x00));
    private static readonly IBrush High = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xE5, 0x39, 0x35));

    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<LevelMeter, double>(nameof(Level));

    static LevelMeter() => AffectsRender<LevelMeter>(LevelProperty);

    /// <summary>Linear peak 0..1+.</summary>
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Back, null, new Rect(0, 0, w, h), 2, 2);
        double db = 20 * Math.Log10(Math.Max(1e-6, Level));
        double f = Math.Clamp((db + 60) / 60, 0, 1);
        if (f <= 0) return;
        double x18 = w * (42.0 / 60), x6 = w * (54.0 / 60);
        double fill = w * f;
        dc.DrawRectangle(Low, null, new Rect(0, 0, Math.Min(fill, x18), h));
        if (fill > x18) dc.DrawRectangle(Mid, null, new Rect(x18, 0, Math.Min(fill, x6) - x18, h));
        if (fill > x6) dc.DrawRectangle(High, null, new Rect(x6, 0, fill - x6, h));
    }
}

/// <summary>Row of beat LEDs; the downbeat is drawn in the accent color.</summary>
public sealed class BeatIndicator : Avalonia.Controls.Control
{
    private static readonly IBrush Off = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x2C, 0x2C, 0x2C));
    private static readonly IBrush On = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x43, 0xA0, 0x47));
    private static readonly IBrush Down = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xD4, 0xAF, 0x5A));

    public static readonly StyledProperty<int> BeatsProperty = AvaloniaProperty.Register<BeatIndicator, int>(nameof(Beats), 4);
    public static readonly StyledProperty<int> BeatProperty = AvaloniaProperty.Register<BeatIndicator, int>(nameof(Beat), -1);

    static BeatIndicator()
    {
        AffectsRender<BeatIndicator>(BeatsProperty, BeatProperty);
        AffectsMeasure<BeatIndicator>(BeatsProperty);
    }

    public int Beats { get => GetValue(BeatsProperty); set => SetValue(BeatsProperty, value); }
    public int Beat { get => GetValue(BeatProperty); set => SetValue(BeatProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Max(1, Beats) * 16, 12);

    public override void Render(DrawingContext dc)
    {
        int n = Math.Clamp(Beats, 1, 16);
        double step = Bounds.Width / n;
        double r = Math.Min(5, Math.Min(step, Bounds.Height) / 2 - 1);
        for (int i = 0; i < n; i++)
        {
            var brush = i == Beat ? (i == 0 ? Down : On) : Off;
            dc.DrawEllipse(brush, null, new Point(step * (i + 0.5), Bounds.Height / 2), r, r);
        }
    }
}

/// <summary>
/// The bar of an amp knob in the CODE panel: a thin track, gold up to <see cref="Fraction"/> (in WPF a border scaled
/// by a transform bound to the value; a transform has no data context in Avalonia).
/// </summary>
public sealed class FractionBar : Avalonia.Controls.Control
{
    private static readonly IBrush Back = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x24, 0x24, 0x24));
    private static readonly IBrush Fill = new ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xD4, 0xAF, 0x5A));

    public static readonly StyledProperty<double> FractionProperty = AvaloniaProperty.Register<FractionBar, double>(nameof(Fraction));

    static FractionBar() => AffectsRender<FractionBar>(FractionProperty);

    /// <summary>0..1.</summary>
    public double Fraction { get => GetValue(FractionProperty); set => SetValue(FractionProperty, value); }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height, r = h / 2;
        dc.DrawRectangle(Back, null, new Rect(0, 0, w, h), r, r);
        double f = Math.Clamp(Fraction, 0, 1);
        if (f > 0) dc.DrawRectangle(Fill, null, new Rect(0, 0, w * f, h), Math.Min(r, w * f / 2), r);
    }
}
