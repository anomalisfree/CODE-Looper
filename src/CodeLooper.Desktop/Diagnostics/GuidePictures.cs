using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.VisualTree;
using CodeLooper.Audio;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Midi;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Diagnostics;

/// <summary>
/// Pictures for the user guide in the current language, as the WPF app's <c>--guide</c>
/// (CodeLooper.App/Diagnostics/GuidePictures.cs): the main window with made-up loops and a made-up amp, close-ups of
/// its parts, the dialogs and the preset editor, with numbered callouts on the parts the guide explains. Elements are
/// found by their <c>AutomationProperties.AutomationId</c>, the same as in WPF. A sandbox run, drawn without a screen:
/// nothing is heard, the amp is left alone (its MIDI ports are not even opened) and no setting is saved.
/// <code>CodeLooper.Desktop --guide shots/guide/en --lang en [--scale 1.5]</code>
/// The pictures of docs/images stay the WPF ones until the Windows switch; these go where the developer says.
/// </summary>
internal static class GuidePictures
{
    /// <summary>Pixels per unit, as in WPF: sharp on high-DPI screens, still small files.</summary>
    public const double DefaultScale = 1.5;

    /// <summary>Room around each picture for the callout badges.</summary>
    private const double Margin = 16;

    private const double BadgeRadius = 11;
    private static readonly Color CalloutColor = Color.FromRgb(0xFF, 0x4D, 0x88);

    /// <summary>A numbered frame around the elements with these automation ids.</summary>
    internal sealed record Callout(int Number, params string[] Ids);

    /// <summary>
    /// One picture: the element with automation id <paramref name="Root"/> (number <paramref name="RootIndex"/> of
    /// those with it; null: the whole window). <paramref name="OnCard"/> draws a card behind a transparent element.
    /// </summary>
    internal sealed record Shot(string Name, string? Root, Callout[] Callouts, int RootIndex = 0, bool OnCard = false);

    internal static readonly Shot Main = new("main", null,
    [
        new(1, "Open", "Save", "Export"), new(2, "Calibrate"), new(3, "Settings", "Language"), new(4, "Meters", "Gains"),
        new(5, "Status"), new(6, "Tracks"), new(7, "Amp"), new(8, "Transport"), new(9, "Tabs"),
    ]);

    internal static readonly Shot Track = new("track", "Track",
    [
        new(1, "TrackHeader"), new(2, "TrackRing"), new(3, "TrackRecPlay"), new(4, "TrackButtons"), new(5, "TrackMix"),
        new(6, "TrackToggles"), new(7, "TrackPreset"),
    ]);

    internal static readonly Shot Transport = new("transport", "Transport",
    [
        new(1, "GlobalTransport"), new(2, "Tempo"), new(3, "RecordLength"), new(4, "StartOnSound"), new(5, "Metronome"),
        new(6, "FixedTempo"), new(7, "CountIn"), new(8, "SmartLoop"), new(9, "Quantize"), new(10, "ButtonOrder"),
        new(11, "LoopFromPlayed"), new(12, "Performance"),
    ]);

    internal static readonly Shot Amp = new("amp", "AmpContent",
    [
        new(1, "AmpPreset"), new(2, "AmpPresetList"), new(3, "AmpEditor"), new(4, "AmpKnobs"), new(5, "AmpEffects"),
        new(6, "AmpDelaySync", "AmpDelayNote"), new(7, "AmpTrackPresets"), new(8, "AmpReconnect"),
    ], OnCard: true);

    internal static readonly Shot Footswitch = new("footswitch", "Tabs",
        [new(1, "Bindings"), new(2, "StandardScheme"), new(3, "NewBinding")]);

    internal static readonly Shot Timing = new("timing", "Tabs",
        [new(1, "TimingList"), new(2, "TimingSummary"), new(3, "TimingPlot")]);

    internal static readonly Shot Tuner = new("tuner", "Tuner",
    [
        new(1, "TunerNote", "TunerDetail"), new(2, "TunerMeter"), new(3, "TunerStrings"), new(4, "TunerTuning"), new(5, "TunerReference"),
        new(6, "TunerNaming"), new(7, "TunerClose"),
    ]);

    internal static readonly Shot Editor = new("editor", null,
    [
        new(1, "EditorSlots"), new(2, "EditorName"), new(3, "EditorLive"), new(4, "EditorSaveFile"), new(5, "EditorStore"),
        new(6, "EditorChain"), new(7, "EditorAmp"), new(8, "EditorEffects"), new(9, "EditorFiles"),
    ]);

    /// <summary>The main window in its made-up state; the pictures follow, then the app exits.</summary>
    public static MainViewModel Start(IClassicDesktopStyleApplicationLifetime desktop, string folder, double scale)
    {
        var window = new MainWindow { Width = 1440, Height = 920 };
        var system = Platforms.Current();
        var settings = Snapshots.Sandbox(system, L.Language);
        settings.TrackPresets = [3, 0, 3, null];
        var vm = new MainViewModel(new GuidePlatform(system), new AvaloniaUi(), new AvaloniaDialogs(() => window), settings);
        window.DataContext = vm;
        desktop.MainWindow = window;
        window.Show();
        vm.Host.Silent = true;
        vm.Start();
        Prepare(vm);
        _ = RunAsync(desktop, vm, window, folder, scale);
        return vm;
    }

    /// <summary>Three silent loops, the amp's made-up presets and takes.</summary>
    internal static void Prepare(MainViewModel vm)
    {
        DemoData.PlaySilentLoops(vm);
        vm.ShowAmpDemo(DemoData.Presets(), 3);
        vm.ShowTimingDemo();
    }

    private static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, MainViewModel vm, MainWindow window,
                                       string folder, double scale)
    {
        var report = new StringBuilder($"language {L.Language}\n");
        try
        {
            await Task.Delay(3500);
            await TakeAllAsync(vm, window, folder, scale, report, ms => Task.Delay(ms));
        }
        catch (Exception ex)
        {
            report.AppendLine(ex.ToString());
        }
        finally
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "guide-pictures.txt"), report.ToString());
            desktop.Shutdown();
        }
    }

    /// <summary>
    /// All the pictures, in the order of the guide; <paramref name="wait"/> lets the windows settle (the tests pump
    /// the UI thread there instead of waiting).
    /// </summary>
    internal static async Task TakeAllAsync(MainViewModel vm, MainWindow window, string folder, double scale,
                                            StringBuilder report, Func<int, Task> wait)
    {
        vm.Tick();
        foreach (var shot in new[] { Main, Track, Transport, Amp })
            Take(window, shot, folder, scale, report);

        int open = window.Tabs.SelectedIndex;
        foreach (var (shot, tab) in new[] { (Footswitch, 0), (Timing, 1) })
        {
            window.Tabs.SelectedIndex = tab;
            await wait(600);
            Take(window, shot, folder, scale, report);
        }
        window.Tabs.SelectedIndex = open;

        vm.Tuner.ShowDemo();
        await wait(900);
        Take(window, Tuner, folder, scale, report);
        vm.Tuner.Close();

        var settings = new SettingsWindow { DataContext = vm.CreateSettings() };
        _ = settings.ShowDialog<bool>(window);
        await wait(700);
        Take(settings, new Shot("settings", null, []), folder, scale, report);
        settings.Close(false);

        var calibration = new CalibrationWindow { DataContext = vm.CreateCalibration() };
        _ = calibration.ShowDialog(window);
        await wait(700);
        Take(calibration, new Shot("calibration", null, []), folder, scale, report);
        calibration.Close();

        // the editor gets no amp: it reads and writes nothing
        var presets = new PresetEditorViewModel(null, new AvaloniaUi(), new AvaloniaDialogs(() => window));
        var editor = new PresetEditorWindow { DataContext = presets, Width = 1440, Height = 900, ConfirmOnClose = false };
        editor.Show(window);
        presets.ShowDemo(DemoData.Presets(), 3, asIfConnected: true);
        await wait(1500);
        Take(editor, Editor, folder, scale, report);
        editor.Close();
    }

    /// <summary>One picture of <paramref name="window"/> or a part of it, with its callouts; what is missing goes to the report.</summary>
    internal static void Take(Window window, Shot shot, string folder, double scale, StringBuilder report)
    {
        window.UpdateLayout();
        Visual? root = shot.Root is null ? window : FindAll(window, shot.Root).ElementAtOrDefault(shot.RootIndex);
        if (root is null)
        {
            report.AppendLine($"{shot.Name}: no element '{shot.Root}'");
            return;
        }
        var boxes = new List<(int Number, Rect Box)>();
        foreach (var c in shot.Callouts)
        {
            var found = c.Ids.SelectMany(id => FindAll(root, id))
                .Select(e => e.TransformToVisual(root) is { } m ? new Rect(e.Bounds.Size).TransformToAABB(m) : (Rect?)null)
                .OfType<Rect>().ToList();
            if (found.Count == 0)
            {
                report.AppendLine($"{shot.Name}: callout {c.Number}: none of {string.Join(", ", c.Ids)} visible");
                continue;
            }
            boxes.Add((c.Number, found.Aggregate((a, b) => a.Union(b))));
        }
        Render(root, boxes, shot.OnCard, scale, Path.Combine(folder, shot.Name + ".png"));
        report.AppendLine($"{shot.Name}: {root.Bounds.Width:0}×{root.Bounds.Height:0}, {boxes.Count} callouts");
    }

    private static IEnumerable<Avalonia.Controls.Control> FindAll(Visual root, string id) =>
        root.GetVisualDescendants().OfType<Avalonia.Controls.Control>()
            .Where(e => AutomationProperties.GetAutomationId(e) == id && e.IsEffectivelyVisible && e.Bounds.Width > 0);

    private static void Render(Visual root, List<(int Number, Rect Box)> callouts, bool onCard, double scale, string path)
    {
        var size = root.Bounds.Size;
        var dpi = new Vector(96 * scale, 96 * scale);
        using var element = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale)), dpi);
        element.Render(root);

        double pad = onCard ? Margin + 12 : Margin;
        var picture = new Picture(element, size, pad, onCard, callouts)
        {
            Width = size.Width + 2 * pad,
            Height = size.Height + 2 * pad,
        };
        var whole = new Size(picture.Width, picture.Height);
        picture.Measure(whole);
        picture.Arrange(new Rect(whole));
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(whole.Width * scale), (int)Math.Ceiling(whole.Height * scale)), dpi);
        bitmap.Render(picture);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    private static IBrush Brush(string key) =>
        Application.Current!.TryGetResource(key, ThemeVariant.Dark, out var value) && value is IBrush brush ? brush : Brushes.Black;

    /// <summary>The element's image on the window's background, with frames and numbered badges.</summary>
    private sealed class Picture(Bitmap element, Size size, double pad, bool onCard, List<(int Number, Rect Box)> callouts)
        : Avalonia.Controls.Control
    {
        public override void Render(DrawingContext dc)
        {
            dc.FillRectangle(Brush("BgBrush"), new Rect(Bounds.Size));
            var area = new Rect(pad, pad, size.Width, size.Height);
            if (onCard) dc.DrawRectangle(Brush("PanelBrush"), new Pen(Brush("BorderBrush"), 1), area.Inflate(12), 8, 8);
            // the whole bitmap: its source rectangle is in pixels, not in units
            dc.DrawImage(element, new Rect(0, 0, element.PixelSize.Width, element.PixelSize.Height), area);

            var color = new ImmutableSolidColorBrush(CalloutColor);
            var frame = new Pen(color, 2);
            foreach (var (_, box) in callouts)
                dc.DrawRectangle(null, frame, box.Translate(new Vector(pad, pad)).Inflate(3), 6, 6);
            // badges after all frames, so no frame crosses a number; just outside the corner, off the content
            var outline = new Pen(Brushes.White, 1.5);
            var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
            foreach (var (number, box) in callouts)
            {
                var at = new Point(box.Left + pad - 7, box.Top + pad - 7);
                dc.DrawEllipse(color, outline, at, BadgeRadius, BadgeRadius);
                var text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                                             FlowDirection.LeftToRight, typeface, 13, Brushes.White);
                dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
            }
        }
    }
}

/// <summary>
/// The system's audio for the silent loops, but the CODE as the only device in the settings (not whatever this
/// computer has, as the WPF guide does), and MIDI ports that list the CODE and open nothing: the guide never talks to
/// an amp, even one that is plugged in.
/// </summary>
internal sealed class GuidePlatform(IPlatform system) : IPlatform
{
    private static readonly AudioDeviceInfo Code = new("guide", "CODE", 2, 48000, false);

    public IMidiPorts Midi { get; } = new GuideMidi();
    public IAudioDuplex OpenAudio(AudioOptions options) => system.OpenAudio(options);
    public IReadOnlyList<AudioDeviceInfo> CaptureDevices() => [Code];
    public IReadOnlyList<AudioDeviceInfo> RenderDevices() => [Code];
    public bool HasExclusiveMode => system.HasExclusiveMode;

    private sealed class GuideMidi : IMidiPorts
    {
        public IReadOnlyList<string> Inputs() => ["CODE"];
        public IReadOnlyList<string> Outputs() => ["CODE"];
        public IMidiInput OpenInput(int index) => throw new InvalidOperationException("the guide opens no MIDI port");
        public IMidiOutput OpenOutput(int index) => throw new InvalidOperationException("the guide opens no MIDI port");
    }
}
