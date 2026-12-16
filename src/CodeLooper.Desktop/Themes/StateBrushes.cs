using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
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

    private static IBrush Find(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush
            ? brush
            : Brushes.Gray;
}
