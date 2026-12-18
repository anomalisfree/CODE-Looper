using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;

namespace CodeLooper.Desktop;

public partial class App : Application
{
    private MainViewModel? _vm;
    private IDisposable? _single;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        // the headless tests open their windows themselves
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        string[] args = desktop.Args ?? [];
        Dispatcher.UIThread.UnhandledException += OnUnhandled;

        string? Arg(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        // The language comes first: every window reads its texts when it is built.
        L.SetLanguage(Arg("--lang") ?? Settings.AppSettings.Load().Language);

        // Developer runs (see Diagnostics): pictures on settings of their own, silent, without the amp.
        double Scale(double otherwise) =>
            double.TryParse(Arg("--scale"), System.Globalization.CultureInfo.InvariantCulture, out double s) ? s : otherwise;
        if (Arg("--guide") is string guide)
        {
            _vm = GuidePictures.Start(desktop, guide, Scale(GuidePictures.DefaultScale));
            desktop.Exit += (_, _) => _vm?.Dispose();
            return;
        }
        if (Arg("--snapshot-editor") is string editorShot)
        {
            Snapshots.StartEditor(desktop, editorShot, Scale(1));
            return;
        }
        if (Arg("--snapshot") is string shot)
        {
            _vm = Snapshots.Start(desktop, shot, Scale(1), args);
            desktop.Exit += (_, _) => _vm?.Dispose();
            return;
        }

        // one looper at a time, as in WPF (both would open the CODE): the second one says so and goes
        _single = SingleInstance.TryTake(SingleInstance.Name);
        if (_single is null)
        {
            desktop.MainWindow = MessageWindow.ShowAlone(L.T("app.alreadyRunning"), () => desktop.Shutdown());
            return;
        }
        desktop.Exit += (_, _) => _single?.Dispose();

        var window = new MainWindow();
        _vm = new MainViewModel(Platforms.Current(), new AvaloniaUi(), new AvaloniaDialogs(() => window));
        window.DataContext = _vm;
        desktop.MainWindow = window;
        desktop.Exit += (_, _) => _vm?.Dispose();
        _vm.Start();
    }

    private static void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            File.AppendAllText(Path.Combine(Settings.AppSettings.Folder, "error.log"), $"{DateTime.Now:O}\n{e.Exception}\n\n");
        }
        catch { }
        e.Handled = true;
    }
}

/// <summary>
/// One looper at a time: a named mutex, as the WPF app's (the same name, so the two keep out of each other's way on
/// Windows too). .NET has named mutexes on the Mac as well; the one who holds it lets go when it ends, crashed or not.
/// </summary>
internal static class SingleInstance
{
    public const string Name = @"Local\CodeLooper.SingleInstance";

    /// <summary>The mutex, held until disposed (on the thread that took it); null when another looper holds it.</summary>
    public static IDisposable? TryTake(string name)
    {
        var mutex = new Mutex(false, name);
        try
        {
            if (mutex.WaitOne(0)) return new Held(mutex);
        }
        catch (AbandonedMutexException)
        {
            return new Held(mutex); // the last looper ended without letting go: it is ours now
        }
        mutex.Dispose();
        return null;
    }

    private sealed class Held(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            try { mutex.ReleaseMutex(); } catch (ApplicationException) { /* another thread: the system lets go at exit */ }
            mutex.Dispose();
        }
    }
}

/// <summary>The devices of the system the app runs on.</summary>
internal static class Platforms
{
#if WINDOWS
    public static IPlatform Current() => new WindowsPlatform();
#else
    public static IPlatform Current() => new Mac.MacPlatform();
#endif
}
