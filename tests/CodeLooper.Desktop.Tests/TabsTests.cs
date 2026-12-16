using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using CodeLooper.Analysis;
using CodeLooper.Desktop.Controls;
using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Localization;
using CodeLooper.Looper;
using static CodeLooper.Desktop.Tests.TestWindow;

namespace CodeLooper.Desktop.Tests;

/// <summary>The tabs at the bottom of the main window and the tuner, on fake devices.</summary>
public sealed class TabsTests : IDisposable
{
    private readonly string _language = L.Language;

    public void Dispose() => L.SetLanguage(_language);

    public static TheoryData<string> Languages => [.. L.Languages.Select(l => l.Code)];

    private static TabItem Tab(Looper looper, int index)
    {
        var tab = looper.Window.Tabs.Items.OfType<TabItem>().ElementAt(index);
        looper.Click(tab);
        Assert.True(tab.IsSelected);
        return tab;
    }

    // ------------------------------------------------------------------ audio

    [AvaloniaFact]
    public void Restart_audio_brings_back_a_lost_device()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        var lost = looper.Audio;
        lost.Fail(L.T("audio.deviceLost"));
        Assert.Equal(StatusLevel.Error, vm.AudioLevel);

        Tab(looper, 3);
        Assert.Equal(L.T("audio.error"), Find<TextBlock>(looper.Window, "AudioTabStatus").Text);
        looper.Click(Find<Button>(looper.Window, "RestartAudio"));
        Assert.NotSame(lost, looper.Audio);
        Assert.True(looper.Audio.IsRunning);
        Assert.False(lost.IsRunning);
        Assert.Equal(StatusLevel.Ok, vm.AudioLevel);
        Assert.Equal(vm.Tracks.Count, vm.Host.Engine!.Tracks.Count);

        // the looper plays on the new stream
        looper.Press(Key.Space, PhysicalKey.Space);
        Assert.Equal(TrackState.Recording, vm.Host.Engine.Tracks[0].State);
    }

    // ------------------------------------------------------------------ footswitch and MIDI

    [AvaloniaFact]
    public void Bindings_can_be_removed_and_the_standard_scheme_comes_back()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        Tab(looper, 0);
        var list = Find<ListBox>(looper.Window, "Bindings");
        int standard = vm.Bindings.Count;
        Assert.True(standard >= 2);
        Assert.Equal(standard, list.GetVisualDescendants().OfType<ListBoxItem>().Count());

        // a click selects a row; the Mac's delete key (Back) removes it, and does not clear a track
        var engine = vm.Host.Engine!;
        int length = engine.SampleRate;
        engine.Post(CommandType.LoadTrack, 0, new TrackLoad(new float[length], length, true, 1f, 0f, false));
        engine.Post(CommandType.Play, 0);
        looper.Run();
        var second = list.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(1);
        looper.Click(second);
        Assert.Same(vm.Bindings[1], vm.SelectedBinding);
        var removed = vm.Bindings[1];
        looper.Press(Key.Back, PhysicalKey.Backspace);
        Assert.Equal(standard - 1, vm.Bindings.Count);
        Assert.DoesNotContain(removed, vm.Bindings);
        Assert.Equal(TrackState.Playing, engine.Tracks[0].State);

        looper.Click(Find<Button>(looper.Window, "StandardScheme"));
        Assert.Equal(standard, vm.Bindings.Count);
    }

    [AvaloniaFact]
    public void Learning_waits_for_a_button_and_can_be_cancelled()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        Tab(looper, 0);
        Assert.False(vm.IsLearning);
        looper.Click(Find<Button>(looper.Window, "Learn"));
        Assert.True(vm.IsLearning);
        Assert.False(string.IsNullOrEmpty(Find<TextBlock>(looper.Window, "LearnStatus").Text));
        var cancel = Find<StackPanel>(looper.Window, "NewBinding").GetVisualDescendants().OfType<Button>()
            .Single(b => Equals(b.Content, L.T("common.cancel")));
        Assert.True(cancel.IsEffectivelyVisible);
        looper.Click(cancel);
        Assert.False(vm.IsLearning);
        Assert.False(cancel.IsEffectivelyVisible);
    }

    // ------------------------------------------------------------------ timing

    [AvaloniaFact]
    public void The_timing_tab_shows_the_takes()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        Tab(looper, 1);
        var empty = looper.Window.Tabs.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == L.T("timing.empty"));
        Assert.True(empty.IsEffectivelyVisible);

        vm.ShowTimingDemo();
        looper.Run();
        Assert.False(empty.IsEffectivelyVisible);
        var list = Find<ListBox>(looper.Window, "TimingList");
        Assert.Equal(vm.TimingItems.Count, list.GetVisualDescendants().OfType<ListBoxItem>().Count());
        Assert.NotNull(vm.SelectedTiming);
        var plot = Find<TimingPlot>(looper.Window, "TimingPlot");
        Assert.Same(vm.SelectedTiming!.Notes, plot.Notes);
        Assert.True(plot.Bounds.Height >= 90);
        Assert.Contains(Find<StackPanel>(looper.Window, "TimingSummary").GetVisualDescendants().OfType<TextBlock>(),
                        t => t.Text == vm.SelectedTiming.SpreadText);

        // another take, by a click
        var other = list.GetVisualDescendants().OfType<ListBoxItem>().Last();
        looper.Click(other);
        Assert.Same(vm.TimingItems[^1], vm.SelectedTiming);
        Assert.Same(vm.SelectedTiming!.Notes, plot.Notes);
    }

    // ------------------------------------------------------------------ MIDI monitor, log, keys

    [AvaloniaFact]
    public void The_MIDI_monitor_and_the_log_show_their_lines()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        Tab(looper, 4);
        Assert.NotEmpty(vm.AppLog); // the audio start
        Assert.Equal(vm.AppLog.Count, Find<ListBox>(looper.Window, "AppLog").GetVisualDescendants().OfType<ListBoxItem>().Count());

        Tab(looper, 2);
        vm.MidiLog.Add("CODE → CC 75 = 127");
        looper.Run();
        var monitor = Find<ListBox>(looper.Window, "MidiLog");
        Assert.Single(monitor.GetVisualDescendants().OfType<ListBoxItem>());
        var clear = monitor.GetVisualParent()!.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, L.T("common.clear")));
        looper.Click(clear);
        Assert.Empty(vm.MidiLog);
    }

    [AvaloniaFact]
    public void The_keys_tab_names_the_keys_of_this_platform()
    {
        using var looper = new Looper("en");
        Tab(looper, 5);
        string keys = string.Join("\n", Find<Avalonia.Controls.Primitives.UniformGrid>(looper.Window, "KeyList").Children.OfType<TextBlock>()
            .Select(t => string.Concat(t.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text))));
        Assert.Contains(L.T("keys.tuner"), keys);
        Assert.DoesNotContain(L.T("keys.editor"), keys); // E comes with the preset editor
        if (OperatingSystem.IsMacOS())
        {
            Assert.Contains("Cmd+Z", keys);
            Assert.DoesNotContain("Ctrl", keys);
        }
        else
        {
            Assert.Contains("Ctrl+Z", keys);
        }
    }

    // ------------------------------------------------------------------ the tuner

    [AvaloniaFact]
    public void T_opens_the_tuner_over_the_tracks_and_Escape_closes_it()
    {
        using var looper = new Looper("en");
        var tuner = Find<Border>(looper.Window, "Tuner");
        Assert.False(tuner.IsEffectivelyVisible);
        looper.Press(Key.T, PhysicalKey.T);
        Assert.True(looper.Vm.Tuner.IsOpen);
        Assert.True(tuner.IsEffectivelyVisible);
        var tracks = looper.Window.TracksList;
        Assert.True(InWindow(looper.Window, tuner).Contains(InWindow(looper.Window, tracks).Deflate(12)));
        Assert.Equal(L.T("tuner.play"), looper.Vm.Tuner.StatusText);

        looper.Press(Key.Escape, PhysicalKey.Escape);
        Assert.False(looper.Vm.Tuner.IsOpen);
        Assert.False(tuner.IsEffectivelyVisible);

        // the button at the top, twice
        var button = Find<Button>(looper.Window, "TunerButton");
        looper.Click(button);
        Assert.True(looper.Vm.Tuner.IsOpen);
        looper.Click(button);
        Assert.False(looper.Vm.Tuner.IsOpen);

        // Cmd+T is not the tuner
        looper.Press(Key.T, PhysicalKey.T, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
        Assert.False(looper.Vm.Tuner.IsOpen);
    }

    /// <summary>
    /// A plucked A string 10 cents flat, made up, through the fake audio into the looper's input: the tuner reads it
    /// the way it reads the guitar.
    /// </summary>
    [AvaloniaFact]
    public void The_tuner_reads_a_string_from_the_input()
    {
        using var looper = new Looper("en");
        var vm = looper.Vm;
        vm.Tuner.Open();
        double hz = Tuner.NoteFrequency(45, 440) * Math.Pow(2, -10.0 / 1200);
        int fs = looper.Audio.SampleRate;
        float Pluck(long frame)
        {
            double t = frame / (double)fs;
            return (float)(0.4 * Math.Exp(-t * 0.4) * (Math.Sin(2 * Math.PI * hz * t) + 0.3 * Math.Sin(4 * Math.PI * hz * t)));
        }
        for (int i = 0; i < 40; i++)
        {
            looper.Run(2, Pluck);
            Thread.Sleep(36); // the tuner reads about 30 times a second
        }
        var tuner = vm.Tuner;
        Assert.Equal("A", tuner.NoteText);
        Assert.Equal("2", tuner.OctaveText);
        Assert.Contains(L.F("tuner.string", 5), tuner.DetailText);
        Assert.InRange(tuner.Cents, -12.5, -7.5);
        Assert.Equal(L.T("tuner.flat"), tuner.StatusText);
        Assert.Equal(Tone.Accent, tuner.StatusTone);
        Assert.True(tuner.Strings[1].IsActive);

        var meter = Find<TunerMeter>(looper.Window, "TunerMeter");
        Assert.Equal(tuner.Cents, meter.Cents);
        meter.Advance(1);
        Assert.InRange(meter.Shown, tuner.Cents - 0.5, tuner.Cents + 0.5);
    }

    [AvaloniaFact]
    public void The_strings_show_which_is_played_and_which_are_done()
    {
        using var looper = new Looper("en");
        looper.Vm.Tuner.ShowDemo();
        looper.Run();
        var boxes = Find<ItemsControl>(looper.Window, "TunerStrings").GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("TunerString")).ToList();
        Assert.Equal(6, boxes.Count);
        Assert.Contains("Ticked", boxes[0].Classes);   // the low E done
        Assert.Contains("Active", boxes[1].Classes);   // the A played now
        Assert.DoesNotContain("Ticked", boxes[1].Classes);
        var tick = boxes[0].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("Tick"));
        Assert.True(tick.IsEffectivelyVisible);
        Assert.False(boxes[1].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("Tick")).IsEffectivelyVisible);

        // seven strings
        var tuner = looper.Vm.Tuner;
        tuner.TuningIndex = tuner.TuningOptions.ToList().FindIndex(o => o.Tuning.Id == "sevenString");
        looper.Run();
        Assert.Equal(7, Find<ItemsControl>(looper.Window, "TunerStrings").GetVisualDescendants().OfType<Border>()
            .Count(b => b.Classes.Contains("TunerString")));
    }

    // ------------------------------------------------------------------ languages

    /// <summary>Every tab, with made-up takes on the timing tab, in every language: no text cut, the headers on one row.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void Every_tab_fits_in_every_language(string code)
    {
        using var looper = new Looper(code);
        var window = looper.Window;
        DemoData.PlaySilentLoops(looper.Vm);
        looper.Vm.ShowTimingDemo();
        looper.Run();

        var problems = new List<string>();
        var headers = window.Tabs.Items.OfType<TabItem>().ToList();
        if (headers.Select(h => InWindow(window, h).Top).Distinct().Count() > 1) problems.Add("the tab headers take two rows");
        for (int i = 0; i < headers.Count; i++)
        {
            looper.Click(headers[i]);
            var content = window.Tabs.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
                .Single(p => p.Name == "PART_SelectedContentHost");
            problems.AddRange(TextProblems(window, content).Select(p => $"{headers[i].Header}: {p}"));
            problems.AddRange(TextProblems(window, headers[i]).Select(p => $"header: {p}"));
        }
        Assert.True(problems.Count == 0, $"{code}:\n" + string.Join("\n", problems.Distinct()));
    }

    /// <summary>The tuner with a reading, in every tuning list position that matters and every language.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void The_tuner_fits_in_every_language(string code)
    {
        using var looper = new Looper(code);
        var window = looper.Window;
        var tuner = looper.Vm.Tuner;
        var problems = new List<string>();
        foreach (var id in new[] { "standard", "chromatic", "sevenString" })
        {
            tuner.TuningIndex = tuner.TuningOptions.ToList().FindIndex(o => o.Tuning.Id == id);
            tuner.ShowDemo();
            looper.Run();
            var card = Find<Border>(window, "Tuner");
            problems.AddRange(TextProblems(window, card).Select(p => $"{id}: {p}"));
            foreach (var part in new[] { "TunerMeter", "TunerStrings", "TunerDetail" })
            {
                var c = FindAll<Avalonia.Controls.Control>(card, part).Single();
                if (c.IsEffectivelyVisible && !InWindow(window, card).Contains(InWindow(window, c)))
                    problems.Add($"{id}: {part} sticks out of the tuner");
            }
        }
        Assert.True(problems.Count == 0, $"{code}:\n" + string.Join("\n", problems.Distinct()));
    }
}
