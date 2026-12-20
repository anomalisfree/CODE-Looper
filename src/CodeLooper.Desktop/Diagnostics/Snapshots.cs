using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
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
///                    [--amp] [--offer] [--timing] [--tuner] [--dialogs] [--editor] [--tab 3] [--relang de]
/// </code>
/// <c>--demo</c> plays three silent loops (with <c>--demo-wait</c> / <c>--demo-bars</c> track 4 records, waiting for
/// the first note / for 8 bars); <c>--amp</c> fills the CODE panel with made-up presets; <c>--offer</c> shows the
/// offer to restore the last loops; <c>--timing</c> adds a picture of the timing tab with made-up takes;
/// <c>--tuner</c> pictures of the tuner with a made-up reading (standard tuning, chromatic, seven strings);
/// <c>--dialogs</c> pictures of the settings and of the calibration with a made-up result (nothing is applied,
/// no click is played); <c>--editor</c> pictures of the preset editor with made-up presets, at two sizes and with the
/// store panel open (the editor gets no amp: it reads and writes nothing); <c>--tab</c> opens a bottom tab first (0 footswitch, 1 timing, 2 MIDI monitor, 3 audio, 4 log, 5 keys);
/// <c>--relang</c> switches the language live and takes a second picture.
/// <code>CodeLooper.Desktop --snapshot-editor shots/editor.png [--lang en] [--scale 2]</code>
/// The preset editor alone, as the WPF app's <c>--snapshot-editor</c>: editor.png, editor-small.png, editor-store.png.
/// The guide's pictures with numbered callouts: <see cref="GuidePictures"/>.
/// </summary>
internal static class Snapshots
{
    public static MainViewModel Start(IClassicDesktopStyleApplicationLifetime desktop, string path, double scale, string[] args)
    {
        bool Has(string flag) => args.Contains(flag);
        int relangAt = Array.IndexOf(args, "--relang");
        string? relang = relangAt >= 0 && relangAt + 1 < args.Length ? args[relangAt + 1] : null;

        var window = new MainWindow();
        var platform = Platforms.Current();
        var vm = new MainViewModel(platform, new AvaloniaUi(), new AvaloniaDialogs(() => window), Sandbox(platform, L.Language));
        window.DataContext = vm;
        desktop.MainWindow = window;
        window.Show();
        vm.Host.Silent = true;
        vm.Start();
        if (Has("--demo")) DemoData.PlaySilentLoops(vm, Has("--demo-wait"), Has("--demo-bars"));
        if (Has("--amp")) vm.ShowAmpDemo(DemoData.Presets(), 3);
        if (Has("--offer")) vm.ShowOfferDemo();
        if (Has("--timing")) vm.ShowTimingDemo();
        int tabAt = Array.IndexOf(args, "--tab");
        if (tabAt >= 0 && tabAt + 1 < args.Length && int.TryParse(args[tabAt + 1], out int tab)) window.Tabs.SelectedIndex = tab;
        _ = RunAsync(desktop, vm, window, path, scale, relang, Has("--timing"), Has("--tuner"), Has("--dialogs"), Has("--editor"));
        return vm;
    }

    private static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, MainViewModel vm, MainWindow window,
                                       string path, double scale, string? relang, bool timing, bool tuner, bool dialogs, bool editor)
    {
        try
        {
            await Task.Delay(4000);
            vm.Tick();
            Save(window.Picture, path, scale);
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), Report(window, vm));

            if (timing)
            {
                // the timing tab with the made-up takes; then the tab that was open
                int open = window.Tabs.SelectedIndex;
                window.Tabs.SelectedIndex = 1;
                await Task.Delay(800);
                Save(window.Picture, Sibling(path, "timing"), scale);
                window.Tabs.SelectedIndex = open;
            }
            if (tuner)
            {
                // the tuner over the tracks with a made-up reading: standard tuning, then chromatic and 7 strings
                vm.Tuner.ShowDemo();
                await Task.Delay(900);
                Save(window.Picture, Sibling(path, "tuner"), scale);
                int tuning = vm.Tuner.TuningIndex;
                foreach (var (name, id) in new[] { ("tuner-chromatic", "chromatic"), ("tuner-seven", "sevenString") })
                {
                    vm.Tuner.TuningIndex = vm.Tuner.TuningOptions.ToList().FindIndex(o => o.Tuning.Id == id);
                    vm.Tuner.ShowDemo();
                    await Task.Delay(700);
                    Save(window.Picture, Sibling(path, name), scale);
                }
                vm.Tuner.TuningIndex = tuning;
                vm.Tuner.Close();
            }
            if (dialogs)
            {
                // the settings as they are, then the calibration after a made-up run; both closed without applying
                var settings = new SettingsWindow { DataContext = vm.CreateSettings() };
                _ = settings.ShowDialog<bool>(window);
                await Task.Delay(900);
                Save(settings, Sibling(path, "settings"), scale);
                settings.Close(false);
                var calibration = vm.CreateCalibration();
                calibration.ShowDemo();
                var calWindow = new CalibrationWindow { DataContext = calibration };
                _ = calWindow.ShowDialog(window);
                await Task.Delay(700);
                Save(calWindow, Sibling(path, "calibration"), scale);
                calWindow.Close();
            }

            if (editor) await EditorAsync(window, Sibling(path, "editor"), scale);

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

    /// <summary><c>--snapshot-editor</c>: the preset editor alone, then the app exits.</summary>
    public static void StartEditor(IClassicDesktopStyleApplicationLifetime desktop, string path, double scale)
    {
        _ = Run();

        async Task Run()
        {
            try { await EditorAsync(null, path, scale, desktop); }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { desktop.Shutdown(); }
        }
    }

    /// <summary>
    /// The preset editor as the WPF app's <c>--snapshot-editor</c> shows it: made-up presets at 1500×900 (with a report
    /// of texts that do not fit), the delay picked at 1180×720 (two rows of effects), then the store panel open over
    /// slot 4: <paramref name="path"/>, its <c>-small</c> and <c>-store</c> siblings. The editor has no amp here.
    /// </summary>
    private static async Task EditorAsync(Window? owner, string path, double scale, IClassicDesktopStyleApplicationLifetime? desktop = null)
    {
        PresetEditorWindow? window = null;
        var editor = new PresetEditorViewModel(null, new AvaloniaUi(), new AvaloniaDialogs(() => owner ?? window));
        window = new PresetEditorWindow { DataContext = editor, Width = 1500, Height = 900, ConfirmOnClose = false };
        if (owner is null)
        {
            desktop!.MainWindow = window;
            window.Show();
        }
        else window.Show(owner);
        editor.ShowDemo(DemoData.Presets(), 3);
        await Task.Delay(1200);
        Save(window, path, scale);
        File.WriteAllText(Path.ChangeExtension(path, ".txt"), EditorReport(window));
        editor.Delay.HighlightCommand.Execute(null);
        window.Width = 1180;
        window.Height = 720;
        await Task.Delay(800);
        Save(window, Sibling(path, "small"), scale);
        editor.StorePanelOpen = true;
        editor.StoreTarget = editor.Slots[3];
        await Task.Delay(500);
        Save(window, Sibling(path, "store"), scale);
        window.Close();
    }

    /// <summary>Texts of the editor that do not show whole.</summary>
    private static string EditorReport(Window window)
    {
        window.UpdateLayout();
        var problems = new List<string>();
        foreach (var text in window.GetVisualDescendants().OfType<TextBlock>())
        {
            if (!text.IsEffectivelyVisible || string.IsNullOrEmpty(text.Text) || text.TextTrimming != Avalonia.Media.TextTrimming.None) continue;
            var layout = text.TextLayout;
            if (layout.Width > text.Bounds.Width + 0.5 || layout.Height > text.Bounds.Height + 0.5)
                problems.Add($"«{text.Text}» needs {layout.Width:0}×{layout.Height:0}, has {text.Bounds.Width:0}×{text.Bounds.Height:0}");
        }
        return problems.Count == 0 ? "all texts fit\n" : string.Join("\n", problems) + "\n";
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
    public static AppSettings Sandbox(IPlatform platform, string language)
    {
        static string? DefaultId(Func<IReadOnlyList<AudioDeviceInfo>> list)
        {
            try { return list().FirstOrDefault(d => d.IsDefault)?.Id; }
            catch { return null; }
        }
        var settings = AppSettings.Fresh();
        settings.Language = language;
        settings.CaptureDeviceId = DefaultId(platform.CaptureDevices);
        settings.RenderDeviceId = DefaultId(platform.RenderDevices);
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
