using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CodeLooper.Analysis;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Controls;

/// <summary>
/// Every note of a take as a dot: across, when it was played; up and down, how far from its beat (up: late, down:
/// early). The colour says how far it is from where the notes around it put the beat (green within 10 ms, gold within
/// 25 ms, red beyond); the line is the player's own beat, so a tempo that drifts shows as a slope. Moved one to one
/// from the WPF control (CodeLooper.App/Controls/TimingPlot.cs).
/// </summary>
public sealed class TimingPlot : Avalonia.Controls.Control
{
    private static readonly IBrush Good = new ImmutableSolidColorBrush(Color.FromRgb(0x43, 0xA0, 0x47));
    private static readonly IBrush Fair = new ImmutableSolidColorBrush(Color.FromRgb(0xD4, 0xAF, 0x5A));
    private static readonly IBrush Off = new ImmutableSolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
    private static readonly IPen Axis = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)), 1);
    private static readonly IPen Guide = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C)), 1);
    private static readonly IPen TrendPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0x42, 0xA5, 0xF5)), 1.6);
    private static readonly IBrush Label = new ImmutableSolidColorBrush(Color.FromRgb(0x8E, 0x88, 0x7D));

    public static readonly StyledProperty<IReadOnlyList<TimingNote>?> NotesProperty =
        AvaloniaProperty.Register<TimingPlot, IReadOnlyList<TimingNote>?>(nameof(Notes));

    public static readonly StyledProperty<double> SecondsProperty = AvaloniaProperty.Register<TimingPlot, double>(nameof(Seconds));

    static TimingPlot() => AffectsRender<TimingPlot>(NotesProperty, SecondsProperty);

    public IReadOnlyList<TimingNote>? Notes { get => GetValue(NotesProperty); set => SetValue(NotesProperty, value); }
    public double Seconds { get => GetValue(SecondsProperty); set => SetValue(SecondsProperty, value); }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 40 || h < 30) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var notes = Notes;
        double maxAbs = 50;
        if (notes is { Count: > 0 }) maxAbs = Math.Clamp(Math.Ceiling(notes.Max(n => Math.Abs(n.OffsetMs)) / 25) * 25, 50, 150);
        const double left = 44, right = 8, top = 6, bottom = 6;
        double plotW = w - left - right, plotH = h - top - bottom;
        double mid = top + plotH / 2;
        double Y(double ms) => mid - Math.Clamp(ms / maxAbs, -1, 1) * plotH / 2;

        for (double g = 25; g <= maxAbs; g += 25)
        {
            dc.DrawLine(Guide, new Point(left, Y(g)), new Point(left + plotW, Y(g)));
            dc.DrawLine(Guide, new Point(left, Y(-g)), new Point(left + plotW, Y(-g)));
        }
        dc.DrawLine(Axis, new Point(left, mid), new Point(left + plotW, mid));
        DrawLabel(dc, $"+{maxAbs:0}", Y(maxAbs));
        DrawLabel(dc, "0", mid);
        DrawLabel(dc, $"−{maxAbs:0}", Y(-maxAbs));
        DrawLabel(dc, "ms", Y(maxAbs / 2));

        if (notes is null || notes.Count == 0) return;
        double span = Math.Max(Seconds, notes.Max(n => n.Seconds) + 0.1);
        double X(double s) => left + Math.Clamp(s / span, 0, 1) * plotW;

        // the player's own beat (where the neighbouring notes put it)
        var trend = new StreamGeometry();
        using (var g = trend.Open())
        {
            bool first = true;
            foreach (var n in notes)
            {
                var p = new Point(X(n.Seconds), Y(n.OffsetMs - n.DeviationMs));
                if (first) { g.BeginFigure(p, false); first = false; }
                else g.LineTo(p);
            }
            if (!first) g.EndFigure(false);
        }
        dc.DrawGeometry(null, TrendPen, trend);

        double r = notes.Count > 120 ? 2.5 : 3.5;
        foreach (var n in notes)
        {
            double dev = Math.Abs(n.DeviationMs);
            var brush = dev <= 10 ? Good : dev <= 25 ? Fair : Off;
            dc.DrawEllipse(brush, null, new Point(X(n.Seconds), Y(n.OffsetMs)), r, r);
        }
    }

    private void DrawLabel(DrawingContext dc, string text, double y)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                   new Typeface(FontFamily), 10.5, Label);
        dc.DrawText(ft, new Point(38 - ft.Width, y - ft.Height / 2));
    }

    /// <summary>The font of the labels: the window's (the WPF control names Segoe UI, not on the Mac).</summary>
    private FontFamily FontFamily => Avalonia.Controls.Documents.TextElement.GetFontFamily(this);
}
