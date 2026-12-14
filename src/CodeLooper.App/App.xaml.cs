using System.IO;
using System.Windows;
using System.Windows.Threading;
using CodeLooper.App.Diagnostics;
using CodeLooper.App.ViewModels;
using CodeLooper.Localization;

namespace CodeLooper.App;

public partial class App : Application
{
    private Mutex? _single;
    private MainViewModel? _vm;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        string? Arg(string name)
        {
            int i = Array.IndexOf(e.Args, name);
            return i >= 0 && i + 1 < e.Args.Length ? e.Args[i + 1] : null;
        }
        // The language comes first: every window reads its texts when it is built.
        L.SetLanguage(Arg("--lang") ?? Settings.AppSettings.Load().Language);

        // Developer runs (see Diagnostics): pictures and layout checks on settings of their own, silent, without the amp.
        if (Arg("--guide") is string guide)
        {
            _vm = GuidePictures.Start(guide);
            return;
        }
        if (Arg("--snapshot-editor") is string editorShot)
        {
            _ = LayoutChecks.EditorAsync(editorShot);
            return;
        }
        if (Arg("--snapshot") is string shot)
        {
            _vm = LayoutChecks.Start(shot, e.Args);
            return;
        }

        _single = new Mutex(true, @"Local\CodeLooper.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show(L.T("app.alreadyRunning"), "CODE Looper", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _vm = new MainViewModel();
        var window = new MainWindow(_vm);
        MainWindow = window;
        window.Show();
        _vm.Start();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            File.AppendAllText(Path.Combine(Settings.AppSettings.Folder, "error.log"), $"{DateTime.Now:O}\n{e.Exception}\n\n");
        }
        catch { }
        MessageBox.Show(L.F("app.error", e.Exception.Message), "CODE Looper", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _vm?.Dispose();
        if (_single is not null)
        {
            try { _single.ReleaseMutex(); } catch { }
            _single.Dispose();
        }
        base.OnExit(e);
    }
}
