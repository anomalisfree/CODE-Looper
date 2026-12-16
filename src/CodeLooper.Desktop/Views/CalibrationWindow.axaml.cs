using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CodeLooper.Desktop.ViewModels;

namespace CodeLooper.Desktop.Views;

/// <summary>The latency calibration (<see cref="CalibrationViewModel"/>): follows a run 20 times a second, calls it off on closing.</summary>
public partial class CalibrationWindow : Window
{
    private readonly DispatcherTimer _timer;

    public CalibrationWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) => Vm?.Poll());
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            Vm?.Cancel();
        };
    }

    private CalibrationViewModel? Vm => DataContext as CalibrationViewModel;

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
