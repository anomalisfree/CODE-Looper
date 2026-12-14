using CodeLooper.Analysis;
using CodeLooper.Control;
using CodeLooper.Looper;
using CodeLooper.Midi;
using CodeLooper.Settings;
using Xunit.Abstractions;

namespace CodeLooper.Tests;

public class SmartLoopTests
{
    private const int Fs = Rig.Fs;
    private readonly ITestOutputHelper _out;
    public SmartLoopTests(ITestOutputHelper output) => _out = output;

    private static readonly (double t, double f)[] Riff =
    {
        (0.00, 82.4), (0.25, 98.0), (0.50, 110.0), (0.875, 82.4), (1.00, 123.5), (1.25, 110.0), (1.50, 146.8), (1.75, 98.0),
    };

    private static float Heard(Rig rig, long t) => rig.Heard.TryGetValue(t, out var v) ? v : 0f;

    [Fact]
    public void Smart_loop_cut_from_the_input_history_plays_on_in_time_with_the_player()
    {
        using var rig = new Rig();
        var e = rig.Engine;
        // The player plays the riff from 1.30 s, twice and a bit; record is pressed at 1.25 s and closed at 5.72 s.
        var take = new Take(8, seed: 11);
        take.Play(1.30, 2.0, Riff, times: 2, partial: 0.3);
        long tStart = (long)(1.25 * Fs), tEnd = (long)(5.72 * Fs);
        rig.Source = t => t >= 0 && t < tEnd && t < take.Audio.Length ? take.Audio[t] : 0f;
        rig.At(tStart, CommandType.RecPlay);
        rig.RunUntil(tEnd + rig.Lin + 2 * Rig.Block);   // the input up to the press has arrived

        var tr = e.Tracks[0];
        Assert.Equal(TrackState.Recording, tr.State);
        Assert.True(e.HistoryEnd >= tEnd);
        int pre = Fs / 4;
        long from = tStart - pre;
        var x = new float[tEnd - from];
        Assert.True(e.ReadHistory(from, x));
        // the history holds exactly what was played, at its musical time
        for (int i = 0; i < x.Length; i += 997) Assert.Equal(take.Audio[from + i], x[i]);

        var m = LoopFinder.FindInTake(x, Fs, pre);
        Assert.NotNull(m);
        _out.WriteLine($"start {(from + m!.Start) / (double)Fs:F4} s, length {m.Length / (double)Fs:F4} s, beats {m.Beats}");
        var loop = LoopFinder.Render(x, m.Start, m.Length, Fs);
        long anchor = from + m.Start;
        e.Post(CommandType.LoadTrack, 0, new TrackLoad(loop, m.Length, true, 1f, 0f, false,
            Anchor: anchor, Play: true, Beats: m.Beats, ReplacesRecordingFrom: tr.LoopAnchor));
        long loadedAt = e.Now;
        rig.RunUntil(loadedAt + 5 * Fs);

        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(m.Length, tr.Length);
        Assert.Equal(m.Length, e.CycleLength);
        Assert.Equal(anchor, e.CycleAnchor);
        Assert.Equal(m.Beats, e.BeatsPerCycle);

        // After the press the loop goes on with the phrase: what is heard at t is what was played one phrase earlier
        // (away from the crossfaded joint).
        int len = m.Length, xf = Fs / 50;
        double maxDiff = 0;
        int compared = 0;
        for (long t = loadedAt + rig.Lout + Fs / 10; t < loadedAt + 4 * Fs; t++)
        {
            long pos = (t - anchor) % len;
            if (pos >= len - xf - 1) continue;
            long src = anchor + pos;  // within the cut repetition
            maxDiff = Math.Max(maxDiff, Math.Abs(Heard(rig, t) - take.Audio[src]));
            compared++;
        }
        _out.WriteLine($"compared {compared} samples, max diff {maxDiff:E2}");
        Assert.True(compared > 3 * Fs);
        Assert.True(maxDiff < 1e-4, $"max diff {maxDiff}");

        // and the loop's own start lands where the player started the phrase again
        int next = take.PhraseStarts.First(p => p > anchor + Fs);
        Assert.InRange(anchor + len - next, -(int)(0.012 * Fs), 0);
    }

    [Fact]
    public void A_smart_load_for_a_take_that_has_ended_meanwhile_is_ignored()
    {
        using var rig = new Rig();
        var e = rig.Engine;
        rig.At(Fs, CommandType.RecPlay);
        rig.At(3 * Fs, CommandType.RecPlay); // closed the ordinary way
        rig.RunUntil(4 * Fs);
        var tr = e.Tracks[0];
        int before = tr.Length;
        e.Post(CommandType.LoadTrack, 0, new TrackLoad(new float[Fs], Fs, true, 1f, 0f, false,
            Anchor: Fs, Play: true, ReplacesRecordingFrom: Fs));
        rig.RunUntil(5 * Fs);
        Assert.Equal(before, tr.Length);
    }

    [Fact]
    public void A_loaded_loop_can_go_straight_into_overdub_and_a_later_take_gets_the_full_capacity_back()
    {
        using var rig = new Rig();
        var e = rig.Engine;
        rig.At(Fs, CommandType.RecPlay);
        rig.RunUntil(2 * Fs);
        var tr = e.Tracks[0];
        e.Post(CommandType.LoadTrack, 0, new TrackLoad(new float[Fs / 2], Fs / 2, true, 1f, 0f, false,
            Anchor: Fs, Play: true, Overdub: true, ReplacesRecordingFrom: tr.LoopAnchor));
        rig.RunUntil(3 * Fs);
        Assert.Equal(TrackState.Overdubbing, tr.State);
        Assert.Equal(Fs / 2, tr.Length);

        rig.At(e.Now, CommandType.Clear);
        rig.RunUntil(e.Now + Fs / 2);
        Assert.Equal(TrackState.Empty, tr.State);
        // a new take on the same track, longer than the loaded loop was
        long t0 = e.Now + Fs / 10;
        rig.At(t0, CommandType.RecPlay);
        rig.At(t0 + 3 * Fs, CommandType.RecPlay);
        rig.RunUntil(t0 + 4 * Fs);
        Assert.Equal(3 * Fs, tr.Length);
    }
}

public class SmartGridSwapTests
{
    private const int Fs = Rig.Fs;
    private readonly ITestOutputHelper _out;
    public SmartGridSwapTests(ITestOutputHelper output) => _out = output;

    private static readonly (double t, double f)[] OneBarRiff =
    {
        (0.00, 82.4), (0.25, 98.0), (0.50, 110.0), (0.875, 82.4), (1.00, 123.5), (1.25, 110.0), (1.50, 146.8), (1.75, 98.0),
    };

    private static float Heard(Rig rig, long t) => rig.Heard.TryGetValue(t, out var v) ? v : 0f;

    /// <summary>
    /// 120 BPM, 4/4 (a bar is 2 s), no count-in. The riff is played 3 times from 1 s; record is pressed at 1 s and
    /// closed at 7 s, so the press makes a 3-bar loop that plays at once. Returns the engine state after the press.
    /// </summary>
    private static (Rig rig, Take take, long t0, long tEnd) ThreeBars(RecordFlow flow)
    {
        var rig = new Rig();
        var e = rig.Engine;
        e.Flow = flow;
        e.FixedTempo = true;
        e.Bpm = 120;
        e.Metronome.BeatsPerBar = 4;
        e.CountIn = false;
        var take = new Take(12, seed: 41);
        take.Play(1.0, 2.0, OneBarRiff, times: 3, jitterMs: 4);
        long t0 = Fs, tEnd = 7 * Fs;
        rig.Source = t => t >= 0 && t < tEnd && t < take.Audio.Length ? take.Audio[t] : 0f;
        rig.At(t0, CommandType.RecPlay);
        rig.At(tEnd, CommandType.RecPlay);
        rig.RunUntil(tEnd + rig.Lin + 2 * Rig.Block);
        return (rig, take, t0, tEnd);
    }

    private static TrackLoad Trim(Rig rig, long t0, long tEnd, out SmartCut cut, out long anchor)
    {
        var e = rig.Engine;
        int pre = Fs / 4;
        long from = t0 - pre;
        var x = new float[tEnd - from];
        Assert.True(e.ReadHistory(from, x));
        cut = SmartCutPlanner.Plan(x, Fs, pre, e.BarLength, 4, definesCycle: true);
        Assert.Equal(SmartCutResult.Loop, cut.Result);
        anchor = from + cut.Start;
        var tr = e.Tracks[0];
        return new TrackLoad(LoopFinder.Render(x, cut.Start, cut.Length, Fs), cut.Length, true, 1f, 0f, false,
                             Anchor: anchor, Beats: cut.Beats,
                             ReplacesLoopFrom: t0, ReplacesLoopLength: tr.Length, ResetsCycle: true);
    }

    [Fact]
    public void On_the_grid_the_press_closes_the_loop_at_once_and_the_shorter_loop_comes_in_without_a_gap_or_click()
    {
        var (rig, take, t0, tEnd) = ThreeBars(RecordFlow.RecordPlayDub);
        using var _ = rig;
        var e = rig.Engine;
        var tr = e.Tracks[0];
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(6 * Fs, tr.Length);           // the press closed 3 bars right away

        rig.RunUntil(e.Now + Fs / 10);             // the analysis takes a while; the loop plays meanwhile
        var load = Trim(rig, t0, tEnd, out var cut, out long anchor);
        Assert.Equal(1, cut.Units);
        Assert.Equal(t0 + 4 * Fs, anchor);         // the third bar, on the grid
        long swapAt = e.Now;
        e.Post(CommandType.LoadTrack, 0, load);
        rig.RunUntil(swapAt + 3 * Fs);

        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(2 * Fs, tr.Length);
        Assert.Equal(anchor, tr.LoopAnchor);
        Assert.Equal(2 * Fs, e.CycleLength);
        Assert.Equal(4, e.BeatsPerCycle);
        Assert.Equal(0, (e.CycleAnchor - t0) % (2 * Fs)); // the bar grid stays where it was

        // No gap: the loop is heard from the press on, through the swap.
        double minRms = double.MaxValue;
        for (long w = tEnd + Fs / 50; w < swapAt + rig.Lout + Fs / 2; w += Fs / 100)
        {
            double sum = 0;
            for (long t = w; t < w + Fs / 100; t++) sum += Heard(rig, t) * Heard(rig, t);
            minRms = Math.Min(minRms, Math.Sqrt(sum / (Fs / 100)));
        }
        _out.WriteLine($"min 10 ms RMS from the press through the swap: {minRms:F4}");
        Assert.True(minRms > 0.003, $"silence after the press: {minRms}");

        // No click: around the swap no sample-to-sample step is larger than the played audio has anywhere.
        double natural = 0;
        for (int i = (int)t0 + 1; i < tEnd; i++) natural = Math.Max(natural, Math.Abs(take.Audio[i] - take.Audio[i - 1]));
        double step = 0;
        for (long t = swapAt; t < swapAt + 2 * Rig.Block + rig.Lout + Fs / 50; t++)
            step = Math.Max(step, Math.Abs(Heard(rig, t) - Heard(rig, t - 1)));
        _out.WriteLine($"largest step at the swap {step:F4}, in the playing {natural:F4}");
        Assert.True(step <= natural * 1.05, $"step {step} vs {natural}");

        // After the crossfade the new loop plays the third bar, in phase with the grid.
        double maxDiff = 0;
        for (long t = swapAt + 2 * Rig.Block + rig.Lout + Fs / 20; t < swapAt + 2 * Fs; t++)
        {
            long pos = ((t - anchor) % (2 * Fs) + 2 * Fs) % (2 * Fs);
            if (pos >= 2 * Fs - Fs / 50 - 1) continue;     // the loop's own joint
            maxDiff = Math.Max(maxDiff, Math.Abs(Heard(rig, t) - take.Audio[anchor + pos]));
        }
        Assert.True(maxDiff < 1e-4, $"max diff {maxDiff}");
    }

    [Fact]
    public void Swapping_while_overdubbing_keeps_overdubbing_on_the_new_loop()
    {
        var (rig, _, t0, tEnd) = ThreeBars(RecordFlow.RecordDubPlay);
        using var __ = rig;
        var e = rig.Engine;
        var tr = e.Tracks[0];
        Assert.Equal(TrackState.Overdubbing, tr.State);
        rig.RunUntil(e.Now + Fs / 10);
        var load = Trim(rig, t0, tEnd, out _, out _);
        e.Post(CommandType.LoadTrack, 0, load);
        rig.RunUntil(e.Now + Fs);
        Assert.Equal(TrackState.Overdubbing, tr.State);
        Assert.Equal(2 * Fs, tr.Length);
        rig.At(e.Now, CommandType.RecPlay);        // end the overdub: it is one undoable layer on the 1-bar loop
        rig.RunUntil(e.Now + Fs);
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(2 * Fs, tr.Length);
    }

    [Fact]
    public void A_swap_for_a_loop_that_was_changed_meanwhile_is_ignored()
    {
        var (rig, _, t0, tEnd) = ThreeBars(RecordFlow.RecordPlayDub);
        using var __ = rig;
        var e = rig.Engine;
        var tr = e.Tracks[0];
        var load = Trim(rig, t0, tEnd, out _, out _);
        rig.At(e.Now, CommandType.Clear);
        rig.RunUntil(e.Now + Fs / 2);
        e.Post(CommandType.LoadTrack, 0, load);
        rig.RunUntil(e.Now + Fs / 2);
        Assert.Equal(TrackState.Empty, tr.State);
        Assert.Equal(0, e.CycleLength);
    }

    [Fact]
    public void Swapping_back_restores_the_three_bar_loop_and_cycle()
    {
        var (rig, take, t0, tEnd) = ThreeBars(RecordFlow.RecordPlayDub);
        using var __ = rig;
        var e = rig.Engine;
        var tr = e.Tracks[0];
        rig.RunUntil(e.Now + Fs / 10);
        var load = Trim(rig, t0, tEnd, out var cut, out long anchor);
        e.Post(CommandType.LoadTrack, 0, load);
        rig.RunUntil(e.Now + Fs);
        Assert.Equal(2 * Fs, tr.Length);

        var plain = new TrackLoad(take.Audio.AsSpan((int)t0, 6 * Fs).ToArray(), 6 * Fs, true, 1f, 0f, false,
                                  Anchor: t0, Beats: 12,
                                  ReplacesLoopFrom: anchor, ReplacesLoopLength: cut.Length, ResetsCycle: true);
        e.Post(CommandType.LoadTrack, 0, plain);
        rig.RunUntil(e.Now + Fs);
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(6 * Fs, tr.Length);
        Assert.Equal(6 * Fs, e.CycleLength);
        Assert.Equal(t0, e.CycleAnchor);
        Assert.Equal(12, e.BeatsPerCycle);
    }
}

public class SmartCutTests
{
    private const int Fs = Take.Fs;
    private readonly ITestOutputHelper _out;
    public SmartCutTests(ITestOutputHelper output) => _out = output;

    private static readonly (double t, double f)[] OneBarRiff =
    {
        (0.00, 82.4), (0.25, 98.0), (0.50, 110.0), (0.875, 82.4), (1.00, 123.5), (1.25, 110.0), (1.50, 146.8), (1.75, 98.0),
    };

    [Fact]
    public void On_the_bar_grid_a_riff_played_three_times_becomes_one_bar_on_the_grid()
    {
        // 120 BPM, 4/4: a bar is 2 s. The take starts on the grid at 0.25 s (index 12000); played in time.
        var take = new Take(7, seed: 31);
        int takeStart = Fs / 4;
        take.Play(0.25, 2.0, OneBarRiff, times: 3, jitterMs: 6);
        var x = take.Audio.AsSpan(0, takeStart + (int)(6.08 * Fs)).ToArray(); // pressed a bit late
        var cut = SmartCutPlanner.Plan(x, Fs, takeStart, gridUnit: 2.0 * Fs, beatsPerBar: 4, definesCycle: true);
        _out.WriteLine($"{cut.Result} start {cut.Start} length {cut.Length} units {cut.Units} beats {cut.Beats} plain {cut.PlainLength}");
        Assert.Equal(SmartCutResult.Loop, cut.Result);
        Assert.Equal(1, cut.Units);
        Assert.Equal(2 * Fs, cut.Length);
        Assert.Equal(takeStart + 4 * Fs, cut.Start);   // the third bar, exactly on the grid
        Assert.Equal(4, cut.Beats);
        Assert.Equal(6 * Fs, cut.PlainLength);         // three bars by the presses, for Z
        Assert.Equal(12, cut.PlainBeats);
    }

    [Fact]
    public void On_the_grid_a_phrase_that_does_not_fit_whole_bars_ends_as_usual()
    {
        var take = new Take(8, seed: 32);
        int takeStart = Fs / 4;
        take.Play(0.25, 2.6, OneBarRiff, times: 2, jitterMs: 4); // 2.6 s phrase against 2 s bars
        var x = take.Audio.AsSpan(0, takeStart + (int)(5.3 * Fs)).ToArray();
        var cut = SmartCutPlanner.Plan(x, Fs, takeStart, gridUnit: 2.0 * Fs, beatsPerBar: 4, definesCycle: true);
        Assert.Equal(SmartCutResult.OffGrid, cut.Result);
    }

    [Fact]
    public void Without_a_grid_the_plan_is_the_found_phrase_and_the_plain_loop_is_press_to_press()
    {
        var take = new Take(6, seed: 33);
        int takeStart = Fs / 4;
        take.Play(0.3, 2.0, OneBarRiff, times: 2, partial: 0.3);
        var x = take.Audio.AsSpan(0, (int)(4.72 * Fs)).ToArray();
        var cut = SmartCutPlanner.Plan(x, Fs, takeStart, gridUnit: 0, beatsPerBar: 4, definesCycle: true);
        Assert.Equal(SmartCutResult.Loop, cut.Result);
        LoopFinderTests.AssertCutsBetweenPhraseStarts(cut.Match!, take);
        Assert.Equal(x.Length - takeStart, cut.PlainLength);
    }

    [Fact]
    public void A_press_handled_late_still_ends_the_take_at_the_moment_it_happened()
    {
        using var rig = new Rig();
        var e = rig.Engine;
        e.Flow = RecordFlow.RecordPlayDub;
        rig.At(Fs, CommandType.RecPlay);
        rig.RunUntil((long)(3.6 * Fs));          // the analysis took a while…
        e.PostEndAt(CommandType.RecPlay, 0, (long)(3.5 * Fs)); // …the press was at 3.5 s
        rig.RunUntil(5 * Fs);
        Assert.Equal((int)(2.5 * Fs), e.Tracks[0].Length);
        Assert.Equal(TrackState.Playing, e.Tracks[0].State);
    }

    [Fact]
    public void A_late_press_on_a_bar_grid_rounds_like_an_on_time_one()
    {
        using var rig = new Rig();
        var e = rig.Engine;
        e.FixedTempo = true;
        e.Bpm = 120;
        e.Metronome.BeatsPerBar = 4;
        e.CountIn = false;
        rig.At(Fs, CommandType.RecPlay);
        rig.RunUntil((long)(5.0 * Fs));
        e.PostEndAt(CommandType.RecPlay, 0, (long)(4.9 * Fs)); // 1.95 bars → 2 bars
        rig.RunUntil(7 * Fs);
        Assert.Equal(4 * Fs, e.Tracks[0].Length);
    }
}

public class SettingsMigrationTests
{
    private static MidiBinding Cc(int cc, LooperAction a) =>
        new() { Trigger = new MidiTrigger { Kind = MidiKind.ControlChange, Number = cc }, Action = a };

    [Fact]
    public void The_old_standard_footswitch_layout_moves_next_track_to_button_3()
    {
        var s = new AppSettings
        {
            MidiBindings = [Cc(85, LooperAction.Stop), Cc(103, LooperAction.UndoRedo), Cc(108, LooperAction.NextTrack), Cc(75, LooperAction.RecPlay)],
        };
        s.MigrateBindings();
        Assert.Equal(LooperAction.NextTrack, s.MidiBindings.Single(b => b.Trigger.Number == 103).Action);
        Assert.Equal(LooperAction.UndoRedo, s.MidiBindings.Single(b => b.Trigger.Number == 108).Action);
        Assert.Equal(AppSettings.CurrentBindingsVersion, s.BindingsVersion);
    }

    [Fact]
    public void A_layout_the_player_changed_is_left_alone()
    {
        var s = new AppSettings
        {
            MidiBindings = [Cc(85, LooperAction.Stop), Cc(103, LooperAction.Clear), Cc(108, LooperAction.NextTrack), Cc(75, LooperAction.RecPlay)],
        };
        s.MigrateBindings();
        Assert.Equal(LooperAction.Clear, s.MidiBindings.Single(b => b.Trigger.Number == 103).Action);
        Assert.Equal(LooperAction.NextTrack, s.MidiBindings.Single(b => b.Trigger.Number == 108).Action);
    }

    [Fact]
    public void The_new_standard_layout_has_next_track_on_button_3()
    {
        var b = MidiBinding.CodeFxModePreset();
        Assert.Equal(LooperAction.NextTrack, b.Single(x => x.Trigger.Number == 103).Action);
        Assert.Equal(LooperAction.RecPlay, b.Single(x => x.Trigger.Number == 75).Action);
        Assert.Equal(LooperAction.Stop, b.Single(x => x.Trigger.Number == 85).Action);
    }
}
