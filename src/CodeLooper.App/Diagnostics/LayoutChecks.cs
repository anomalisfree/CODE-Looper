using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CodeLooper.App.ViewModels;
using CodeLooper.Localization;

namespace CodeLooper.App.Diagnostics;

/// <summary>
/// Developer layout checks: render the main window (and on request the dialogs, the timing tab, a live language
/// switch, emulated clicks) to PNG files with short text reports, then exit. A sandbox run: nothing is heard, the
/// amp is left alone and no setting is saved.
/// <code>
/// CodeLooper.exe --snapshot shots\en.png [--lang en] [--demo] [--demo-wait] [--demo-bars] [--offer] [--timing]
///                [--tuner] [--relang de] [--clicktest] [--dialogs]
/// CodeLooper.exe --snapshot-editor shots\editor.png [--lang en]
/// </code>
/// </summary>
internal static class LayoutChecks
{
    /// <summary>Opens the main window for the checks; the returned view model is disposed by the app on exit.</summary>
    public static MainViewModel Start(string path, string[] args)
    {
        bool Has(string flag) => args.Contains(flag);
        int relangAt = Array.IndexOf(args, "--relang");
        string? relang = relangAt >= 0 && relangAt + 1 < args.Length ? args[relangAt + 1] : null;

        var vm = new MainViewModel(Pictures.Sandbox(L.Language));
        var window = new MainWindow(vm);
        Application.Current.MainWindow = window;
        window.Show();
        vm.Host.Silent = true;
        vm.Start();
        if (Has("--demo")) DemoData.PlaySilentLoops(vm, Has("--demo-wait"), Has("--demo-bars"));
        if (Has("--offer")) vm.ShowOfferDemo();
        if (Has("--timing")) vm.ShowTimingDemo();
        _ = RunAsync(vm, window, path, relang, Has("--dialogs"), Has("--clicktest"), Has("--timing"), Has("--tuner"));
        return vm;
    }

    private static async Task RunAsync(MainViewModel vm, MainWindow window, string path, string? relang,
                                       bool dialogs, bool clickTest, bool timing, bool tuner)
    {
        try
        {
            await Task.Delay(4000);
            Pictures.SaveWindow(window, path);

            // The same with the performance recording running for an hour: the row must not jump when it starts.
            int rows = Rows(window.TransportPanel);
            vm.PerformanceText = L.F("perf.stop", "1:02:03");
            window.UpdateLayout();
            int recording = Rows(window.TransportPanel);
            vm.PerformanceText = L.T("perf.start");
            window.UpdateLayout();
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), $"transport rows: {rows}, while recording: {recording}\n");

            if (timing)
            {
                // The timing tab with the demo takes; then the first tab back for the other checks.
                var tabs = Pictures.FindVisuals<TabControl>(window).First();
                tabs.SelectedIndex = 1;
                await Task.Delay(800);
                window.UpdateLayout();
                Pictures.SaveWindow(window, Pictures.Sibling(path, "timing"));
                tabs.SelectedIndex = 0;
            }
            if (tuner)
            {
                // The tuner over the tracks with a demo reading: standard tuning, then the chromatic tuner and 7 strings.
                vm.Tuner.ShowDemo();
                await Task.Delay(900);
                Pictures.SaveWindow(window, Pictures.Sibling(path, "tuner"));
                var note = Pictures.FindVisuals<Viewbox>(window).First(v => System.Windows.Automation.AutomationProperties.GetAutomationId(v) == "TunerNote");
                var texts = Pictures.FindVisuals<TextBlock>(note).Select(t => $"'{t.Text}' {t.ActualWidth:0}x{t.ActualHeight:0}");
                File.AppendAllText(Path.ChangeExtension(path, ".txt"), $"tuner note box {note.ActualWidth:0}x{note.ActualHeight:0}: {string.Join(", ", texts)}\n");
                int tuning = vm.Tuner.TuningIndex;
                foreach (var (name, id) in new[] { ("tuner-chromatic", "chromatic"), ("tuner-seven", "sevenString") })
                {
                    vm.Tuner.TuningIndex = vm.Tuner.TuningOptions.ToList().FindIndex(o => o.Tuning.Id == id);
                    vm.Tuner.ShowDemo();
                    await Task.Delay(700);
                    Pictures.SaveWindow(window, Pictures.Sibling(path, name));
                }
                vm.Tuner.TuningIndex = tuning;
                vm.Tuner.Close();
            }
            if (relang is not null)
            {
                // Live language switch (not saved): every text should follow, and no track may lose its preset choice.
                var before = string.Join(",", vm.Tracks.Select(t => t.PresetKey));
                L.SetLanguage(relang);
                await Task.Delay(1200);
                string shot = Pictures.Sibling(path, "relang");
                Pictures.SaveWindow(window, shot);
                var after = string.Join(",", vm.Tracks.Select(t => t.PresetKey));
                File.WriteAllText(Path.ChangeExtension(shot, ".txt"),
                    $"language {L.Language}\ntrack presets before {before}\ntrack presets after  {after}\n{(before == after ? "OK" : "CHANGED")}\n");
            }
            if (clickTest)
            {
                string report = RunClickTest(window);
                await Task.Delay(300);
                string shot = Pictures.Sibling(path, "clicktest");
                Pictures.SaveWindow(window, shot);
                File.WriteAllText(Path.ChangeExtension(shot, ".txt"), report);
            }
            if (dialogs)
            {
                foreach (var (name, dlg) in new (string, Window)[] { ("settings", new SettingsWindow(vm)), ("calibration", new CalibrationWindow(vm)) })
                {
                    dlg.Owner = window;
                    dlg.Show();
                    await Task.Delay(800);
                    Pictures.SaveWindow(dlg, Pictures.Sibling(path, name));
                    dlg.Close();
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The preset editor with demo presets at two sizes and with the store panel open, then exit.</summary>
    public static async Task EditorAsync(string path)
    {
        var w = new PresetEditorWindow(null) { Width = 1500, Height = 900, ConfirmOnClose = false };
        Application.Current.MainWindow = w;
        w.Show();
        w.Editor.ShowDemo(DemoData.Presets(), 3);
        await Task.Delay(1500);
        Pictures.SaveWindow(w, path);
        w.Editor.Delay.HighlightCommand.Execute(null);
        w.Width = 1180;
        w.Height = 720;
        await Task.Delay(800);
        w.UpdateLayout();
        Pictures.SaveWindow(w, Pictures.Sibling(path, "small"));
        w.Editor.StorePanelOpen = true;
        w.Editor.StoreTarget = w.Editor.Slots[3];
        await Task.Delay(500);
        w.UpdateLayout();
        Pictures.SaveWindow(w, Pictures.Sibling(path, "store"));
        Application.Current.Shutdown();
    }

    /// <summary>How many rows a wrap panel uses (the transport should fit in two).</summary>
    private static int Rows(Panel panel)
    {
        int rows = 0;
        double bottom = double.NegativeInfinity;
        foreach (var top in panel.Children.OfType<FrameworkElement>().Where(c => c.IsVisible)
                     .Select(c => (Top: c.TranslatePoint(new Point(0, 0), panel).Y, c.ActualHeight)).OrderBy(c => c.Top))
        {
            if (top.Top >= bottom) rows++;
            bottom = Math.Max(bottom, top.Top + top.ActualHeight);
        }
        return rows;
    }

    /// <summary>Emulated mouse clicks on every tab and on a list item (focus-dependent selection).</summary>
    private static string RunClickTest(MainWindow window)
    {
        var sb = new System.Text.StringBuilder();
        window.Activate();
        sb.AppendLine($"window active: {window.IsActive}");
        var tabs = Pictures.FindVisuals<TabControl>(window).First();
        var items = tabs.Items.OfType<TabItem>().ToList();
        foreach (var item in items.Skip(1).Append(items[0]))
        {
            Click(item);
            sb.AppendLine($"tab '{item.Header}': selected={item.IsSelected}");
        }
        window.UpdateLayout();
        var list = Pictures.FindVisuals<ListBox>(window).FirstOrDefault(l => l.ItemsSource is System.Collections.ObjectModel.ObservableCollection<Control.MidiBinding>);
        if (list?.ItemContainerGenerator.ContainerFromIndex(1) is ListBoxItem li)
        {
            Click(li);
            sb.AppendLine($"binding row 2: selected={li.IsSelected}, list.SelectedIndex={list.SelectedIndex}");
        }
        else sb.AppendLine("binding list not found");
        var midi = items[2]; // leave the MIDI monitor visible for the screenshot
        Click(midi);
        sb.AppendLine($"tab '{midi.Header}': selected={midi.IsSelected}");
        return sb.ToString();
    }

    private static void Click(UIElement element)
    {
        int t = Environment.TickCount;
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, t, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = element });
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, t + 50, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = element });
    }
}
