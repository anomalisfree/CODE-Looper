using Avalonia.Threading;

namespace CodeLooper.Desktop.ViewModels;

/// <summary><see cref="IUiThread"/> on Avalonia's dispatcher.</summary>
public sealed class AvaloniaUi : IUiThread
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Background);
}
