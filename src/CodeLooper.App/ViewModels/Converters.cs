using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CodeLooper.App.ViewModels;

public static class Converters
{
    public static IValueConverter NotEmptyToVisibility { get; } = new Lambda(v =>
        v is string s && !string.IsNullOrWhiteSpace(s) ? Visibility.Visible : Visibility.Collapsed);

    public static IValueConverter NotNullToVisibility { get; } = new Lambda(v => v is null ? Visibility.Collapsed : Visibility.Visible);

    public static IValueConverter Not { get; } = new Lambda(v => v is not true, v => v is not true);

    public static IValueConverter TrueToVisible { get; } = new Lambda(v => v is true ? Visibility.Visible : Visibility.Collapsed);

    public static IValueConverter FalseToVisible { get; } = new Lambda(v => v is true ? Visibility.Collapsed : Visibility.Visible);

    /// <summary>1.0 when true, a dimmed opacity when false (a bypassed effect).</summary>
    public static IValueConverter OnOpacity { get; } = new Lambda(v => v is true ? 1.0 : 0.5);

    /// <summary>A dimmed opacity when true (a control of a bypassed effect).</summary>
    public static IValueConverter DimOpacity { get; } = new Lambda(v => v is true ? 0.5 : 1.0);

    private sealed class Lambda(Func<object?, object> convert, Func<object?, object>? back = null) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => convert(value);
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            back is null ? Binding.DoNothing : back(value);
    }
}
