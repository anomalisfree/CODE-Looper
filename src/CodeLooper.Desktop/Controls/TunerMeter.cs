using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Controls;

/// <summary>
/// The tuner's meter: a needle over a scale of ±50 cents with the in-tune zone in the middle, and under it a strobe
/// band whose stripes drift left when the string is flat and right when it is sharp, faster the further off it is,
/// and stand still within half a cent (so they can be brought to rest). The needle glides to each new reading rather
/// than jumping; needle and stripes turn green while the tuner calls the string in tune. Moved one to one from the
/// WPF control (CodeLooper.App/Controls/TunerMeter.cs); the frames come from the window's animation frames while it
/// is shown.
/// </summary>
public sealed class TunerMeter : Avalonia.Controls.Control
{
    private const double Range = 50;
    private const double StrobeHeight = 26;
    private const double LabelHeight = 18;
    private const double StripeWidth = 18;
    /// <summary>Strobe speed: pixels a second per cent off.</summary>
    private const double StripeSpeed = 9;
    /// <summary>The stripes stand still this close to the note.</summary>
    private const double StripesStill = 0.5;
    /// <summary>How quickly the needle follows a new reading.</summary>
    private const double GlideSeconds = 0.12;

    private static readonly IBrush TrackBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x24, 0x24, 0x24));
    private static readonly IBrush ZoneBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x55, 0x43, 0xA0, 0x47));
    private static readonly IPen TickPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)), 1);
    private static readonly IPen MajorTickPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x8E, 0x88, 0x7D)), 1.5);
    private static readonly IBrush LabelBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x8E, 0x88, 0x7D));
    private static readonly IBrush InTuneBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x43, 0xA0, 0x47));
    private static readonly IBrush CloseBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xD4, 0xAF, 0x5A));
    private static readonly IBrush FarBrush = new ImmutableSolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
    private static readonly IBrush StripeBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A));

    public static readonly StyledProperty<double> CentsProperty = AvaloniaProperty.Register<TunerMeter, double>(nameof(Cents), double.NaN);
    public static readonly StyledProperty<bool> LiveProperty = AvaloniaProperty.Register<TunerMeter, bool>(nameof(Live));
    public static readonly StyledProperty<bool> InTuneProperty = AvaloniaProperty.Register<TunerMeter, bool>(nameof(InTune));
    public static readonly StyledProperty<double> InTuneCentsProperty = AvaloniaProperty.Register<TunerMeter, double>(nameof(InTuneCents), 2.0);

    static TunerMeter() => AffectsRender<TunerMeter>(InTuneCentsProperty);

    /// <summary>How far the string is off, in cents; NaN when nothing is played.</summary>
    public double Cents { get => GetValue(CentsProperty); set => SetValue(CentsProperty, value); }

    /// <summary>The string is sounding now (otherwise the last reading is shown dimmed and the strobe stops).</summary>
    public bool Live { get => GetValue(LiveProperty); set => SetValue(LiveProperty, value); }

    /// <summary>The tuner calls the string in tune (it lets go a little further out than it takes hold).</summary>
    public bool InTune { get => GetValue(InTuneProperty); set => SetValue(InTuneProperty, value); }

    /// <summary>Half the width of the green zone, in cents.</summary>
    public double InTuneCents { get => GetValue(InTuneCentsProperty); set => SetValue(InTuneCentsProperty, value); }

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TopLevel? _top;
    private double _last;
    private double _shown = double.NaN;
    private double _opacity;
    private double _phase;

    /// <summary>The needle where it glided to (tests).</summary>
    internal double Shown => _shown;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _last = _clock.Elapsed.TotalSeconds;
        _top?.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>
    /// Every frame of the window while the meter is in it; while the tuner is closed nothing moves (the window asks
    /// for frames anyway, for the play heads).
    /// </summary>
    private void OnFrame(TimeSpan _)
    {
        if (_top is null) return;
        _top.RequestAnimationFrame(OnFrame);
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _last, 0, 0.1);
        _last = now;
        if (!IsEffectivelyVisible) return;
        Advance(dt);
        InvalidateVisual();
    }

    /// <summary>The needle, fade and stripes <paramref name="dt"/> seconds on.</summary>
    internal void Advance(double dt)
    {
        double target = Cents;
        if (!double.IsNaN(target))
        {
            target = Math.Clamp(target, -Range - 4, Range + 4);
            _shown = double.IsNaN(_shown) ? target : _shown + (target - _shown) * (1 - Math.Exp(-dt / GlideSeconds));
            _opacity = Math.Min(1, _opacity + dt / 0.12);
            double off = Math.Clamp(Cents, -60, 60);
            if (Live) _phase += Math.Sign(off) * Math.Max(0, Math.Abs(off) - StripesStill) * StripeSpeed * dt;
        }
        else
        {
            _opacity = Math.Max(0, _opacity - dt / 0.25);
            if (_opacity == 0) _shown = double.NaN;
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, 64 + LabelHeight + StrobeHeight + 10);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 100 || h < 60) return;
        double scaleTop = 0, scaleBottom = h - LabelHeight - StrobeHeight - 10;
        double left = 14, right = w - 14;
        double X(double cents) => left + (cents + Range) / (2 * Range) * (right - left);
        var face = new Typeface(Avalonia.Controls.Documents.TextElement.GetFontFamily(this));

        // the scale: track, in-tune zone, ticks every 5 cents, labels
        dc.DrawRectangle(TrackBrush, null, new Rect(left - 8, scaleTop, right - left + 16, scaleBottom - scaleTop), 6, 6);
        double zone = InTuneCents;
        dc.DrawRectangle(ZoneBrush, null, new Rect(X(-zone), scaleTop + 4, X(zone) - X(-zone), scaleBottom - scaleTop - 8));
        double mid = (scaleTop + scaleBottom) / 2;
        for (int c = -50; c <= 50; c += 5)
        {
            bool major = c % 25 == 0;
            double len = c == 0 ? (scaleBottom - scaleTop) / 2 - 6 : major ? 14 : c % 10 == 0 ? 9 : 5;
            dc.DrawLine(major ? MajorTickPen : TickPen, new Point(X(c), mid - len), new Point(X(c), mid + len));
            if (!major) continue;
            var label = new FormattedText(c == 0 ? "0" : c.ToString("+0;−0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, face, 11.5, LabelBrush);
            dc.DrawText(label, new Point(X(c) - label.Width / 2, scaleBottom + 2));
        }

        // the strobe: stripes standing still when in tune
        var band = new Rect(left - 8, h - StrobeHeight, right - left + 16, StrobeHeight);
        dc.DrawRectangle(TrackBrush, null, band, 6, 6);
        if (_opacity > 0 && !double.IsNaN(_shown))
        {
            using (dc.PushClip(new RoundedRect(band, 6)))
            using (dc.PushOpacity(_opacity * (Live ? 1 : 0.45)))
            {
                var stripe = InTune ? InTuneBrush : StripeBrush;
                double offset = ((_phase % (2 * StripeWidth)) + 2 * StripeWidth) % (2 * StripeWidth);
                for (double x = band.Left - 2 * StripeWidth + offset; x < band.Right; x += 2 * StripeWidth)
                    dc.DrawRectangle(stripe, null, new Rect(x, band.Top, StripeWidth, band.Height));
            }
        }

        // the needle
        if (_opacity <= 0 || double.IsNaN(_shown)) return;
        double off = Math.Abs(_shown);
        var brush = InTune ? InTuneBrush : off <= 10 ? CloseBrush : FarBrush;
        double nx = X(Math.Clamp(_shown, -Range, Range));
        using (dc.PushOpacity(_opacity * (Live ? 1 : 0.45)))
        {
            dc.DrawRectangle(brush, null, new Rect(nx - 3, scaleTop + 3, 6, scaleBottom - scaleTop - 6), 3, 3);
            if (off > Range)
            {
                // past the end of the scale: an arrow pointing the way it is off
                double dir = Math.Sign(_shown), tip = nx + dir * 14;
                var arrow = new StreamGeometry();
                using (var g = arrow.Open())
                {
                    g.BeginFigure(new Point(tip, mid), true);
                    g.LineTo(new Point(nx + dir * 5, mid - 9));
                    g.LineTo(new Point(nx + dir * 5, mid + 9));
                    g.EndFigure(true);
                }
                dc.DrawGeometry(brush, null, arrow);
            }
        }
    }
}
