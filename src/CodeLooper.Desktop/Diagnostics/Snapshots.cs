using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CodeLooper.Audio;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Settings;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Diagnostics;

/// <summary>
/// Developer pictures, as the WPF app's <c>--snapshot</c>: the main window rendered to a PNG file, then the app
/// exits. Drawn without a screen (see <see cref="Program.BuildHeadlessApp"/>). A sandbox run: nothing is heard, the
/// amp is left alone and no setting is saved.
/// <code>CodeLooper.Desktop --snapshot shots/en.png [--lang en] [--scale 2]</code>
/// </summary>
internal static class Snapshots
{
    public static MainViewModel Start(IClassicDesktopStyleApplicationLifetime desktop, string path, double scale)
    {
        var vm = new MainViewModel(Platforms.Current(), new AvaloniaUi(), Sandbox(L.Language));
        var window = new MainWindow { DataContext = vm };
        desktop.MainWindow = window;
        window.Show();
        vm.Host.Silent = true;
        vm.Start();
        DispatcherTimer.RunOnce(() =>
        {
            vm.Tick();
            try { Save(window.Picture, path, scale); }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            desktop.Shutdown();
        }, TimeSpan.FromSeconds(4));
        return vm;
    }

    /// <summary>
    /// The settings of a first start in <paramref name="language"/>, on the system's default audio devices rather
    /// than the CODE, so a developer run never competes with a looper that is playing through the amp.
    /// </summary>
    public static AppSettings Sandbox(string language)
    {
        static string? DefaultId(Func<IReadOnlyList<AudioDeviceInfo>> list)
        {
            try { return list().FirstOrDefault(d => d.IsDefault)?.Id; }
            catch { return null; }
        }
        var settings = AppSettings.Fresh();
        settings.Language = language;
        settings.CaptureDeviceId = DefaultId(Platforms.CaptureDevices);
        settings.RenderDeviceId = DefaultId(Platforms.RenderDevices);
        return settings;
    }

    /// <summary><paramref name="control"/> as a PNG file, <paramref name="scale"/> pixels per unit.</summary>
    public static void Save(Avalonia.Controls.Control control, string path, double scale)
    {
        control.UpdateLayout();
        var size = new PixelSize((int)Math.Ceiling(control.Bounds.Width * scale), (int)Math.Ceiling(control.Bounds.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(control);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
