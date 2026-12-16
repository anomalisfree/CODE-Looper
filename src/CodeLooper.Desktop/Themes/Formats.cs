using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace CodeLooper.Desktop.Themes;

/// <summary>Number formats of text boxes that do not depend on the system's language.</summary>
public static class Formats
{
    /// <summary>
    /// The tempo box: "120.0" as in WPF (whose bindings format with en-US whatever the system language); a comma is
    /// read as a point too. A text that is not a number leaves the tempo as it is.
    /// </summary>
    public static IValueConverter Tempo { get; } = new TempoConverter();

    private sealed class TempoConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is double bpm ? bpm.ToString("0.0", CultureInfo.InvariantCulture) : "";

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is string text && double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm)
                ? bpm
                : BindingOperations.DoNothing;
    }
}
