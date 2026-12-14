using CodeLooper.Looper;

namespace CodeLooper.Tests;

/// <summary>
/// Set recording length, start on sound and undo of a clear, on synthetic playing: amp noise, a sloppy footswitch
/// (late, early, with a click from the amp's effect switching), notes before and after the press.
/// </summary>
public class RecordingAidsTests
{
    private const int Bar120 = 96_000; // a bar of 4/4 at 120 BPM, 48 kHz

    /// <summary>Quiet amp hiss, about −60 dBFS, the same on every run.</summary>
    private static float Hiss(long t)
    {
        uint h = (uint)(t * 2654435761L);
        h ^= h >> 13;
        h *= 0x5bd1e995;
        h ^= h >> 15;
        return ((h & 0xffff) / 65535f - 0.5f) * 0.002f;
    }

    /// <summary>A plucked note from <paramref name="at"/> on: 220 Hz, slow decay.</summary>
    private static float Note(long t, long at, float amp = 0.4f)
    {
        if (t < at) return 0f;
        double s = (t - at) / (double)Rig.Fs;
        return (float)(amp * Math.Exp(-s * 1.5) * Math.Sin(2 * Math.PI * 220 * s));
    }

    // ------------------------------------------------------------------ set recording length

    [Fact]
    public void Set_length_closes_the_first_loop_after_exactly_n_bars_and_its_first_repeat_is_whole()
    {
        using var rig = new Rig();
        rig.Engine.FixedTempo = true;
        rig.Engine.Bpm = 120;
        rig.Engine.RecordBars = 2;
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(10_000, CommandType.RecPlay);    // the only press
        rig.Pluck(12_000);
        rig.RunUntil(420_000);

        var tr = rig.Engine.Tracks[0];
        Assert.Equal(2 * Bar120, tr.Length);
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(2 * Bar120, rig.Engine.CycleLength);
        Assert.Equal(10_000, rig.Engine.CycleAnchor);
        Assert.Equal(8, rig.Engine.BeatsPerCycle);
        // Heard one and two loops later: nothing of the start is lost at the seam.
        Assert.Equal(new long[] { 12_000 + 2 * Bar120, 12_000 + 4 * Bar120 }, rig.HeardPeaks(100_000, 420_000));
    }

    [Fact]
    public void Set_length_goes_on_to_overdub_and_a_late_press_for_that_end_is_ignored()
    {
        using var rig = new Rig();
        rig.Engine.FixedTempo = true;
        rig.Engine.Bpm = 120;
        rig.Engine.RecordBars = 1;
        rig.Engine.Flow = RecordFlow.RecordDubPlay;
        rig.At(0, CommandType.RecPlay);
        rig.At(Bar120 + 12_000, CommandType.RecPlay); // a habitual press, 250 ms after the bar it ended on
        rig.RunUntil(150_000);
        var tr = rig.Engine.Tracks[0];
        Assert.Equal(Bar120, tr.Length);
        Assert.Equal(TrackState.Overdubbing, tr.State);

        rig.At(160_000, CommandType.RecPlay);         // a real press: overdub → play
        rig.RunUntil(200_000);
        Assert.Equal(TrackState.Playing, tr.State);
    }

    [Fact]
    public void A_press_just_before_the_set_end_closes_at_that_end()
    {
        using var rig = new Rig();
        rig.Engine.RecordBars = 2;
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        // First loop in free tempo: no set length (its bar is not known before it ends).
        rig.At(0, CommandType.RecPlay);
        rig.At(Bar120, CommandType.RecPlay);
        rig.RunUntil(140_000);
        Assert.Equal(Bar120, rig.Engine.Tracks[0].Length);
        Assert.Equal(4, rig.Engine.BeatsPerCycle);     // 2 s → 4 beats of 120 BPM: the bar is the cycle

        var free = rig.Engine.Tracks[1];
        free.Sync = false;                             // not rounded to cycles: the set length alone decides
        rig.At(150_000, CommandType.RecPlay, 1);
        Assert.Equal(0, free.PlannedLength);
        rig.RunUntil(160_000);
        Assert.Equal(2 * Bar120, free.PlannedLength);
        rig.At(150_000 + 2 * Bar120 - 9_600, CommandType.RecPlay, 1); // 200 ms early
        rig.RunUntil(400_000);
        Assert.Equal(2 * Bar120, free.Length);
        Assert.Equal(150_000, free.LoopAnchor);
        Assert.Equal(TrackState.Playing, free.State);
    }

    [Fact]
    public void Set_length_on_a_synced_track_is_whole_cycles_from_the_quantized_start()
    {
        using var rig = new Rig();
        rig.Engine.QuantizeToCycle = true;
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(0, CommandType.RecPlay);
        rig.At(Bar120, CommandType.RecPlay);           // cycle = 1 bar
        rig.RunUntil(140_000);
        rig.Engine.RecordBars = 3;

        rig.At(150_000, CommandType.RecPlay, 1);       // starts at the next cycle, 192 000
        rig.RunUntil(600_000);
        var tr = rig.Engine.Tracks[1];
        Assert.Equal(3 * Bar120, tr.Length);
        Assert.Equal(2 * Bar120, tr.LoopAnchor);
        Assert.Equal(TrackState.Playing, tr.State);
    }

    [Fact]
    public void Set_length_counts_from_the_end_of_the_count_in()
    {
        using var rig = new Rig();
        rig.Engine.FixedTempo = true;
        rig.Engine.Bpm = 120;
        rig.Engine.CountIn = true;
        rig.Engine.RecordBars = 1;
        rig.Engine.StartOnSound = true;                // the count-in decides the start of the first loop
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(10_000, CommandType.RecPlay);
        rig.RunUntil(20_000);
        var tr = rig.Engine.Tracks[0];
        Assert.Equal(TrackState.Armed, tr.State);
        Assert.False(tr.IsWaitingForSound);
        long start = tr.ArmedStartTime;
        rig.RunUntil(start + Bar120 + 20_000);
        Assert.Equal(Bar120, tr.Length);
        Assert.Equal(start, tr.LoopAnchor);
        Assert.Equal(TrackState.Playing, tr.State);
    }

    [Fact]
    public void By_press_stays_the_default()
    {
        using var rig = new Rig();
        Assert.Equal(0, rig.Engine.RecordBars);
        Assert.False(rig.Engine.StartOnSound);
        rig.Engine.FixedTempo = true;
        rig.Engine.Bpm = 120;
        rig.At(0, CommandType.RecPlay);
        rig.RunUntil(5 * Bar120);
        Assert.Equal(TrackState.Recording, rig.Engine.Tracks[0].State); // no end until the press
        Assert.Equal(0, rig.Engine.Tracks[0].PlannedLength);
    }

    // ------------------------------------------------------------------ start on sound

    [Fact]
    public void Start_on_sound_begins_the_take_just_before_the_first_note()
    {
        using var rig = new Rig();
        rig.Engine.StartOnSound = true;
        rig.Engine.Flow = RecordFlow.RecordPlayDub;    // no overdub of the note's tail over the start afterwards
        rig.Source = t => Hiss(t) + Note(t, 60_000);
        rig.At(20_000, CommandType.RecPlay);
        rig.RunUntil(50_000);
        var tr = rig.Engine.Tracks[0];
        Assert.True(tr.IsWaitingForSound);
        Assert.Equal(TrackState.Armed, tr.State);

        rig.RunUntil(70_000);
        Assert.Equal(TrackState.Recording, tr.State);
        Assert.InRange(tr.LoopAnchor, 60_000 - 240 - 48, 60_000 - 240 + 48); // 5 ms before the attack (±1 ms)

        rig.At(60_000 + Bar120, CommandType.RecPlay);
        rig.RunUntil(60_000 + Bar120 + 20_000);
        var loop = tr.CopySamples();
        int attack = (int)(60_000 - tr.LoopAnchor);
        int loud = Array.FindIndex(loop, v => Math.Abs(v) >= 0.01f);
        Assert.True(loud >= attack - 24, $"silence before the note: anchor {tr.LoopAnchor}, first loud sample {loud} ({loop[Math.Max(0, loud)]}), length {loop.Length}");
        Assert.True(loop.Skip(attack).Take(240).Max(Math.Abs) > 0.2f, "the note's attack is in the loop");
    }

    [Fact]
    public void Start_on_sound_ignores_the_click_of_the_press_and_waits_for_the_note()
    {
        using var rig = new Rig();
        rig.Engine.StartOnSound = true;
        // The amp switches an effect and back on the press: 2 ms of noise burst 10 ms after it.
        rig.Source = t => Hiss(t) + (t is >= 20_480 and < 20_576 ? 0.2f * MathF.Sin(t * 1.3f) : 0f) + Note(t, 70_000);
        rig.At(20_000, CommandType.RecPlay);
        rig.RunUntil(60_000);
        var tr = rig.Engine.Tracks[0];
        Assert.True(tr.IsWaitingForSound);
        rig.RunUntil(80_000);
        Assert.InRange(tr.LoopAnchor, 70_000 - 240 - 48, 70_000 - 240 + 48);
    }

    [Fact]
    public void Start_on_sound_keeps_a_strum_played_a_moment_before_the_press()
    {
        using var rig = new Rig();
        rig.Engine.StartOnSound = true;
        rig.Source = t => Hiss(t) + Note(t, 19_000);   // strummed 21 ms before the foot came down
        rig.At(20_000, CommandType.RecPlay);
        rig.RunUntil(40_000);
        var tr = rig.Engine.Tracks[0];
        Assert.Equal(TrackState.Recording, tr.State);
        Assert.InRange(tr.LoopAnchor, 19_000 - 240 - 48, 19_000 - 240 + 48);
    }

    [Fact]
    public void Start_on_sound_does_not_start_on_hiss_and_a_second_press_cancels()
    {
        using var rig = new Rig();
        rig.Engine.StartOnSound = true;
        rig.Source = t => Hiss(t) * 3;                 // a noisier amp, still no note
        rig.At(20_000, CommandType.RecPlay);
        rig.RunUntil(4 * Rig.Fs);
        var tr = rig.Engine.Tracks[0];
        Assert.True(tr.IsWaitingForSound);
        rig.At(4 * Rig.Fs + 1_000, CommandType.RecPlay);
        rig.RunUntil(4 * Rig.Fs + 10_000);
        Assert.Equal(TrackState.Empty, tr.State);
        Assert.False(tr.IsWaitingForSound);
    }

    [Fact]
    public void Start_on_sound_with_a_set_length_counts_the_bars_from_the_note()
    {
        using var rig = new Rig();
        rig.Engine.StartOnSound = true;
        rig.Engine.FixedTempo = true;                  // no count-in: the note starts the loop
        rig.Engine.Bpm = 120;
        rig.Engine.RecordBars = 1;
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.Source = t => Hiss(t) + Note(t, 30_000);
        rig.At(5_000, CommandType.RecPlay);
        rig.RunUntil(30_000 + Bar120 + 20_000);
        var tr = rig.Engine.Tracks[0];
        Assert.Equal(Bar120, tr.Length);
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.InRange(tr.LoopAnchor, 30_000 - 240 - 48, 30_000 - 240 + 48);
    }

    // ------------------------------------------------------------------ undo of a clear

    private static Rig TwoLoops()
    {
        var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(0, CommandType.RecPlay);
        rig.Pluck(12_000, 1f);
        rig.At(48_000, CommandType.RecPlay);           // track 1: 48 000, defines the cycle
        rig.At(48_000, CommandType.RecPlay, 1);
        rig.Pluck(70_000, 0.75f);
        rig.At(96_000, CommandType.RecPlay, 1);        // track 2: one cycle, its note 10 000 after track 1's
        rig.RunUntil(140_000);
        Assert.Equal(48_000, rig.Engine.Tracks[1].Length);
        return rig;
    }

    [Fact]
    public void Undo_brings_back_a_cleared_track_in_time_with_the_others()
    {
        using var rig = TwoLoops();
        var tr = rig.Engine.Tracks[1];
        rig.At(150_000, CommandType.Clear, 1);
        rig.RunUntil(190_000);
        Assert.Equal(TrackState.Empty, tr.State);
        Assert.Equal(0, tr.Length);
        Assert.True(tr.HasClearedLoop);
        Assert.DoesNotContain(166_000, rig.HeardPeaks(150_000, 190_000, 0.5f));

        rig.At(200_000, CommandType.Undo, 1);
        rig.RunUntil(330_000);
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(48_000, tr.Length);
        Assert.False(tr.HasClearedLoop);
        var peaks = rig.HeardPeaks(205_000, 330_000, 0.5f);
        Assert.Contains(214_000, peaks);               // 70 000 + 3 cycles: where it would have been
        Assert.Contains(262_000, peaks);
        Assert.Contains(252_000, peaks);               // track 1 went on undisturbed
    }

    [Fact]
    public void Undo_after_clear_all_brings_back_every_loop_and_the_cycle()
    {
        using var rig = TwoLoops();
        rig.Engine.Tracks[0].Volume = 0.9f;
        rig.At(150_000, CommandType.ClearAll);
        rig.RunUntil(190_000);
        Assert.Equal(0, rig.Engine.CycleLength);
        Assert.All(rig.Engine.Tracks, t => Assert.Equal(TrackState.Empty, t.State));

        rig.At(200_000, CommandType.Undo, 3);           // undo on a track that had no loop
        rig.RunUntil(400_000);
        Assert.Equal(48_000, rig.Engine.CycleLength);
        Assert.Equal(TrackState.Playing, rig.Engine.Tracks[0].State);
        Assert.Equal(TrackState.Playing, rig.Engine.Tracks[1].State);
        Assert.Equal(TrackState.Empty, rig.Engine.Tracks[3].State);

        // Same loops, same distance between them (10 000), restarted together.
        long first = rig.HeardPeaks(250_000, 400_000, 0.85f).First();
        var second = rig.HeardPeaks(250_000, 400_000, 0.6f).Where(p => rig.Heard[p] < 0.85f).ToList();
        Assert.NotEmpty(second);
        Assert.All(second, p => Assert.Equal(10_000, LooperMathTest.Mod(p - first, 48_000)));
        Assert.Equal(0, LooperMathTest.Mod(first - rig.Engine.CycleAnchor - 12_000, 48_000));
    }

    [Fact]
    public void A_cleared_loop_is_gone_for_good_once_the_track_records_again()
    {
        using var rig = TwoLoops();
        var tr = rig.Engine.Tracks[1];
        rig.At(150_000, CommandType.Clear, 1);
        rig.At(170_000, CommandType.RecPlay, 1);       // a new take on the cleared track…
        rig.At(180_000, CommandType.Undo, 1);          // …thrown away
        rig.At(200_000, CommandType.Undo, 1);          // nothing left to bring back
        rig.RunUntil(260_000);
        Assert.Equal(TrackState.Empty, tr.State);
        Assert.False(tr.HasClearedLoop);
    }

    [Fact]
    public void A_new_first_loop_after_clear_all_forgets_the_old_ones()
    {
        using var rig = TwoLoops();
        rig.At(150_000, CommandType.ClearAll);
        rig.At(200_000, CommandType.RecPlay, 2);
        rig.At(260_000, CommandType.RecPlay, 2);
        rig.At(300_000, CommandType.Undo, 1);
        rig.RunUntil(360_000);
        Assert.Equal(60_000, rig.Engine.CycleLength);
        Assert.Equal(TrackState.Empty, rig.Engine.Tracks[1].State);
        Assert.False(rig.Engine.Tracks[1].HasClearedLoop);
    }

    [Fact]
    public void Undo_after_restore_still_takes_back_the_last_overdub()
    {
        using var rig = TwoLoops();
        var tr = rig.Engine.Tracks[0];
        rig.WaitForUndoLayer(0);
        rig.At(150_000, CommandType.Overdub);
        rig.Pluck(160_000, 0.5f);
        rig.At(190_000, CommandType.RecPlay);
        rig.RunUntil(240_000);
        Assert.Equal(1, tr.UndoCount);
        rig.At(250_000, CommandType.Clear);
        rig.At(280_000, CommandType.Undo);             // brings the loop back, with its overdub
        rig.RunUntil(300_000);
        Assert.Equal(TrackState.Playing, tr.State);
        Assert.Equal(1, tr.UndoCount);
        rig.At(310_000, CommandType.Undo);             // and the overdub can still be undone
        rig.RunUntil(330_000);
        Assert.Equal(0, tr.UndoCount);
        Assert.Equal(TrackState.Playing, tr.State);
    }
}

internal static class LooperMathTest
{
    public static long Mod(long a, long m) => ((a % m) + m) % m;
}
