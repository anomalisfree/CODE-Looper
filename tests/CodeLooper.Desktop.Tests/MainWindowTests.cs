using System.Buffers.Binary;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CodeLooper.Desktop.Controls;
using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Desktop.Themes;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Settings;

namespace CodeLooper.Desktop.Tests;

/// <summary>The main window drawn without a screen, on fake devices and sandbox settings (nothing is saved).</summary>
public sealed class MainWindowTests : IDisposable
{
    private readonly string _language = L.Language;

    public void Dispose() => L.SetLanguage(_language);

    public static TheoryData<string> Languages => [.. L.Languages.Select(l => l.Code)];

    /// <summary>The window open on fake devices, the audio started; disposing closes it.</summary>
    private sealed class Looper : IDisposable
    {
        public MainWindow Window { get; }
        public MainViewModel Vm { get; }
        public FakePlatform Platform { get; } = new();
        public FakeDialogs Dialogs { get; } = new();

        public Looper(string language)
        {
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
        public void Run(int blocks = 3)
        {
            Audio.Pump(blocks);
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

        public void Click(Visual visual, Point? at = null)
        {
            var point = visual.TranslatePoint(at ?? new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), Window)!.Value;
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
            Run();
        }

        public void Dispose()
        {
            Window.Close();
            Vm.Dispose();
        }
    }

    private static T Find<T>(Visual root, string automationId) where T : Avalonia.Controls.Control =>
        FindAll<T>(root, automationId).Single();

    private static IEnumerable<T> FindAll<T>(Visual root, string automationId) where T : Avalonia.Controls.Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => AutomationProperties.GetAutomationId(c) == automationId);

    private static Rect InWindow(Window window, Visual visual) =>
        new(visual.TranslatePoint(default, window) ?? default, visual.Bounds.Size);

    /// <summary>A track with a two-second loop of silence, playing.</summary>
    private static void LoadLoop(Looper looper, int track)
    {
        var engine = looper.Vm.Host.Engine!;
        int length = engine.SampleRate * 2;
        engine.Post(CommandType.LoadTrack, track, new TrackLoad(new float[length], length, true, 1f, 0f, false));
        engine.Post(CommandType.Play, track);
        looper.Run();
    }

    // ------------------------------------------------------------------ status

    [AvaloniaFact]
    public void Status_shows_the_audio_and_the_amp()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        Assert.True(looper.Audio.IsRunning);
        Assert.Equal(StatusLevel.Ok, vm.AudioLevel);
        Assert.Contains("48", vm.AudioStatus);
        Assert.Contains("Test input", vm.AudioDetails);
        // a sandbox run leaves the amp alone
        Assert.Equal(StatusLevel.Error, vm.AmpLevel);
        Assert.Equal(L.T("code.notConnected"), vm.AmpStatus);

        looper.Audio.Underruns = 1;
        vm.Tick();
        Thread.Sleep(600);
        vm.Tick();
        Assert.Equal(StatusLevel.Warning, vm.AudioLevel);
    }

    [AvaloniaFact]
    public void A_lost_device_shows_the_error_and_the_audio_stays_off()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        var audio = looper.Audio;
        audio.Fail(L.T("audio.deviceLost")); // the Mac driver's watch: the callbacks stopped
        Assert.Equal(StatusLevel.Error, vm.AudioLevel);
        Assert.Equal(L.T("audio.error"), vm.AudioStatus);
        Assert.Equal(L.T("audio.deviceLost"), vm.AudioDetails);

        Thread.Sleep(600);
        vm.Tick(); // nothing reopens the audio by itself: the player restarts it
        Assert.Same(audio, looper.Platform.Audio);
        Assert.False(audio.IsRunning);
        Assert.Equal(StatusLevel.Error, vm.AudioLevel);
    }

    // ------------------------------------------------------------------ tracks

    [AvaloniaFact]
    public void Tracks_show_their_state()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        var cards = FindAll<Border>(looper.Window, "Track").ToList();
        Assert.Equal(vm.Tracks.Count, cards.Count);
        Assert.Contains("Selected", cards[0].Classes);
        Assert.DoesNotContain("Selected", cards[1].Classes);
        Assert.Equal(L.T("state.empty"), vm.Tracks[1].StateText);

        LoadLoop(looper, 1);
        Assert.Equal(TrackState.Playing, vm.Host.Engine!.Tracks[1].State);
        Assert.Equal(Tone.Playing, vm.Tracks[1].StateTone);
        Assert.Equal(L.T("state.playing"), vm.Tracks[1].StateText);
        var ring = cards[1].GetVisualDescendants().OfType<LoopRing>().Single();
        Assert.Same(StateBrushes.ToneBrush(Tone.Playing), ring.Color);
        Assert.True(ring.Bounds.Width > 60 && ring.Bounds.Height > 60, $"the ring is {ring.Bounds.Size}");
    }

    [AvaloniaFact]
    public void A_click_on_a_track_card_selects_it()
    {
        using var looper = new Looper("en");
        var card = FindAll<Border>(looper.Window, "Track").ElementAt(2);
        var header = Find<DockPanel>(card, "TrackHeader");
        looper.Click(header, new Point(header.Bounds.Width - 4, header.Bounds.Height / 2));
        Assert.Equal(2, looper.Vm.Host.SelectedTrack);
        Assert.True(looper.Vm.Tracks[2].IsSelected);
        Assert.Contains("Selected", card.Classes);

        // a click on a button of a card is the button's: the selection stays
        var stop = FindAll<Border>(looper.Window, "Track").First().GetVisualDescendants().OfType<Button>()
            .First(b => Equals(b.Content, "■"));
        looper.Click(stop);
        Assert.Equal(2, looper.Vm.Host.SelectedTrack);
    }

    // ------------------------------------------------------------------ keys

    [AvaloniaFact]
    public void Keys_drive_the_looper_as_in_the_WPF_app()
    {
        using var looper = new Looper("en");
        var host = looper.Vm.Host;
        var engine = host.Engine!;

        looper.Press(Key.D3, PhysicalKey.Digit3);
        Assert.Equal(2, host.SelectedTrack);
        Assert.True(looper.Vm.Tracks[2].IsSelected);
        looper.Press(Key.Right, PhysicalKey.ArrowRight);
        Assert.Equal(3, host.SelectedTrack);
        looper.Press(Key.Tab, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Equal(2, host.SelectedTrack);
        looper.Press(Key.NumPad1, PhysicalKey.NumPad1);
        Assert.Equal(0, host.SelectedTrack);

        // Shift+digit records that track without selecting it
        looper.Press(Key.D2, PhysicalKey.Digit2, RawInputModifiers.Shift);
        Assert.Equal(TrackState.Recording, engine.Tracks[1].State);
        Assert.Equal(0, host.SelectedTrack);
        looper.Press(Key.S, PhysicalKey.S, RawInputModifiers.Shift); // stop all
        Assert.NotEqual(TrackState.Recording, engine.Tracks[1].State);

        // Space records the selected track, then closes the loop and overdubs (REC → OVERDUB → PLAY)
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Recording, engine.Tracks[0].State);
        Assert.Equal(Tone.Recording, looper.Vm.Tracks[0].StateTone);
        looper.Run(10);
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Overdubbing, engine.Tracks[0].State);
        Assert.Equal(Tone.Overdub, looper.Vm.Tracks[0].StateTone);
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Playing, engine.Tracks[0].State);
        Assert.Equal(Tone.Playing, looper.Vm.Tracks[0].StateTone);
        looper.Press(Key.S, PhysicalKey.S);
        Assert.Equal(TrackState.Stopped, engine.Tracks[0].State);

        // Delete clears the selected track, without a question
        looper.Press(Key.Delete, PhysicalKey.Delete);
        Assert.Equal(TrackState.Empty, engine.Tracks[0].State);
        Assert.Empty(looper.Dialogs.Questions);
    }

    [AvaloniaFact]
    public void A_held_key_acts_once()
    {
        using var looper = new Looper("en");
        var engine = looper.Vm.Host.Engine!;
        looper.Press(Key.Space, PhysicalKey.Space, release: false);
        Assert.Equal(TrackState.Recording, engine.Tracks[0].State);
        looper.Run(10);
        // the keyboard's auto-repeat: more key-downs without a key-up
        for (int i = 0; i < 5; i++) looper.Press(Key.Space, PhysicalKey.Space, release: false);
        Assert.Equal(TrackState.Recording, engine.Tracks[0].State);
        looper.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Overdubbing, engine.Tracks[0].State);
    }

    [AvaloniaFact]
    public void The_command_key_saves_and_opens()
    {
        using var looper = new Looper("en");
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        looper.Press(Key.S, PhysicalKey.S, command);
        // nothing recorded: saving says so
        Assert.Equal([L.T("msg.nothingToSave")], looper.Dialogs.Messages);
        looper.Press(Key.O, PhysicalKey.O, command);
        Assert.Equal([L.T("dlg.openSession")], looper.Dialogs.Files);
        // and no looper action: no overdub, no stop
        Assert.All(looper.Vm.Host.Engine!.Tracks, t => Assert.Equal(TrackState.Empty, t.State));
    }

    [AvaloniaFact]
    public void Enter_in_the_tempo_box_sets_the_tempo_and_gives_the_keys_back()
    {
        using var looper = new Looper("en");
        var box = looper.Window.FindControl<TextBox>("BpmBox")!;
        Assert.Equal("120.0", box.Text);
        box.Focus();
        Assert.True(box.IsFocused);
        box.Text = "96,5";
        // keys typed into the box are text, not the looper's
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Empty, looper.Vm.Host.Engine!.Tracks[0].State);
        Assert.Equal(120.0, looper.Vm.Bpm);
        looper.Press(Key.Enter, PhysicalKey.Enter);
        Assert.Equal(96.5, looper.Vm.Bpm);
        Assert.False(box.IsFocused);
        Assert.Equal("96.5", box.Text);

        box.Focus();
        box.Text = "fast";
        looper.Press(Key.Escape, PhysicalKey.Escape);
        Assert.Equal(96.5, looper.Vm.Bpm);
        Assert.False(box.IsFocused);
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Recording, looper.Vm.Host.Engine!.Tracks[0].State);
    }

    // ------------------------------------------------------------------ dialogs

    [AvaloniaFact]
    public async Task Clear_all_asks_first_when_there_is_a_loop()
    {
        using var looper = new Looper("en");
        var engine = looper.Vm.Host.Engine!;
        await looper.Vm.ClearAllCommand.ExecuteAsync(null);
        Assert.Empty(looper.Dialogs.Questions);

        LoadLoop(looper, 0);
        looper.Dialogs.Answer = false;
        await looper.Vm.ClearAllCommand.ExecuteAsync(null);
        looper.Run();
        Assert.Equal([L.T("ask.clearAll")], looper.Dialogs.Questions);
        Assert.Equal(TrackState.Playing, engine.Tracks[0].State);

        looper.Dialogs.Answer = true;
        await looper.Vm.ClearAllCommand.ExecuteAsync(null);
        looper.Run();
        Assert.Equal(TrackState.Empty, engine.Tracks[0].State);
    }

    [AvaloniaFact]
    public async Task Messages_and_questions_open_over_the_window()
    {
        using var looper = new Looper("en");
        var dialogs = new AvaloniaDialogs(() => looper.Window);
        var answer = dialogs.Ask(L.T("ask.clearAll"));
        Dispatcher.UIThread.RunJobs();
        var message = Assert.Single(looper.Window.OwnedWindows);
        Assert.Contains(message.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == L.T("ask.clearAll"));
        var no = Find<Button>(message, "MessageNo");
        Assert.Equal(L.T("common.no"), no.Content);
        Assert.Equal(L.T("common.yes"), Find<Button>(message, "MessageYes").Content);
        no.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(await answer);

        var ok = dialogs.Message("Saved", error: true);
        Dispatcher.UIThread.RunJobs();
        message = Assert.Single(looper.Window.OwnedWindows);
        Find<Button>(message, "MessageOk").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        await ok;
        Assert.Empty(looper.Window.OwnedWindows);
    }

    // ------------------------------------------------------------------ the CODE panel

    [AvaloniaFact]
    public void The_CODE_panel_shows_the_preset()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        var effects = Find<ItemsControl>(looper.Window, "AmpEffects");
        Assert.False(vm.AmpConnected);
        Assert.False(effects.IsEnabled);

        vm.ShowAmpDemo(DemoData.Presets(), 3);
        looper.Run();
        Assert.Equal("04", vm.PresetNumber);
        Assert.Equal("JCM800 Lead", vm.PresetName);
        Assert.Equal(StatusLevel.Ok, vm.AmpLevel);
        var bars = Find<ItemsControl>(looper.Window, "AmpKnobs").GetVisualDescendants().OfType<FractionBar>().ToList();
        Assert.Equal(vm.Knobs.Count, bars.Count);
        Assert.Contains(bars, b => b.Fraction > 0.5);
        Assert.True(effects.IsEnabled);
        Assert.Equal(vm.FxBlocks.Count, effects.GetVisualDescendants().OfType<ToggleButton>().Count());
        var list = Find<DockPanel>(looper.Window, "AmpPresetList").GetVisualDescendants().OfType<ComboBox>().Single();
        Assert.Equal(3, list.SelectedIndex);
    }

    // ------------------------------------------------------------------ languages and layout

    [AvaloniaFact]
    public void Texts_follow_the_language()
    {
        using var looper = new Looper("en");
        var (window, vm) = (looper.Window, looper.Vm);
        var language = Find<ComboBox>(window, "Language");
        Assert.Equal(L.Languages.Count, language.ItemCount);
        Assert.Equal(L.T("main.languageTip"), ToolTip.GetTip(language));
        string englishTip = L.T("main.languageTip"), englishAmp = vm.AmpStatus;
        var open = Find<Button>(window, "Open");
        Assert.Equal("Open", open.Content);

        vm.SelectedLanguage = L.Languages.Single(l => l.Code == "ru");
        Assert.Equal("ru", L.Language);
        Assert.NotEqual(englishTip, ToolTip.GetTip(language));
        Assert.Equal(L.T("main.languageTip"), ToolTip.GetTip(language));
        Assert.NotEqual(englishAmp, vm.AmpStatus);
        Assert.Equal(L.T("code.notConnected"), vm.AmpStatus);
        Assert.Equal(L.T("main.open"), open.Content);
    }

    [AvaloniaFact]
    public void Switching_the_language_keeps_the_track_presets()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        vm.ShowAmpDemo(DemoData.Presets(), 3);
        vm.Tracks[0].PresetKey = 3;
        vm.Tracks[2].PresetKey = 0;
        looper.Run();
        string before = string.Join(",", vm.Tracks.Select(t => t.PresetKey));
        var combos = FindAll<DockPanel>(looper.Window, "TrackPreset").Select(d => d.GetVisualDescendants().OfType<ComboBox>().Single()).ToList();
        Assert.Equal(3, combos[0].SelectedValue);

        foreach (var code in new[] { "de", "ja", "en" })
        {
            vm.SelectedLanguage = L.Languages.Single(l => l.Code == code);
            looper.Run();
            Assert.Equal(before, string.Join(",", vm.Tracks.Select(t => t.PresetKey)));
            Assert.Equal(3, combos[0].SelectedValue);
            Assert.Equal(0, combos[2].SelectedValue);
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void Header_fits_in_every_language(string code)
    {
        using var looper = new Looper(code);
        var window = looper.Window;
        var status = Find<StackPanel>(window, "Status");
        var open = Find<Button>(window, "Open");
        Assert.True(InWindow(window, status).Right <= InWindow(window, open).Left,
                    $"{code}: the status runs into the buttons");
        foreach (var text in status.GetVisualDescendants().OfType<TextBlock>())
            Assert.True(Whole(text).Width <= text.Bounds.Width + 0.5, $"{code}: «{text.Text}» is cut");
    }

    /// <summary>
    /// The whole window with loops and the CODE panel filled: no text is cut, nothing sticks out of its card, and the
    /// transport keeps its two rows, also while the performance recording has run for an hour.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void The_window_fits_in_every_language(string code)
    {
        using var looper = new Looper(code);
        var (window, vm) = (looper.Window, looper.Vm);
        DemoData.PlaySilentLoops(vm);
        vm.ShowAmpDemo(DemoData.Presets(), 3);
        vm.ShowOfferDemo();
        looper.Run(5);

        Assert.Equal("transport rows: 2, while recording: 2\n", Snapshots.Report(window, vm));
        var problems = new List<string>();
        foreach (var text in window.GetVisualDescendants().OfType<TextBlock>())
        {
            if (!text.IsEffectivelyVisible || string.IsNullOrEmpty(text.Text) || text.Bounds.Width <= 0) continue;
            // Avalonia cuts a text at its line unless told not to: the accents of capitals (Ó) rise above it
            if (text.ClipToBounds) problems.Add($"«{text.Text}» loses what rises above its line");
            if (text.TextTrimming != TextTrimming.None) continue; // an ellipsis is meant there; the tooltip has it all
            var whole = Whole(text);
            if (whole.Width > text.Bounds.Width + 0.5 || whole.Height > text.Bounds.Height + 0.5)
                problems.Add($"«{text.Text}» needs {whole.Width:0}×{whole.Height:0}, has {text.Bounds.Width:0}×{text.Bounds.Height:0}");
            // inside its card or group (the CODE panel scrolls instead)
            var box = text.GetVisualAncestors().TakeWhile(a => a is not ScrollViewer).OfType<Border>()
                .FirstOrDefault(b => b.Classes.Contains("Card") || b.Classes.Contains("OptionGroup"));
            if (box is not null && !InWindow(window, box).Inflate(0.5).Contains(InWindow(window, text)))
                problems.Add($"«{text.Text}» sticks out of its {(box.Classes.Contains("Card") ? "card" : "group")}");
        }
        foreach (var card in FindAll<Border>(window, "Track"))
        {
            var preset = Find<DockPanel>(card, "TrackPreset");
            if (InWindow(window, preset).Bottom > InWindow(window, card).Bottom - card.Padding.Bottom + 0.5)
                problems.Add("a track's preset row is cut off");
        }
        var transport = Find<Border>(window, "Transport");
        foreach (var part in window.TransportPanel.Children)
            if (InWindow(window, part).Right > InWindow(window, transport).Right - transport.Padding.Right + 0.5)
                problems.Add($"a part of the transport sticks out on the right: {part.GetType().Name} {AutomationProperties.GetAutomationId(part)}");
        Assert.True(problems.Count == 0, $"{code}:\n" + string.Join("\n", problems.Distinct()));
    }

    /// <summary>
    /// The size <paramref name="text"/> needs to show all of it, at its width when it wraps: from the text's own layout,
    /// as it is drawn (a copy out of the window can pick other fallback fonts for ■ or →).
    /// </summary>
    private static Size Whole(TextBlock text)
    {
        var layout = text.TextLayout;
        return new Size(layout.Width + text.Padding.Left + text.Padding.Right, layout.Height + text.Padding.Top + text.Padding.Bottom);
    }

    // ------------------------------------------------------------------ pictures

    [AvaloniaFact]
    public void Pictures_show_the_whole_window_on_the_theme_background()
    {
        using var looper = new Looper("en");
        var window = looper.Window;
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using (var pixels = frame.Lock())
        {
            uint corner = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address);
            Assert.Equal(0x111111u, corner & 0xFFFFFFu);   // the theme's background, in either byte order
        }

        string path = Path.Combine(Path.GetTempPath(), $"codelooper-{Guid.NewGuid():N}.png");
        try
        {
            Snapshots.Save(window.Picture, path, 2);
            byte[] png = File.ReadAllBytes(path);
            Assert.Equal(1440 * 2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
            Assert.Equal(920 * 2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
