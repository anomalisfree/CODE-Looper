using CodeLooper.Audio;
using CodeLooper.Looper;
using CodeLooper.Session;
using NAudio.Wave;

namespace CodeLooper.Tests;

/// <summary>
/// Drum grooves next to the clicks, the performance recording (guitar and loops lined up as they were heard,
/// clicks left out) and the takes the engine reports for the timing analysis.
/// </summary>
public class PerformanceAndDrumsTests
{
    private const int Fs = Rig.Fs;

    private static float[] ReadAll(SpscRing ring)
    {
        var data = new float[ring.Count];
        ring.Read(data);
        return data;
    }

    // ------------------------------------------------------------------ drums

    [Fact]
    public void Clicks_stay_the_default_sound()
    {
        using var rig = new Rig();
        Assert.Equal(MetronomeSound.Click, rig.Engine.Metronome.Sound);
    }

    [Fact]
    public void A_groove_plays_on_the_beat_grid_and_is_recorded_but_clicks_are_not()
    {
        using var rig = new Rig();
        rig.Engine.Bpm = 120;
        rig.Engine.Metronome.Enabled = true;
        var ring = new SpscRing(Fs * 2 * 8);
        rig.Engine.SetPerformanceTap(ring);

        rig.RunUntil(Fs);                         // clicks: heard, not recorded
        Assert.NotEmpty(rig.Heard);
        Assert.All(ReadAll(ring), v => Assert.Equal(0f, v));

        rig.Engine.Metronome.Sound = MetronomeSound.Rock;
        rig.Heard.Clear();
        rig.RunUntil(3 * Fs);                     // drums: heard and recorded
        var tapped = ReadAll(ring);
        Assert.Contains(tapped, v => Math.Abs(v) > 0.05f);
        // after a quiet moment the next hit starts right on the beat (a beat is 24 000 frames at 120 BPM)
        Assert.DoesNotContain(rig.Heard, kv => kv.Key is >= 70_000 and < 72_000 && Math.Abs(kv.Value) > 0.02f);
        long hit = rig.Heard.Where(kv => kv.Key >= 70_000 && Math.Abs(kv.Value) > 0.02f).Min(kv => kv.Key);
        Assert.InRange(hit, 72_000, 72_100);
    }

    [Fact]
    public void The_count_in_is_clicks_even_with_a_groove()
    {
        using var rig = new Rig();
        rig.Engine.FixedTempo = true;
        rig.Engine.CountIn = true;
        rig.Engine.Bpm = 120;
        rig.Engine.Metronome.Sound = MetronomeSound.Pop;
        var ring = new SpscRing(Fs * 2 * 8);
        rig.Engine.SetPerformanceTap(ring);
        rig.At(0, CommandType.RecPlay);
        rig.RunUntil(80_000);                     // inside the count-in bar (96 000 frames from the press)
        Assert.NotEmpty(rig.Heard);               // the count-in clicks
        Assert.All(ReadAll(ring), v => Assert.Equal(0f, v));
    }

    [Theory]
    [InlineData(2, 2, 2)]   // 2/4: the second bar plays the second half of the groove
    [InlineData(2, 3, 3)]
    [InlineData(2, 4, 0)]   // and the third bar starts it again
    [InlineData(4, 4, 0)]   // 4/4: every bar starts the groove
    [InlineData(3, 3, 0)]   // 3/4: the "one" ...
    [InlineData(3, 4, 1)]   // ... then a backbeat
    [InlineData(3, 5, 3)]
    public void Grooves_fit_any_bar(int beatsPerBar, long beat, int expectedGrooveBeat)
    {
        int step = Metronome.PatternStep(beat * 2, 2, beatsPerBar);
        Assert.Equal(expectedGrooveBeat * 2, step);
    }

    // ------------------------------------------------------------------ performance

    [Fact]
    public void The_performance_lines_up_the_guitar_with_the_loop_it_was_played_to()
    {
        using var rig = new Rig(lout: 960, lin: 1200);
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.Pluck(10_000, 0.5f);
        rig.At(0, CommandType.RecPlay);
        rig.At(48_000, CommandType.RecPlay);
        rig.RunUntil(60_000);
        Assert.Equal(48_000, rig.Engine.Tracks[0].Length);

        var ring = new SpscRing(Fs * 2 * 8);
        rig.Engine.SetPerformanceTap(ring);
        rig.Pluck(106_000, 0.5f);                 // the player plays along with the loop's 10 000 of its second round
        rig.RunUntil(130_000);
        rig.Engine.SetPerformanceTap(null);

        var data = ReadAll(ring);
        var loud = Enumerable.Range(0, data.Length / 2).Where(j => Math.Abs(data[2 * j]) > 0.25f).ToList();
        Assert.Single(loud);                      // one sound: loop and guitar together, not two 2160 frames apart
        Assert.Equal(1.0f, data[2 * loud[0]], 3);
        Assert.Equal(1.0f, data[2 * loud[0] + 1], 3);
    }

    [Fact]
    public void A_performance_is_written_to_a_24_bit_stereo_wav()
    {
        string dir = Path.Combine(Path.GetTempPath(), "codelooper-tests", Guid.NewGuid().ToString("N"));
        try
        {
            using var rig = new Rig();
            rig.Source = t => (float)(0.25 * Math.Sin(2 * Math.PI * 440 * t / Fs));
            rig.RunUntil(Fs / 10);
            string path = PerformanceRecorder.NewPath(dir, new DateTime(2026, 12, 14, 20, 5, 0));
            Assert.EndsWith("2026-12-14 20-05-00.wav", path);
            using var rec = new PerformanceRecorder(rig.Engine);
            rec.Start(path);
            Assert.True(rec.IsRecording);
            rig.RunUntil(Fs / 10 + Fs);
            Thread.Sleep(100);
            var result = rec.Stop();
            Assert.NotNull(result);
            Assert.False(rec.IsRecording);
            Assert.InRange(result!.Seconds, 0.98, 1.02);
            Assert.Equal(0, result.Dropped);

            using var reader = new WaveFileReader(path);
            Assert.Equal(24, reader.WaveFormat.BitsPerSample);
            Assert.Equal(2, reader.WaveFormat.Channels);
            Assert.Equal(Fs, reader.WaveFormat.SampleRate);
            var frame = reader.ReadNextSampleFrame();
            float peak = 0;
            while ((frame = reader.ReadNextSampleFrame()) is not null) peak = Math.Max(peak, Math.Abs(frame[0]));
            Assert.InRange(peak, 0.24f, 0.26f);   // the guitar, as it came in
            Assert.NotEqual(path, PerformanceRecorder.NewPath(dir, new DateTime(2026, 12, 14, 20, 5, 0)));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    // ------------------------------------------------------------------ takes for the timing analysis

    [Fact]
    public void Takes_are_reported_with_the_grid_the_player_heard()
    {
        using var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.At(1_000, CommandType.RecPlay);
        rig.At(97_000, CommandType.RecPlay);
        rig.RunUntil(110_000);
        Assert.True(rig.Engine.TryGetFinishedTake(out var first));
        Assert.Equal(new FinishedTake(0, 1_000, 97_000, true, false), first); // free: nothing kept time but the player

        rig.At(120_000, CommandType.Overdub);
        rig.At(200_000, CommandType.Overdub);
        rig.RunUntil(210_000);
        Assert.True(rig.Engine.TryGetFinishedTake(out var dub));
        Assert.False(dub.Initial);
        Assert.True(dub.Referenced);
        Assert.Equal(1_000, dub.GridAnchor);
        Assert.Equal(96_000 / rig.Engine.BeatsPerCycle, dub.BeatLength, 6);
        Assert.False(rig.Engine.TryGetFinishedTake(out _));
    }

    [Fact]
    public void A_first_take_with_the_metronome_on_is_measured_against_the_metronome()
    {
        using var rig = new Rig();
        rig.Engine.Flow = RecordFlow.RecordPlayDub;
        rig.Engine.Bpm = 100;
        rig.Engine.Metronome.Enabled = true;
        rig.At(30_000, CommandType.RecPlay);
        rig.At(150_000, CommandType.RecPlay);
        rig.RunUntil(160_000);
        Assert.True(rig.Engine.TryGetFinishedTake(out var take));
        Assert.True(take.Referenced);
        Assert.Equal(Fs * 60.0 / 100, take.BeatLength, 6);
        Assert.Equal(0, take.GridAnchor); // the metronome's own grid, not the press
    }
}
