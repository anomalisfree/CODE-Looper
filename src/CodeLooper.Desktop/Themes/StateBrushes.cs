using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CodeLooper.Desktop.ViewModels;

namespace CodeLooper.Desktop.Themes;

/// <summary>The colours of the states view models report: <c>Fill="{Binding AudioLevel, Converter={x:Static t:StateBrushes.Status}}"</c>.</summary>
public static class StateBrushes
{
    public static IValueConverter Status { get; } = new FuncValueConverter<StatusLevel, IBrush>(level => level switch
    {
        StatusLevel.Ok => Find("PlayBrush"),
        StatusLevel.Warning => Find("DubBrush"),
        StatusLevel.Error => Find("RecBrush"),
        _ => Brushes.Gray,
    });

    /// <summary>A track's state and its buttons: <c>Foreground="{Binding StateTone, Converter={x:Static t:StateBrushes.Tone}}"</c>.</summary>
    public static IValueConverter Tone { get; } = new FuncValueConverter<Tone, IBrush>(ToneBrush);

    public static IBrush ToneBrush(Tone tone) => tone switch
    {
        ViewModels.Tone.Armed => Find("ArmBrush"),
        ViewModels.Tone.Recording => Find("RecBrush"),
        ViewModels.Tone.Overdub => Find("DubBrush"),
        ViewModels.Tone.Playing => Find("PlayBrush"),
        ViewModels.Tone.Accent => Find("AccentBrush"),
        ViewModels.Tone.Text => Find("TextBrush"),
        _ => Find("MutedBrush"),
    };

    /// <summary>A colour given as 0xRRGGBB (a block of the preset editor): <c>Background="{Binding Rgb, Converter={x:Static t:StateBrushes.Rgb}}"</c>.</summary>
    public static IValueConverter Rgb { get; } = new FuncValueConverter<uint, IBrush>(rgb => RgbBrush(rgb));

    public static IBrush RgbBrush(uint rgb) => new ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000 | (rgb & 0xFFFFFF)));

    private static IBrush Find(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush
            ? brush
            : Brushes.Gray;
}
