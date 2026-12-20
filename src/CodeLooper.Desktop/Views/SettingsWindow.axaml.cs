using Avalonia.Controls;
using Avalonia.Interactivity;
using CodeLooper.Desktop.ViewModels;

namespace CodeLooper.Desktop.Views;

/// <summary>The settings (<see cref="SettingsViewModel"/>): Apply writes them and closes, unless the player keeps the loops.</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow() => InitializeComponent();

    private async void OnApply(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm && await vm.Apply()) Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
