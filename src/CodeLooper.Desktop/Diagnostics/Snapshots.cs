using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using CodeLooper.Audio;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Settings;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Diagnostics;

/// <summary>
/// Developer pictures, as the WPF app's <c>--snapshot</c> (CodeLooper.App/Diagnostics/LayoutChecks.cs): the main
/// window rendered to a PNG file with a short text report next to it, then the app exits. Drawn without a screen
/// (see <see cref="Program.BuildHeadlessApp"/>). A sandbox run: nothing is heard, the amp is left alone and no
/// setting is saved.
/// <code>
/// CodeLooper.Desktop --snapshot shots/en.png [--lang en] [--scale 2] [--demo] [--demo-wait] [--demo-bars]
///                    [--amp] [--offer] [--relang de]
/// </code>
/// <c>--demo</c> plays three silent loops (with <c>--demo-wait</c> / <c>--demo-bars</c> track 4 records, waiting for
/// the first note / for 8 bars); <c>--amp</c> fills the CODE panel with made-up presets; <c>--offer</c> shows the
/// offer to restore the last loops; <c>--relang</c> switches the language live and takes a second picture.
/// </summary>
internal static class Snapshots
{
    public static MainViewModel Start(IClassicDesktopStyleApplicationLifetime desktop, string path, double scale, string[] args)
    {
        bool Has(string flag) => args.Contains(flag);
        int relangAt = Array.IndexOf(args, "--relang");
        string? relang = relangAt >= 0 && relangAt + 1 < args.Length ? args[relangAt + 1] : null;

        var window = new MainWindow();
        var vm = new MainViewModel(Platforms.Current(), new AvaloniaUi(), new AvaloniaDialogs(() => window), Sandbox(L.Language));
        window.DataContext = vm;
        desktop.MainWindow = window;
        window.Show();
        vm.Host.Silent = true;
        vm.Start();
        if (Has("--demo")) DemoData.PlaySilentLoops(vm, Has("--demo-wait"), Has("--demo-bars"));
        if (Has("--amp")) vm.ShowAmpDemo(DemoData.Presets(), 3);
        if (Has("--offer")) vm.ShowOfferDemo();
        _ = RunAsync(desktop, vm, window, path, scale, relang);
        return vm;
    }

    private static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, MainViewModel vm, MainWindow window,
                                       string path, double scale, string? relang)
    {
        try
        {
            await Task.Delay(4000);
            vm.Tick();
            Save(window.Picture, path, scale);
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), Report(window, vm));

            if (relang is not null)
            {
                // a live language switch (not saved): every text follows, and no track loses its preset choice
                string before = string.Join(",", vm.Tracks.Select(t => t.PresetKey));
                L.SetLanguage(relang);
                await Task.Delay(1200);
                string shot = Sibling(path, "relang");
                Save(window.Picture, shot, scale);
                string after = string.Join(",", vm.Tracks.Select(t => t.PresetKey));
                File.WriteAllText(Path.ChangeExtension(shot, ".txt"),
                    $"language {L.Language}\ntrack presets before {before}\ntrack presets after  {after}\n{(before == after ? "OK" : "CHANGED")}\n");
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
        finally
        {
            desktop.Shutdown();
        }
    }

    /// <summary>
    /// What the eye can miss: the transport's rows, now and with the performance recording running for an hour (the
    /// row must not jump when it starts).
    /// </summary>
    public static string Report(MainWindow window, MainViewModel vm)
    {
        window.UpdateLayout();
        int rows = Rows(window.TransportPanel);
        string text = vm.PerformanceText;
        vm.PerformanceText = L.F("perf.stop", "1:02:03");
        window.UpdateLayout();
        int recording = Rows(window.TransportPanel);
        vm.PerformanceText = text;
        window.UpdateLayout();
        return $"transport rows: {rows}, while recording: {recording}\n";
    }

    /// <summary>How many rows a wrap panel uses (the transport should fit in two).</summary>
    public static int Rows(Panel panel)
    {
        int rows = 0;
        double bottom = double.NegativeInfinity;
        foreach (var (top, height) in panel.Children.Where(c => c.IsVisible)
                     .Select(c => (Top: c.TranslatePoint(default, panel)?.Y ?? 0, c.Bounds.Height)).OrderBy(c => c.Top))
        {
            if (top >= bottom) rows++;
            bottom = Math.Max(bottom, top + height);
        }
        return rows;
    }

    /// <summary>shots/en.png → shots/en-<paramref name="suffix"/>.png.</summary>
    public static string Sibling(string path, string suffix) =>
        Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetFileNameWithoutExtension(path)}-{suffix}{Path.GetExtension(path)}");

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
