using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CodeLooper.App.Controls;

/// <summary>
/// A rotary knob: drag up/down (Shift — fine), mouse wheel, arrow keys / PageUp / PageDown, double-click — default.
/// The arc shows the value; the value text and the label are drawn under the knob.
/// </summary>
public sealed class Knob : FrameworkElement
{
    private const double Sweep = 270;      // degrees, from 7:30 to 4:30 o'clock
    private const double StartAngle = 135; // degrees from +x, clockwise (screen coordinates)

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(int), typeof(Knob),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender,
                                      null, CoerceValue));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(int), typeof(Knob), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(int), typeof(Knob), new FrameworkPropertyMetadata(100, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(int), typeof(Knob), new PropertyMetadata(50));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(Knob), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueTextProperty = DependencyProperty.Register(
        nameof(ValueText), typeof(string), typeof(Knob), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(Knob), new FrameworkPropertyMetadata(Brushes.Goldenrod, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DiameterProperty = DependencyProperty.Register(
        nameof(Diameter), typeof(double), typeof(Knob),
        new FrameworkPropertyMetadata(44.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Light face (gold amp panel): dark text instead of light.</summary>
    public static readonly DependencyProperty OnLightProperty = DependencyProperty.Register(
        nameof(OnLight), typeof(bool), typeof(Knob), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Drawn as off (bypassed block): grey arc.</summary>
    public static readonly DependencyProperty IsDimmedProperty = DependencyProperty.Register(
        nameof(IsDimmed), typeof(bool), typeof(Knob), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int DefaultValue { get => (int)GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string? ValueText { get => (string?)GetValue(ValueTextProperty); set => SetValue(ValueTextProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public double Diameter { get => (double)GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }
    public bool OnLight { get => (bool)GetValue(OnLightProperty); set => SetValue(OnLightProperty, value); }
    public bool IsDimmed { get => (bool)GetValue(IsDimmedProperty); set => SetValue(IsDimmedProperty, value); }

    private Point _dragStart;
    private double _dragValue;
    private bool _dragging;

    public Knob()
    {
        Focusable = true;
        Cursor = Cursors.SizeNS;
        FocusVisualStyle = null;
    }

    private static object CoerceValue(DependencyObject d, object v)
    {
        var k = (Knob)d;
        return Math.Clamp((int)v, k.Minimum, Math.Max(k.Minimum, k.Maximum));
    }

    private double Fraction => Maximum > Minimum ? (Value - Minimum) / (double)(Maximum - Minimum) : 0;

    protected override Size MeasureOverride(Size availableSize) => new(Math.Max(Diameter + 14, 58), Diameter + 36);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double d = Diameter;
        var c = new Point(w / 2, d / 2 + 3);
        double rArc = d / 2 + 1;
        double rBody = d / 2 - 5;

        // hit area
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));

        var track = new Pen(OnLight ? new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)) : new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x38)), 3.5)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        DrawArc(dc, c, rArc, 0, 1, track);
        var accent = IsDimmed ? new SolidColorBrush(Color.FromRgb(0x6A, 0x66, 0x60)) : Accent;
        if (Fraction > 0.001)
            DrawArc(dc, c, rArc, 0, Fraction, new Pen(accent, 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

        // body: dark knurled cap with a light rim
        var body = new RadialGradientBrush(Color.FromRgb(0x4A, 0x4A, 0x4A), Color.FromRgb(0x14, 0x14, 0x14))
        { GradientOrigin = new Point(0.35, 0.3), Center = new Point(0.45, 0.4), RadiusX = 0.75, RadiusY = 0.75 };
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), null, new Point(c.X + 1, c.Y + 2), rBody + 1, rBody + 1);
        dc.DrawEllipse(body, new Pen(new SolidColorBrush(Color.FromRgb(0x5C, 0x5A, 0x55)), 1), c, rBody, rBody);

        // pointer
        double a = (StartAngle + Sweep * Fraction) * Math.PI / 180;
        var p1 = new Point(c.X + Math.Cos(a) * rBody * 0.25, c.Y + Math.Sin(a) * rBody * 0.25);
        var p2 = new Point(c.X + Math.Cos(a) * (rBody - 2), c.Y + Math.Sin(a) * (rBody - 2));
        dc.DrawLine(new Pen(IsDimmed ? Brushes.Gray : Brushes.WhiteSmoke, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, p1, p2);

        if (IsKeyboardFocused)
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(120, 0xD4, 0xAF, 0x5A)), 1), c, rArc + 4, rArc + 4);

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var textBrush = OnLight ? new SolidColorBrush(Color.FromRgb(0x1A, 0x16, 0x10)) : new SolidColorBrush(Color.FromRgb(0xE8, 0xE2, 0xD6));
        var mutedBrush = OnLight ? new SolidColorBrush(Color.FromRgb(0x3A, 0x30, 0x20)) : new SolidColorBrush(Color.FromRgb(0x8E, 0x88, 0x7D));
        var value = new FormattedText(ValueText ?? Value.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            11.5, IsDimmed ? mutedBrush : textBrush, dpi);
        dc.DrawText(value, new Point((w - value.Width) / 2, d + 5));
        var label = new FormattedText((Label ?? "").ToUpperInvariant(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 9.5, mutedBrush, dpi)
        { MaxTextWidth = Math.Max(10, w), Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1, TextAlignment = TextAlignment.Center };
        dc.DrawText(label, new Point(0, d + 20));
    }

    private static void DrawArc(DrawingContext dc, Point c, double r, double from, double to, Pen pen)
    {
        double a0 = (StartAngle + Sweep * from) * Math.PI / 180;
        double a1 = (StartAngle + Sweep * to) * Math.PI / 180;
        var p0 = new Point(c.X + Math.Cos(a0) * r, c.Y + Math.Sin(a0) * r);
        var p1 = new Point(c.X + Math.Cos(a1) * r, c.Y + Math.Sin(a1) * r);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(p0, false, false);
            ctx.ArcTo(p1, new Size(r, r), 0, Sweep * (to - from) > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    // ---------------------------------------------------------------- input

    private int Range => Math.Max(1, Maximum - Minimum);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (e.ClickCount == 2)
        {
            Value = DefaultValue;
            e.Handled = true;
            return;
        }
        _dragStart = e.GetPosition(this);
        _dragValue = Value;
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(this);
        double pixelsForRange = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 900 : 220;
        double dv = (_dragStart.Y - p.Y) / pixelsForRange * Range;
        _dragStart = p;
        _dragValue = Math.Clamp(_dragValue + dv, Minimum, Maximum);
        int v = (int)Math.Round(_dragValue);
        if (v != Value) Value = v;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => _dragging = false;

    private int Step(bool big) => big ? Math.Max(1, Range / 10) : Math.Max(1, Range / 100);

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        bool fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        int step = fine ? 1 : Step(false);
        Value = Math.Clamp(Value + Math.Sign(e.Delta) * step, Minimum, Maximum);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int delta = e.Key switch
        {
            Key.Up or Key.Right => Step(false),
            Key.Down or Key.Left => -Step(false),
            Key.PageUp => Step(true),
            Key.PageDown => -Step(true),
            _ => 0,
        };
        if (e.Key == Key.Home) { Value = Minimum; e.Handled = true; return; }
        if (e.Key == Key.End) { Value = Maximum; e.Handled = true; return; }
        if (delta == 0) return;
        Value = Math.Clamp(Value + delta, Minimum, Maximum);
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }
}
