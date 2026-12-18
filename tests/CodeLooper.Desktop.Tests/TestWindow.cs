using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Settings;

namespace CodeLooper.Desktop.Tests;

/// <summary>The main window open on fake devices, the audio started; disposing closes it.</summary>
internal sealed class Looper : IDisposable
{
    public MainWindow Window { get; }
    public MainViewModel Vm { get; }
    public FakePlatform Platform { get; } = new();
    public FakeDialogs Dialogs { get; } = new();

    /// <param name="midi">The MIDI ports: none, or a CODE in memory (<see cref="FakeCode"/>).</param>
    public Looper(string language, Midi.IMidiPorts? midi = null)
    {
        if (midi is not null) Platform.Midi = midi;
        L.SetLanguage(language);
        var settings = AppSettings.Fresh();
        settings.Language = language;
        Vm = new MainViewModel(Platform, new AvaloniaUi(), Dialogs, settings);
        Window = new MainWindow { DataContext = Vm };
        Window.Show();
        Vm.Start();
        Window.UpdateLayout();
    }

    public FakeAudio Audio => Platform.Audio!;

    /// <summary>The engine runs a few blocks, then the window shows what it did.</summary>
    public void Run(int blocks = 3, Func<long, float>? input = null)
    {
        Audio.Pump(blocks, input);
        Dispatcher.UIThread.RunJobs();
        Vm.Tick();
        Dispatcher.UIThread.RunJobs();
        Window.UpdateLayout();
    }

    public void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None, bool release = true)
    {
        Window.KeyPress(key, modifiers, physical, null);
        if (release) Window.KeyRelease(key, modifiers, physical, null);
        Run();
    }

    /// <summary>A click on <paramref name="visual"/>, in whatever window it is (the main one or a dialog over it).</summary>
    public void Click(Visual visual, Point? at = null)
    {
        var window = TopLevel.GetTopLevel(visual) as Window ?? Window;
        var point = visual.TranslatePoint(at ?? new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Run();
    }

    /// <summary>The dialog of type <typeparamref name="T"/> open over the window.</summary>
    public T Dialog<T>() where T : Window
    {
        Dispatcher.UIThread.RunJobs();
        var dialog = Window.OwnedWindows.OfType<T>().Single();
        dialog.UpdateLayout();
        return dialog;
    }

    public void Dispose()
    {
        Window.Close();
        Vm.Dispose();
    }
}

/// <summary>Finding controls and checking how texts fit.</summary>
internal static class TestWindow
{
    public static T Find<T>(Visual root, string automationId) where T : Avalonia.Controls.Control =>
        FindAll<T>(root, automationId).Single();

    public static IEnumerable<T> FindAll<T>(Visual root, string automationId) where T : Avalonia.Controls.Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => AutomationProperties.GetAutomationId(c) == automationId);

    public static Rect InWindow(Window window, Visual visual) =>
        new(visual.TranslatePoint(default, window) ?? default, visual.Bounds.Size);

    /// <summary>
    /// The texts under <paramref name="root"/> that do not show whole: cut at their size (an ellipsis meant there
    /// is fine), cut at their line (Avalonia does that unless told not to: the accents of capitals rise above it), or
    /// out of their card or group (inside a scroll viewer they scroll instead).
    /// </summary>
    public static List<string> TextProblems(Window window, Visual root)
    {
        var problems = new List<string>();
        foreach (var text in root.GetVisualDescendants().OfType<TextBlock>())
        {
            string shown = Shown(text);
            if (!text.IsEffectivelyVisible || shown.Length == 0 || text.Bounds.Width <= 0) continue;
            if (text.ClipToBounds) problems.Add($"«{shown}» loses what rises above its line");
            if (text.TextTrimming != TextTrimming.None) continue; // an ellipsis is meant there; the tooltip has it all
            var whole = Whole(text);
            if (whole.Width > text.Bounds.Width + 0.5 || whole.Height > text.Bounds.Height + 0.5)
                problems.Add($"«{shown}» needs {whole.Width:0}×{whole.Height:0}, has {text.Bounds.Width:0}×{text.Bounds.Height:0}");
            var box = text.GetVisualAncestors().TakeWhile(a => a is not ScrollViewer).OfType<Border>()
                .FirstOrDefault(b => b.Classes.Contains("Card") || b.Classes.Contains("OptionGroup"));
            if (box is not null && !InWindow(window, box).Inflate(0.5).Contains(InWindow(window, text)))
                problems.Add($"«{shown}» sticks out of its {(box.Classes.Contains("Card") ? "card" : "group")}");
        }
        return problems;
    }

    /// <summary>The text of <paramref name="text"/>, also when it is made of runs.</summary>
    private static string Shown(TextBlock text) =>
        !string.IsNullOrEmpty(text.Text) ? text.Text
        : text.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : "";

    /// <summary>
    /// The size <paramref name="text"/> needs to show all of it, at its width when it wraps: from the text's own layout,
    /// as it is drawn (a copy out of the window can pick other fallback fonts for ■ or →).
    /// </summary>
    public static Size Whole(TextBlock text)
    {
        var layout = text.TextLayout;
        return new Size(layout.Width + text.Padding.Left + text.Padding.Right, layout.Height + text.Padding.Top + text.Padding.Bottom);
    }
}
