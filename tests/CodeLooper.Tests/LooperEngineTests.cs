using CodeLooper.Looper;

namespace CodeLooper.Tests;

/// <summary>
/// Simulates a guitarist, an amp and a sound card with real latencies around the engine,
/// all on one musical timeline, so timing can be checked sample-exactly.
/// </summary>
internal sealed class Rig : IDisposable
{
    public const int Fs = 48000;
    public const int Block = 480;
    public readonly LooperEngine Engine;
    public readonly int Lout;
    public readonly int Lin;
    private readonly Dictionary<long, float> _played = new();
    private readonly List<(long time, CommandType type, int track)> _commands = new();
    /// <summary>What the player hears, indexed by musical time.</summary>
    public readonly Dictionary<long, float> Heard = new();
    public long N => Engine.Now;

    public Rig(int lout = 960, int lin = 1200, int? modelOut = null, int? modelIn = null)
    {
        Lout = lout;
        Lin = lin;
        Engine = new LooperEngine(Fs, 4, maxLoopSeconds: 20, undoDepth: 4)
        {
            OutputLatencyFrames = modelOut ?? lout,
            InputLatencyFrames = modelIn ?? lin,
        };
    }

    /// <summary>The player plucks (a single-sample impulse) at musical time t.</summary>
    public void Pluck(long t, float amp = 1f) => _played[t] = amp;

    /// <summary>Continuous input (musical time → sample), added to the plucks.</summary>
    public Func<long, float>? Source;

    public void At(long t, CommandType type, int track = 0) => _commands.Add((t, type, track));

    public void RunUntil(long musicalTime)
    {
        var input = new float[Block];
        var output = new float[Block * 2];
        while (Engine.Now < musicalTime)
        {
            long n = Engine.Now;
            foreach (var c in _commands.Where(c => c.time <= n).ToList())
            {
                Engine.PostAt(c.type, c.track, c.time);
                _commands.Remove(c);
            }
            for (int i = 0; i < Block; i++)
                input[i] = (_played.TryGetValue(n + i - Lin, out var v) ? v : 0f) + (Source?.Invoke(n + i - Lin) ?? 0f);
            Engine.Process(input, output);
            for (int i = 0; i < Block; i++)
            {
                float s = output[2 * i];
                if (Math.Abs(s) > 1e-6f) Heard[n + i + Lout] = s;
            }
        }
    }

    public void WaitForUndoLayer(int track)
    {
        var tr = Engine.Tracks[track];
        for (int i = 0; i < 200 && (tr.Standby is null || tr.Standby.Length != tr.Length); i++)
            Thread.Sleep(10);
        Assert.NotNull(tr.Standby);
    }

    /// <summary>Musical times (within the range) where the heard signal peaks above the threshold.</summary>
    public List<long> HeardPeaks(long from, long to, float threshold = 0.5f) =>
        Heard.Where(kv => kv.Key >= from && kv.Key < to && Math.Abs(kv.Value) >= threshold)
             .Select(kv => kv.Key).OrderBy(k => k).ToList();

    public void Dispose() => Engine.Dispose();
}

public class LooperEngineTests
{
    [Fact]
    public void First_loop_repeats_exactly_what_was_played_between_the_presses()
    {
        using var rig = new Rig();
        rig.At(10_000, CommandType.RecPlay);
        rig.Pluck(12_000);
        rig.Pluck(40_000);
        rig.At(58_000, CommandType.RecPlay);  // loop = 48 000 frames, then overdub (RECâ†’DUB)
        rig.At(60_000, CommandType.RecPlay);  // â†’ PLAY
        rig.RunUntil(200_000);

        var track = rig.Engine.Tracks[0];
        Assert.Equal(48_000, track.Length);
        Assert.Equal(TrackState.Playing, track.State);
        Assert.Equal(48_000, rig.Engine.CycleLength);

        // Heard exactly one and two cycles after being played.
        Assert.Equal(new long[] { 60_000, 88_000, 108_000, 136_000, 156_000, 184_000 }, rig.HeardPeaks(58_000, 190_000));
    }

    [Fact]
    public void Overdub_lands_where_the_player_heard_the_loop()
    {
        using var rig = new Rig(lout: 700, lin: 1500);
        rig.At(0, CommandType.RecPlay);
        rig.Pluck(5_000);
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(48_000, CommandType.RecPlay); // â†’ PLAY
        rig.RunUntil(60_000);
        rig.WaitForUndoLayer(0);

        rig.At(70_000, CommandType.RecPlay); // â†’ DUB
        rig.Pluck(80_000, 0.75f);            // played while hearing loop position 32 000
        rig.At(100_000, CommandType.RecPlay); // â†’ PLAY
        rig.RunUntil(200_000);

        var peaks = rig.HeardPeaks(100_000, 200_000);
        Assert.Contains(101_000, peaks);       // original pluck (5 000 + 2 cycles)
        Assert.Contains(128_000, peaks);       // overdub (80 000 + 1 cycle)
        Assert.Contains(176_000, peaks);       // overdub (80 000 + 2 cycles)
        Assert.Equal(0.75f, rig.Heard[128_000], 3);
    }

    [Fact]
    public void Wrong_latency_model_misplaces_overdubs_by_the_error()
    {
        // True round trip is 2 200 frames, the model assumes 2 000: overdubs land 200 frames late.
        using var rig = new Rig(lout: 700, lin: 1500, modelOut: 700, modelIn: 1300);
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(0, CommandType.RecPlay);
        rig.At(48_000, CommandType.RecPlay);
        rig.RunUntil(60_000);
        rig.WaitForUndoLayer(0);
        rig.At(70_000, CommandType.RecPlay);
        rig.Pluck(80_000);
        rig.At(100_000, CommandType.RecPlay);
        rig.RunUntil(150_000);
        Assert.Contains(128_200, rig.HeardPeaks(100_000, 150_000));
    }

    [Fact]
    public void Undo_and_redo_swap_the_last_overdub()
    {
        using var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(0, CommandType.RecPlay);
        rig.Pluck(1_000);
        rig.At(24_000, CommandType.RecPlay);
        rig.RunUntil(30_000);
        rig.WaitForUndoLayer(0);
        var before = rig.Engine.Tracks[0].CopySamples();

        rig.At(30_000, CommandType.RecPlay);
        rig.Pluck(40_000);
        rig.At(50_000, CommandType.RecPlay);
        rig.RunUntil(60_000);
        var after = rig.Engine.Tracks[0].CopySamples();
        Assert.NotEqual(before, after);
        Assert.Equal(1, rig.Engine.Tracks[0].UndoCount);

        rig.At(60_000, CommandType.Undo);
        rig.RunUntil(61_000);
        Assert.Equal(before, rig.Engine.Tracks[0].CopySamples());
        Assert.Equal(1, rig.Engine.Tracks[0].RedoCount);

        rig.At(61_000, CommandType.Redo);
        rig.RunUntil(62_000);
        Assert.Equal(after, rig.Engine.Tracks[0].CopySamples());
    }

    [Fact]
    public void Undo_while_overdubbing_drops_the_running_pass()
    {
        using var rig = new Rig();
        rig.At(0, CommandType.RecPlay);
        rig.Pluck(1_000);
        rig.At(24_000, CommandType.Stop);
        rig.RunUntil(30_000);
        rig.WaitForUndoLayer(0);
        var before = rig.Engine.Tracks[0].CopySamples();
        rig.At(30_000, CommandType.Overdub);
        rig.Pluck(35_000);
        rig.At(40_000, CommandType.Undo);
        rig.RunUntil(50_000);
        Assert.Equal(TrackState.Playing, rig.Engine.Tracks[0].State);
        Assert.Equal(before, rig.Engine.Tracks[0].CopySamples());
    }

    [Fact]
    public void Synced_track_length_snaps_to_whole_cycles()
    {
        using var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(0, CommandType.RecPlay, 0);
        rig.At(24_000, CommandType.RecPlay, 0);   // master cycle = 24 000
        rig.At(30_000, CommandType.RecPlay, 1);   // free start in the middle of a cycle
        rig.Pluck(31_000);
        rig.At(30_000 + 46_000, CommandType.RecPlay, 1); // â‰ˆ1.92 cycles â†’ 2 cycles
        rig.RunUntil(200_000);

        var t1 = rig.Engine.Tracks[1];
        Assert.Equal(48_000, t1.Length);
        Assert.Equal(TrackState.Playing, t1.State);
        // Recording continued until the second cycle was complete, then repeats every 48 000.
        var peaks = rig.HeardPeaks(78_000, 200_000);
        Assert.Equal(new long[] { 79_000, 127_000, 175_000 }, peaks);
    }

    [Fact]
    public void Quantized_recording_waits_for_the_next_cycle()
    {
        using var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.Engine.QuantizeToCycle = true;
        rig.At(0, CommandType.RecPlay, 0);
        rig.At(24_000, CommandType.RecPlay, 0);
        rig.At(30_000, CommandType.RecPlay, 1);    // armed until 48 000
        rig.RunUntil(36_000);
        Assert.Equal(TrackState.Armed, rig.Engine.Tracks[1].State);
        rig.RunUntil(50_000);
        Assert.Equal(TrackState.Recording, rig.Engine.Tracks[1].State);
        rig.At(60_000, CommandType.RecPlay, 1);    // stop â†’ rounds up to 72 000
        rig.RunUntil(100_000);
        Assert.Equal(24_000, rig.Engine.Tracks[1].Length);
        Assert.Equal(48_000, rig.Engine.Tracks[1].LoopAnchor);
    }

    [Fact]
    public void Loop_seam_is_continuous()
    {
        using var rig = new Rig();
        // A continuous sine wave played the whole time.
        for (long t = 0; t < 80_000; t++) rig.Pluck(t, (float)Math.Sin(t * 2 * Math.PI * 220 / Rig.Fs) * 0.5f);
        rig.At(1_000, CommandType.RecPlay);
        rig.At(1_000 + 30_017, CommandType.Stop);
        rig.RunUntil(80_000);
        var s = rig.Engine.Tracks[0].CopySamples();
        Assert.Equal(30_017, s.Length);
        float maxStep = 0;
        for (int i = 1; i < s.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(s[i] - s[i - 1]));
        float seam = Math.Abs(s[0] - s[^1]);
        Assert.True(seam <= maxStep * 1.5f, $"seam jump {seam} vs max step {maxStep}");
    }

    [Fact]
    public void Too_short_recording_is_discarded()
    {
        using var rig = new Rig();
        rig.At(1_000, CommandType.RecPlay);
        rig.At(1_500, CommandType.RecPlay);
        rig.RunUntil(10_000);
        Assert.Equal(TrackState.Empty, rig.Engine.Tracks[0].State);
        Assert.Equal(0, rig.Engine.CycleLength);
    }

    [Fact]
    public void Clearing_every_track_resets_the_cycle()
    {
        using var rig = new Rig();
        rig.At(0, CommandType.RecPlay, 0);
        rig.At(24_000, CommandType.Stop, 0);
        rig.At(30_000, CommandType.ClearAll);
        rig.RunUntil(40_000);
        Assert.Equal(0, rig.Engine.CycleLength);
        Assert.True(rig.Engine.Tracks.All(t => t.IsEmpty && t.Length == 0));
    }

    [Fact]
    public void Calibration_measures_the_latency_error()
    {
        // Model round trip = 1 500, real = 1 500 + 300.
        using var rig = new Rig(lout: 800, lin: 1000, modelOut: 800, modelIn: 700);
        rig.Engine.PostAt(CommandType.StartCalibration, -1, 0, new CalibrationSetup(12, 0.5, 2));
        rig.RunUntil(Rig.Block);
        var cal = rig.Engine.Calibrator;
        Assert.Equal(CalibrationState.Running, cal.State);
        // First click is planned at n + Lout(model) + Fs/2 = 0 + 800 + 24 000 heard by the player...
        long firstClick = 800 + Rig.Fs / 2;
        for (int k = 0; k < 12; k++)
            rig.Pluck(firstClick + k * 24_000 + (k % 3 - 1) * 30); // human timing jitter
        rig.RunUntil(firstClick + 14 * 24_000);
        Assert.Equal(CalibrationState.Done, cal.State);
        Assert.NotNull(cal.Result);
        double expectedMs = 300 * 1000.0 / Rig.Fs;
        Assert.InRange(cal.Result!.OffsetMs, expectedMs - 1.0, expectedMs + 1.0);
        Assert.Equal(10, cal.Result.Matched);
    }

    [Fact]
    public void Fixed_tempo_rounds_first_loop_to_bars()
    {
        using var rig = new Rig();
        rig.Engine.FixedTempo = true;
        rig.Engine.Bpm = 120;                       // beat = 24 000, bar = 96 000
        rig.At(0, CommandType.RecPlay);
        rig.At(180_000, CommandType.RecPlay);       // 1.875 bars â†’ 2 bars
        rig.RunUntil(250_000);
        Assert.Equal(192_000, rig.Engine.Tracks[0].Length);
        Assert.Equal(8, rig.Engine.BeatsPerCycle);
        Assert.Equal(120, rig.Engine.Bpm, 6);
    }
}
