using Avalonia;
using Avalonia.Controls;
using CodeLooper.Desktop.ViewModels;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Views;

public partial class MainWindow : Window
{
    private bool _closed;

    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            // as the WPF window: never larger than the screen's working area
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var work = screen.WorkingArea.Size.ToSize(screen.Scaling);
                Width = Math.Min(Width, work.Width * 0.96);
                Height = Math.Min(Height, work.Height * 0.96);
            }
            RequestAnimationFrame(OnFrame);
        };
        Closed += (_, _) => _closed = true;
    }

    /// <summary>What pictures show: the whole client area.</summary>
    internal Avalonia.Controls.Control Picture => this;

    private void OnFrame(TimeSpan time)
    {
        if (_closed) return;
        (DataContext as MainViewModel)?.Tick();
        RequestAnimationFrame(OnFrame);
    }
}
