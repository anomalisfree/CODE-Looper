using System.ComponentModel;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using CodeLooper.Localization;

namespace CodeLooper.Desktop.Localization;

/// <summary>Binding source for interface texts: <c>[key]</c> gives the text, and every binding updates when the language changes.</summary>
public sealed class LocSource : INotifyPropertyChanged
{
    public static LocSource Instance { get; } = new();

    private LocSource() =>
        L.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));

    public string this[string key] => L.T(key);

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>XAML text in the interface language: <c>Text="{l:T main.open}"</c>.</summary>
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string key) => Key = key;

    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = LocSource.Instance, Mode = BindingMode.OneWay };
}
