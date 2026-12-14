using System.Windows;
using System.Windows.Media;

namespace CodeLooper.App.Controls;

/// <summary>Row of beat LEDs; the downbeat is drawn in the accent color.</summary>
public sealed class BeatIndicator : FrameworkElement
{
    private static readonly Brush Off = Freeze(new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C)));
    private static readonly Brush On = Freeze(new SolidColorBrush(Color.FromRgb(0x43, 0xA0, 0x47)));
    private static readonly Brush Down = Freeze(new SolidColorBrush(Color.FromRgb(0xD4, 0xAF, 0x5A)));

    public static readonly DependencyProperty BeatsProperty = DependencyProperty.Register(
        nameof(Beats), typeof(int), typeof(BeatIndicator), new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BeatProperty = DependencyProperty.Register(
        nameof(Beat), typeof(int), typeof(BeatIndicator), new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Beats { get => (int)GetValue(BeatsProperty); set => SetValue(BeatsProperty, value); }
    public int Beat { get => (int)GetValue(BeatProperty); set => SetValue(BeatProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Max(1, Beats) * 16, 12);

    protected override void OnRender(DrawingContext dc)
    {
        int n = Math.Clamp(Beats, 1, 16);
        double step = ActualWidth / n;
        double r = Math.Min(5, Math.Min(step, ActualHeight) / 2 - 1);
        for (int i = 0; i < n; i++)
        {
            var brush = i == Beat ? (i == 0 ? Down : On) : Off;
            dc.DrawEllipse(brush, null, new Point(step * (i + 0.5), ActualHeight / 2), r, r);
        }
    }

    private static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
