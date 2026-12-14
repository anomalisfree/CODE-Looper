using CodeLooper.Analysis;
using Xunit.Abstractions;

namespace CodeLooper.Tests;

/// <summary>Synthetic "guitar" takes: plucked notes with harmonics, human timing jitter, optional distortion.</summary>
internal sealed class Take
{
    public const int Fs = 48000;
    public readonly float[] Audio;
    /// <summary>Sample positions where each repetition of the phrase actually started (its first attack).</summary>
    public readonly List<int> PhraseStarts = new();
    /// <summary>Sample positions of every attack.</summary>
    public readonly List<int> Attacks = new();
    private readonly Random _rng;

    public Take(double seconds, int seed)
    {
        Audio = new float[(int)(seconds * Fs)];
        _rng = new Random(seed);
        // a little hiss, like a real input
        for (int i = 0; i < Audio.Length; i++) Audio[i] = (float)((_rng.NextDouble() - 0.5) * 2e-4);
    }

    public void Note(double atSeconds, double freq, double amp = 0.3, double decay = 2.5, double length = 1.6)
    {
        int at = (int)(atSeconds * Fs);
        int len = (int)(length * Fs);
        Attacks.Add(at);
        var phases = new double[7];
        for (int h = 1; h < phases.Length; h++) phases[h] = _rng.NextDouble() * Math.PI * 2;
        // harmonics as rotating phasors (the same sines as Math.Sin per sample, much faster)
        int hs = phases.Length;
        var cr = new double[hs]; var ci = new double[hs]; var sr = new double[hs]; var si = new double[hs];
        for (int h = 1; h < hs; h++)
        {
            cr[h] = Math.Cos(phases[h]); ci[h] = Math.Sin(phases[h]);
            double w = 2 * Math.PI * freq * h / Fs;
            sr[h] = Math.Cos(w); si[h] = Math.Sin(w);
        }
        double envStep = Math.Exp(-decay / Fs), decayEnv = 1;
        for (int i = 0; i < len && at + i < Audio.Length; i++, decayEnv *= envStep)
        {
            double s = 0;
            for (int h = 1; h < hs; h++)
            {
                s += ci[h] / h;
                double nr = cr[h] * sr[h] - ci[h] * si[h];
                ci[h] = cr[h] * si[h] + ci[h] * sr[h];
                cr[h] = nr;
            }
            if (at + i < 0) continue;
            double env = decayEnv * Math.Min(1.0, i / (0.0015 * Fs));
            if (i < 0.004 * Fs) s += (_rng.NextDouble() - 0.5) * 1.5 * (1 - i / (0.004 * Fs)); // pick noise
            Audio[at + i] += (float)(amp * env * s);
        }
    }

    /// <summary>Plays <paramref name="phrase"/> (time, frequency) from <paramref name="start"/> again and again.</summary>
    public double Play(double start, double period, (double t, double f)[] phrase, int times, double jitterMs = 8, double partial = 0)
    {
        double at = start;
        for (int r = 0; r < times; r++)
        {
            bool first = true;
            foreach (var (t, f) in phrase)
            {
                double j = (_rng.NextDouble() * 2 - 1) * jitterMs / 1000;
                double when = at + t + j;
                if (first) { PhraseStarts.Add((int)(when * Fs)); first = false; }
                Note(when, f, 0.3 * (0.85 + 0.3 * _rng.NextDouble()));
            }
            at += period;
        }
        if (partial > 0)
        {
            bool first = true;
            foreach (var (t, f) in phrase)
            {
                if (t > partial) break;
                double when = at + t;
                if (first) { PhraseStarts.Add((int)(when * Fs)); first = false; }
                Note(when, f, 0.3);
            }
        }
        return at;
    }

    public void Distort(double drive = 6)
    {
        for (int i = 0; i < Audio.Length; i++) Audio[i] = (float)(Math.Tanh(Audio[i] * drive) * 0.5);
    }

    public void Noodle(double from, double to)
    {
        double t = from;
        while (t < to)
        {
            Note(t, 110 * Math.Pow(2, _rng.Next(0, 24) / 12.0), 0.25);
            t += 0.12 + _rng.NextDouble() * 0.35;
        }
    }
}

public class LoopFinderTests
{
    private const int Fs = Take.Fs;
    private readonly ITestOutputHelper _out;
    public LoopFinderTests(ITestOutputHelper output)
    {
        _out = output;
        LoopFinder.Trace = m => { try { _out.WriteLine(m); } catch (InvalidOperationException) { } };
    }

    // A two-second riff, irregular rhythm, distinct pitches (E minor-ish).
    private static readonly (double t, double f)[] Riff =
    {
        (0.00, 82.4), (0.25, 98.0), (0.50, 110.0), (0.875, 82.4), (1.00, 123.5), (1.25, 110.0), (1.50, 146.8), (1.75, 98.0),
    };

    private void Report(LoopMatch? m, Take take)
    {
        if (m is null) { _out.WriteLine("no match"); return; }
        _out.WriteLine($"start {m.Start} ({m.Start / (double)Fs:F4} s) length {m.Length} ({m.Length / (double)Fs:F4} s) conf {m.Confidence:F3} repeats {m.Repeats} beats {m.Beats}");
        _out.WriteLine("phrase starts: " + string.Join(", ", take.PhraseStarts.Select(p => $"{p / (double)Fs:F4}")));
    }

    /// <summary>The loop must run from one phrase start to the next, cut just before the attack.</summary>
    internal static void AssertCutsBetweenPhraseStarts(LoopMatch m, Take take)
    {
        int i = take.PhraseStarts.FindIndex(p => Math.Abs(p - m.Start) < 0.02 * Fs);
        Assert.True(i >= 0 && i + 1 < take.PhraseStarts.Count, $"loop start {m.Start} is not at a phrase start");
        int a = take.PhraseStarts[i], b = take.PhraseStarts[i + 1];
        Assert.InRange(a - m.Start, 0, (int)(0.012 * Fs));          // starts just before the attack
        Assert.InRange(m.Length - (b - a), -(int)(0.0015 * Fs), (int)(0.0015 * Fs)); // ends where the next one starts
    }

    [Fact]
    public void Finds_a_riff_played_twice_and_cuts_one_repetition_exactly()
    {
        var take = new Take(5.5, seed: 1);
        int takeStart = (int)(0.25 * Fs);
        take.Play(0.30, 2.0, Riff, times: 2, partial: 0.3); // pressed ~0.4 s into the third time
        var m = LoopFinder.FindInTake(take.Audio.AsSpan(0, (int)(4.72 * Fs)), Fs, takeStart);
        Report(m, take);
        Assert.NotNull(m);
        AssertCutsBetweenPhraseStarts(m!, take);
        Assert.Equal(4, m.Beats); // 2 s = one bar of 4/4 at 120 BPM
    }

    [Fact]
    public void Pressing_early_still_finds_the_phrase()
    {
        var take = new Take(5.5, seed: 2);
        int takeStart = (int)(0.25 * Fs);
        take.Play(0.30, 2.0, Riff, times: 2);
        // stopped 0.35 s before the second repetition ended
        var m = LoopFinder.FindInTake(take.Audio.AsSpan(0, (int)(3.95 * Fs)), Fs, takeStart);
        Report(m, take);
        Assert.NotNull(m);
        AssertCutsBetweenPhraseStarts(m!, take);
    }

    [Fact]
    public void Works_on_a_distorted_riff_played_three_times()
    {
        var take = new Take(8.5, seed: 3);
        int takeStart = (int)(0.2 * Fs);
        take.Play(0.25, 2.0, Riff, times: 3, jitterMs: 12, partial: 0.1);
        take.Distort();
        var m = LoopFinder.FindInTake(take.Audio.AsSpan(0, (int)(6.4 * Fs)), Fs, takeStart);
        Report(m, take);
        Assert.NotNull(m);
        AssertCutsBetweenPhraseStarts(m!, take);
        Assert.InRange(m.Length / (double)Fs, 1.95, 2.05);
    }

    [Fact]
    public void A_chord_progression_strummed_the_same_way_is_kept_whole()
    {
        // Four bars, same strumming rhythm in each, a different chord per bar: the loop must be all four bars.
        double[][] chords = { new[] { 82.4, 123.5, 164.8 }, new[] { 98.0, 146.8, 196.0 }, new[] { 110.0, 164.8, 220.0 }, new[] { 73.4, 110.0, 146.8 } };
        var phrase = new List<(double t, double f)>();
        for (int bar = 0; bar < 4; bar++)
            foreach (double beat in new[] { 0.0, 0.5, 0.75, 1.25, 1.5 })
                foreach (double f in chords[bar])
                    phrase.Add((bar * 2.0 + beat, f));
        var take = new Take(18, seed: 4);
        take.Play(0.3, 8.0, phrase.ToArray(), times: 2, jitterMs: 5, partial: 0.2);
        var m = LoopFinder.FindInTake(take.Audio.AsSpan(0, (int)(16.45 * Fs)), Fs, (int)(0.25 * Fs));
        Report(m, take);
        Assert.NotNull(m);
        AssertCutsBetweenPhraseStarts(m!, take);
        Assert.Equal(16, m.Beats); // four bars of 4/4 at 120 BPM
    }

    [Fact]
    public void Stopping_a_while_before_the_press_still_cuts_exactly()
    {
        var phrase = new (double t, double f)[] { (0, 82.4), (0.5, 110), (1.0, 98), (1.5, 146.8), (2.0, 123.5), (2.75, 110), (3.25, 82.4) };
        var take = new Take(10.5, seed: 21);
        take.Play(0.3, 4.0, phrase, times: 2);
        var m = LoopFinder.FindInTake(take.Audio.AsSpan(0, 10 * Fs), Fs, Fs / 4);
        Report(m, take);
        Assert.NotNull(m);
        AssertCutsBetweenPhraseStarts(m!, take);
        var r = LoopFinder.FindRecent(take.Audio.AsSpan(0, 10 * Fs), Fs);
        Report(r, take);
        Assert.NotNull(r);
        AssertCutsBeforeAnAttack(r!, take, 4.0, 8);
    }

    [Fact]
    public void Playing_without_repeating_finds_nothing()
    {
        var take = new Take(9, seed: 5);
        take.Noodle(0.3, 8.8);
        var m = LoopFinder.FindInTake(take.Audio, Fs, (int)(0.25 * Fs));
        Report(m, take);
        Assert.Null(m);
    }

    [Fact]
    public void Silence_finds_nothing()
    {
        var take = new Take(6, seed: 6);
        Assert.Null(LoopFinder.FindInTake(take.Audio, Fs, (int)(0.25 * Fs)));
        Assert.Null(LoopFinder.FindRecent(take.Audio, Fs));
    }

    [Fact]
    public void Finds_the_riff_in_what_was_just_played_without_a_record_press()
    {
        var take = new Take(12, seed: 7);
        take.Noodle(0.2, 3.0);
        take.Play(3.2, 2.0, Riff, times: 3, partial: 0.9);
        var m = LoopFinder.FindRecent(take.Audio.AsSpan(0, (int)(10.0 * Fs)), Fs);
        Report(m, take);
        Assert.NotNull(m);
        AssertCutsBeforeAnAttack(m!, take, 2.0, 8);
    }

    /// <summary>Without a record press any attack may start the loop; it must still be cut just before one
    /// and last exactly until the same attack one phrase later.</summary>
    private static void AssertCutsBeforeAnAttack(LoopMatch m, Take take, double periodSeconds, double jitterMs)
    {
        var attacks = take.Attacks.Distinct().OrderBy(a => a).ToList();
        int a = attacks.FirstOrDefault(p => p - m.Start >= 0 && p - m.Start <= 0.012 * Fs, -1);
        Assert.True(a >= 0, $"loop start {m.Start} is not just before an attack");
        int b = attacks.OrderBy(p => Math.Abs(p - (a + periodSeconds * Fs))).First();
        Assert.True(Math.Abs(b - (a + periodSeconds * Fs)) <= 2.2 * jitterMs / 1000 * Fs, "no matching attack one phrase later");
        Assert.InRange(m.Length - (b - a), -(int)(0.0015 * Fs), (int)(0.0015 * Fs));
    }

    [Fact]
    public void Rendered_loop_wraps_continuously()
    {
        // A steady tone with an exact period: the joint must not jump.
        int period = 2 * Fs;
        var x = new float[5 * Fs];
        for (int i = 0; i < x.Length; i++) x[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 110 * i / Fs));
        int start = Fs / 2;
        var loop = LoopFinder.Render(x, start, period, Fs);
        float maxStep = 0;
        for (int i = 1; i < loop.Length; i++) maxStep = Math.Max(maxStep, Math.Abs(loop[i] - loop[i - 1]));
        float wrapStep = Math.Abs(loop[0] - loop[^1]);
        Assert.True(wrapStep <= maxStep * 1.05f, $"wrap step {wrapStep} vs max step {maxStep}");
    }
}

public class LoopFinderSpeedTests
{
    private readonly ITestOutputHelper _out;
    public LoopFinderSpeedTests(ITestOutputHelper output) => _out = output;

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(80)]
    public void Analysis_is_fast_enough_to_run_between_the_press_and_the_loop(int seconds)
    {
        var phrase = new (double t, double f)[] { (0, 82.4), (0.5, 110), (1.0, 98), (1.5, 146.8), (2.0, 123.5), (2.75, 110), (3.25, 82.4) };
        var take = new Take(seconds + 1, seed: 21);
        take.Play(0.3, 4.0, phrase, times: (int)((seconds - 0.5) / 4.0));
        LoopFinder.FindInTake(take.Audio.AsSpan(0, 5 * Take.Fs), Take.Fs, Take.Fs / 4); // warm up the JIT
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var m = LoopFinder.FindInTake(take.Audio.AsSpan(0, seconds * Take.Fs), Take.Fs, Take.Fs / 4);
        double takeMs = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        var r = LoopFinder.FindRecent(take.Audio.AsSpan(0, Math.Min(seconds, 30) * Take.Fs), Take.Fs);
        double recentMs = sw.Elapsed.TotalMilliseconds;
        _out.WriteLine($"{seconds} s take: {takeMs:F0} ms ({m?.Length / (double)Take.Fs:F3} s), recent: {recentMs:F0} ms ({r?.Length / (double)Take.Fs:F3} s)");
        _out.WriteLine("phrase starts: " + string.Join(", ", take.PhraseStarts.Select(p => $"{p / (double)Take.Fs:F4}")));
        _out.WriteLine($"cut at {m?.Start / (double)Take.Fs:F4}");
        Assert.NotNull(m);
        LoopFinderTests.AssertCutsBetweenPhraseStarts(m!, take);
        Assert.True(takeMs < 600, $"{takeMs} ms");
    }
}
