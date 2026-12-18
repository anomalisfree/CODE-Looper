using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Controls;

/// <summary>
/// A rotary knob of the preset editor: drag up/down (Shift — fine), mouse wheel, arrow keys / PageUp / PageDown,
/// double-click — default. The arc shows the value; the value text and the label are drawn under the knob. Moved one
/// to one from the WPF control (CodeLooper.App/Controls/Knob.cs).
/// </summary>
public sealed class Knob : Avalonia.Controls.Control
{
    private const double Sweep = 270;      // degrees, from 7:30 to 4:30 o'clock
    private const double StartAngle = 135; // degrees from +x, clockwise (screen coordinates)

    private static readonly IBrush TrackDark = new ImmutableSolidColorBrush(Color.FromRgb(0x38, 0x38, 0x38));
    private static readonly IBrush TrackLight = new ImmutableSolidColorBrush(Color.FromArgb(70, 0, 0, 0));
    private static readonly IBrush DimmedArc = new ImmutableSolidColorBrush(Color.FromRgb(0x6A, 0x66, 0x60));
    private static readonly IBrush Shadow = new ImmutableSolidColorBrush(Color.FromArgb(90, 0, 0, 0));
    private static readonly IPen Rim = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0x5C, 0x5A, 0x55)), 1);
    private static readonly IBrush Body = new RadialGradientBrush
    {
        GradientStops = { new GradientStop(Color.FromRgb(0x4A, 0x4A, 0x4A), 0), new GradientStop(Color.FromRgb(0x14, 0x14, 0x14), 1) },
        GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
        Center = new RelativePoint(0.45, 0.4, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
    }.ToImmutable();
    private static readonly IPen FocusPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(120, 0xD4, 0xAF, 0x5A)), 1);
    private static readonly IBrush TextDark = new ImmutableSolidColorBrush(Color.FromRgb(0xE8, 0xE2, 0xD6));
    private static readonly IBrush TextLight = new ImmutableSolidColorBrush(Color.FromRgb(0x1A, 0x16, 0x10));
    private static readonly IBrush MutedDark = new ImmutableSolidColorBrush(Color.FromRgb(0x8E, 0x88, 0x7D));
    private static readonly IBrush MutedLight = new ImmutableSolidColorBrush(Color.FromRgb(0x3A, 0x30, 0x20));

    /// <summary>
    /// The value; the knob's own changes stay within the range. A value from the binding is not clamped: a value
    /// bound before its range (the order of a template's bindings) would be written back to the preset and the amp.
    /// </summary>
    public static readonly StyledProperty<int> ValueProperty = AvaloniaProperty.Register<Knob, int>(
        nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> MinimumProperty = AvaloniaProperty.Register<Knob, int>(nameof(Minimum));

    public static readonly StyledProperty<int> MaximumProperty = AvaloniaProperty.Register<Knob, int>(nameof(Maximum), 100);

    public static readonly StyledProperty<int> DefaultValueProperty = AvaloniaProperty.Register<Knob, int>(nameof(DefaultValue), 50);

    public static readonly StyledProperty<string> LabelProperty = AvaloniaProperty.Register<Knob, string>(nameof(Label), "");

    public static readonly StyledProperty<string?> ValueTextProperty = AvaloniaProperty.Register<Knob, string?>(nameof(ValueText));

    public static readonly StyledProperty<IBrush> AccentProperty = AvaloniaProperty.Register<Knob, IBrush>(nameof(Accent), Brushes.Goldenrod);

    public static readonly StyledProperty<double> DiameterProperty = AvaloniaProperty.Register<Knob, double>(nameof(Diameter), 44.0);

    /// <summary>Light face (gold amp panel): dark text instead of light.</summary>
    public static readonly StyledProperty<bool> OnLightProperty = AvaloniaProperty.Register<Knob, bool>(nameof(OnLight));

    /// <summary>Drawn as off (bypassed block): grey arc.</summary>
    public static readonly StyledProperty<bool> IsDimmedProperty = AvaloniaProperty.Register<Knob, bool>(nameof(IsDimmed));

    static Knob()
    {
        AffectsRender<Knob>(ValueProperty, MinimumProperty, MaximumProperty, LabelProperty, ValueTextProperty, AccentProperty,
                            DiameterProperty, OnLightProperty, IsDimmedProperty, IsFocusedProperty);
        AffectsMeasure<Knob>(DiameterProperty);
        FocusableProperty.OverrideDefaultValue<Knob>(true);
    }

    public Knob() => Cursor = new Cursor(StandardCursorType.SizeNorthSouth);

    public int Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int DefaultValue { get => GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string? ValueText { get => GetValue(ValueTextProperty); set => SetValue(ValueTextProperty, value); }
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public double Diameter { get => GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }
    public bool OnLight { get => GetValue(OnLightProperty); set => SetValue(OnLightProperty, value); }
    public bool IsDimmed { get => GetValue(IsDimmedProperty); set => SetValue(IsDimmedProperty, value); }

    private Point _dragStart;
    private double _dragValue;
    private bool _dragging;

    private double Fraction => Maximum > Minimum ? Math.Clamp((Value - Minimum) / (double)(Maximum - Minimum), 0, 1) : 0;

    protected override Size MeasureOverride(Size availableSize) => new(Math.Max(Diameter + 14, 58), Diameter + 36);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width;
        double d = Diameter;
        var c = new Point(w / 2, d / 2 + 3);
        double rArc = d / 2 + 1;
        double rBody = d / 2 - 5;

        // hit area
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, Bounds.Height));

        var track = new Pen(OnLight ? TrackLight : TrackDark, 3.5, lineCap: PenLineCap.Round);
        DrawArc(dc, c, rArc, 0, 1, track);
        var accent = IsDimmed ? DimmedArc : Accent;
        if (Fraction > 0.001)
            DrawArc(dc, c, rArc, 0, Fraction, new Pen(accent, 3.5, lineCap: PenLineCap.Round));

        // body: dark knurled cap with a light rim
        dc.DrawEllipse(Shadow, null, new Point(c.X + 1, c.Y + 2), rBody + 1, rBody + 1);
        dc.DrawEllipse(Body, Rim, c, rBody, rBody);

        // pointer
        double a = (StartAngle + Sweep * Fraction) * Math.PI / 180;
        var p1 = new Point(c.X + Math.Cos(a) * rBody * 0.25, c.Y + Math.Sin(a) * rBody * 0.25);
        var p2 = new Point(c.X + Math.Cos(a) * (rBody - 2), c.Y + Math.Sin(a) * (rBody - 2));
        dc.DrawLine(new Pen(IsDimmed ? Brushes.Gray : Brushes.WhiteSmoke, 2.2, lineCap: PenLineCap.Round), p1, p2);

        if (IsFocused)
            dc.DrawEllipse(null, FocusPen, c, rArc + 4, rArc + 4);

        var textBrush = OnLight ? TextLight : TextDark;
        var mutedBrush = OnLight ? MutedLight : MutedDark;
        var mono = this.TryFindResource("MonoFont", out var res) && res is FontFamily f ? f : FontFamily.Default;
        var value = new FormattedText(ValueText ?? Value.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface(mono, FontStyle.Normal, FontWeight.SemiBold), 11.5, IsDimmed ? mutedBrush : textBrush);
        dc.DrawText(value, new Point((w - value.Width) / 2, d + 5));
        var label = new FormattedText((Label ?? "").ToUpperInvariant(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), 9.5, mutedBrush)
        {
            MaxTextWidth = Math.Max(10, w),
            Trimming = TextTrimming.CharacterEllipsis,
            MaxLineCount = 1,
            TextAlignment = TextAlignment.Center,
        };
        dc.DrawText(label, new Point(0, d + 20));
    }

    private static void DrawArc(DrawingContext dc, Point c, double r, double from, double to, IPen pen)
    {
        double a0 = (StartAngle + Sweep * from) * Math.PI / 180;
        double a1 = (StartAngle + Sweep * to) * Math.PI / 180;
        var p0 = new Point(c.X + Math.Cos(a0) * r, c.Y + Math.Sin(a0) * r);
        var p1 = new Point(c.X + Math.Cos(a1) * r, c.Y + Math.Sin(a1) * r);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(p0, false);
            ctx.ArcTo(p1, new Size(r, r), 0, Sweep * (to - from) > 180, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, pen, g);
    }

    // ---------------------------------------------------------------- input

    private int Range => Math.Max(1, Maximum - Minimum);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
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
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var p = e.GetPosition(this);
        double pixelsForRange = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 900 : 220;
        double dv = (_dragStart.Y - p.Y) / pixelsForRange * Range;
        _dragStart = p;
        _dragValue = Math.Clamp(_dragValue + dv, Minimum, Maximum);
        int v = (int)Math.Round(_dragValue);
        if (v != Value) Value = v;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    private int Step(bool big) => big ? Math.Max(1, Range / 10) : Math.Max(1, Range / 100);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Delta.Y == 0) return;
        bool fine = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        int step = fine ? 1 : Step(false);
        Value = Math.Clamp(Value + Math.Sign(e.Delta.Y) * step, Minimum, Maximum);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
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
}
