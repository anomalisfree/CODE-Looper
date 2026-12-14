using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using CodeLooper.Localization;

namespace CodeLooper.App.Localization;

/// <summary>Binding source for interface texts: <c>[key]</c> gives the text, and every binding updates when the language changes.</summary>
public sealed class LocSource : INotifyPropertyChanged
{
    public static LocSource Instance { get; } = new();

    private LocSource() =>
        L.Changed += () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));

    public string this[string key] => L.T(key);

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>XAML text in the interface language: <c>Text="{l:T main.open}"</c>.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }
    public TExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = LocSource.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
