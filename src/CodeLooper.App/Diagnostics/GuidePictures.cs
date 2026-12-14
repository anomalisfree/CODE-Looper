using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using CodeLooper.App.ViewModels;
using CodeLooper.Audio;
using CodeLooper.Localization;

namespace CodeLooper.App.Diagnostics;

/// <summary>
/// Pictures for the user guide (docs/guide) in the current language: the main window with demo loops and a demo
/// amp, close-ups of its parts, the dialogs and the preset editor, with numbered callouts on the parts the guide
/// explains. Elements are found by their <c>AutomationProperties.AutomationId</c>. A sandbox run: nothing is heard,
/// the amp is left alone and no setting is saved.
/// <code>CodeLooper.exe --guide docs\images\en --lang en</code>
/// </summary>
internal static class GuidePictures
{
    /// <summary>Pixels per WPF unit: sharp on high-DPI screens, still small files.</summary>
    private const double Scale = 1.5;

    /// <summary>Room around each picture for the callout badges.</summary>
    private const double Margin = 16;

    private const double BadgeRadius = 11;
    private static readonly Color CalloutColor = Color.FromRgb(0xFF, 0x4D, 0x88);

    /// <summary>A numbered frame around the elements with these automation ids.</summary>
    private sealed record Callout(int Number, params string[] Ids);

    /// <summary>
    /// One picture: the element with automation id <paramref name="Root"/> (number <paramref name="RootIndex"/> of
    /// those with it; null: the whole window). <paramref name="OnCard"/> draws a card behind a transparent element.
    /// </summary>
    private sealed record Shot(string Name, string? Root, Callout[] Callouts, int RootIndex = 0, bool OnCard = false);

    private static readonly Shot Main = new("main", null,
    [
        new(1, "Open", "Save", "Export"), new(2, "Calibrate"), new(3, "Settings", "Language"), new(4, "Meters", "Gains"),
        new(5, "Status"), new(6, "Tracks"), new(7, "Amp"), new(8, "Transport"), new(9, "Tabs"),
    ]);

    private static readonly Shot Track = new("track", "Track",
    [
        new(1, "TrackHeader"), new(2, "TrackRing"), new(3, "TrackRecPlay"), new(4, "TrackButtons"), new(5, "TrackMix"),
        new(6, "TrackToggles"), new(7, "TrackPreset"),
    ]);

    private static readonly Shot Transport = new("transport", "Transport",
    [
        new(1, "GlobalTransport"), new(2, "Tempo"), new(3, "RecordLength"), new(4, "StartOnSound"), new(5, "Metronome"),
        new(6, "FixedTempo"), new(7, "CountIn"), new(8, "SmartLoop"), new(9, "Quantize"), new(10, "ButtonOrder"),
        new(11, "LoopFromPlayed"), new(12, "Performance"),
    ]);

    private static readonly Shot Amp = new("amp", "AmpContent",
    [
        new(1, "AmpPreset"), new(2, "AmpPresetList"), new(3, "AmpEditor"), new(4, "AmpKnobs"), new(5, "AmpEffects"),
        new(6, "AmpDelaySync", "AmpDelayNote"), new(7, "AmpTrackPresets"), new(8, "AmpReconnect"),
    ], OnCard: true);

    private static readonly Shot Footswitch = new("footswitch", "Tabs",
        [new(1, "Bindings"), new(2, "StandardScheme"), new(3, "NewBinding")]);

    private static readonly Shot Timing = new("timing", "Tabs",
        [new(1, "TimingList"), new(2, "TimingSummary"), new(3, "TimingPlot")]);

    private static readonly Shot Tuner = new("tuner", "Tuner",
    [
        new(1, "TunerNote", "TunerDetail"), new(2, "TunerMeter"), new(3, "TunerStrings"), new(4, "TunerTuning"), new(5, "TunerReference"),
        new(6, "TunerNaming"), new(7, "TunerClose"),
    ]);

    private static readonly Shot Editor = new("editor", null,
    [
        new(1, "EditorSlots"), new(2, "EditorName"), new(3, "EditorLive"), new(4, "EditorSaveFile"), new(5, "EditorStore"),
        new(6, "EditorChain"), new(7, "EditorAmp"), new(8, "EditorEffects"), new(9, "EditorFiles"),
    ]);

    /// <summary>Opens the main window in its demo state and starts taking the pictures; the app exits when done.</summary>
    public static MainViewModel Start(string folder)
    {
        var settings = Pictures.Sandbox(L.Language);
        settings.TrackPresets = [3, 0, 3, null];
        var vm = new MainViewModel(settings);
        var window = new MainWindow(vm);
        Application.Current.MainWindow = window;
        window.Show();
        window.Width = 1440;
        window.Height = 920;
        vm.Host.Silent = true;
        vm.Start();
        DemoData.PlaySilentLoops(vm);
        vm.ShowAmpDemo(DemoData.Presets(), 3);
        vm.ShowTimingDemo();
        _ = RunAsync(vm, window, folder);
        return vm;
    }

    private static async Task RunAsync(MainViewModel vm, MainWindow window, string folder)
    {
        var report = new StringBuilder($"language {L.Language}\n");
        try
        {
            await Task.Delay(3500);
            window.UpdateLayout();
            var content = (FrameworkElement)window.Content;
            foreach (var shot in new[] { Main, Track, Transport, Amp })
                Take(content, shot, folder, report);

            var tabs = Pictures.FindVisuals<TabControl>(window).First();
            foreach (var (shot, tab) in new[] { (Footswitch, 0), (Timing, 1) })
            {
                tabs.SelectedIndex = tab;
                await Task.Delay(600);
                window.UpdateLayout();
                Take(content, shot, folder, report);
            }
            tabs.SelectedIndex = 0;

            vm.Tuner.ShowDemo();
            await Task.Delay(900);
            window.UpdateLayout();
            Take(content, Tuner, folder, report);
            vm.Tuner.Close();

            var settings = new SettingsWindow(vm) { Owner = window };
            HideDeviceNames(settings);
            var calibration = new CalibrationWindow(vm) { Owner = window };
            foreach (var (name, dlg) in new (string, Window)[] { ("settings", settings), ("calibration", calibration) })
            {
                dlg.Show();
                await Task.Delay(700);
                dlg.UpdateLayout();
                Take((FrameworkElement)dlg.Content, new Shot(name, null, []), folder, report);
                dlg.Close();
            }

            var editor = new PresetEditorWindow(null) { Owner = window, Width = 1440, Height = 900, ConfirmOnClose = false };
            editor.Show();
            editor.Editor.ShowDemo(DemoData.Presets(), 3, asIfConnected: true);
            await Task.Delay(1500);
            editor.UpdateLayout();
            Take((FrameworkElement)editor.Content, Editor, folder, report);
            editor.Close();
        }
        catch (Exception ex)
        {
            report.AppendLine(ex.ToString());
        }
        finally
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "guide-pictures.txt"), report.ToString());
            window.Close();
            Application.Current.Shutdown();
        }
    }

    /// <summary>The settings show the CODE as the audio device, not whatever this computer has.</summary>
    private static void HideDeviceNames(SettingsWindow dlg)
    {
        var code = new AudioDeviceInfo("guide", "Digital Audio Interface (CODE)", 2, 48000, false);
        foreach (var box in new[] { dlg.CaptureBox, dlg.RenderBox })
        {
            box.ItemsSource = new[] { code };
            box.SelectedIndex = 0;
        }
    }

    private static void Take(FrameworkElement window, Shot shot, string folder, StringBuilder report)
    {
        var root = shot.Root is null ? window : FindAll(window, shot.Root).ElementAtOrDefault(shot.RootIndex);
        if (root is null)
        {
            report.AppendLine($"{shot.Name}: no element '{shot.Root}'");
            return;
        }
        var boxes = new List<(int Number, Rect Box)>();
        foreach (var c in shot.Callouts)
        {
            var found = c.Ids.SelectMany(id => FindAll(root, id)).ToList();
            if (found.Count == 0)
            {
                report.AppendLine($"{shot.Name}: callout {c.Number}: none of {string.Join(", ", c.Ids)} visible");
                continue;
            }
            var box = found.Select(e => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize))).Aggregate(Rect.Union);
            boxes.Add((c.Number, box));
        }
        string path = Path.Combine(folder, shot.Name + ".png");
        Render(root, boxes, shot.OnCard, path);
        report.AppendLine($"{shot.Name}: {root.ActualWidth:0}×{root.ActualHeight:0}, {boxes.Count} callouts");
    }

    private static IEnumerable<FrameworkElement> FindAll(DependencyObject root, string id) =>
        Pictures.FindVisuals<FrameworkElement>(root)
            .Where(e => AutomationProperties.GetAutomationId(e) == id && e.IsVisible && e.ActualWidth > 0);

    private static void Render(FrameworkElement root, List<(int Number, Rect Box)> callouts, bool onCard, string path)
    {
        var res = Application.Current.Resources;
        double pad = onCard ? Margin + 12 : Margin;
        var area = new Rect(pad, pad, root.ActualWidth, root.ActualHeight);
        var size = new Size(area.Width + 2 * pad, area.Height + 2 * pad);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)res["BgBrush"], null, new Rect(size));
            if (onCard)
            {
                var card = area;
                card.Inflate(12, 12);
                dc.DrawRoundedRectangle((Brush)res["PanelBrush"], new Pen((Brush)res["BorderBrush"], 1), card, 8, 8);
            }
            // the brush draws the element where it sits in its parent: take exactly its own box
            var brush = new VisualBrush(root)
            {
                Stretch = Stretch.Fill,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(root), root.RenderSize),
            };
            dc.DrawRectangle(brush, null, area);

            var color = new SolidColorBrush(CalloutColor);
            var frame = new Pen(color, 2);
            foreach (var (_, box) in callouts)
            {
                var r = box;
                r.Offset(pad, pad);
                r.Inflate(3, 3);
                dc.DrawRoundedRectangle(null, frame, r, 6, 6);
            }
            // badges after all frames, so no frame crosses a number; just outside the corner, off the content
            foreach (var (number, box) in callouts)
            {
                var at = new Point(box.Left + pad - 7, box.Top + pad - 7);
                dc.DrawEllipse(color, new Pen(Brushes.White, 1.5), at, BadgeRadius, BadgeRadius);
                var text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    13, Brushes.White, 1.0);
                dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
            }
        }
        Pictures.SavePng(visual, size, Scale, path);
    }
}
