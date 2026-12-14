using CodeLooper.Analysis;
using Xunit.Abstractions;

namespace CodeLooper.Tests;

/// <summary>
/// A not-so-tidy guitarist: strummed chords with the strings spread in time, timing that wanders around the
/// beat and drifts in tempo, uneven dynamics, missed and extra (muted) strums, chord changes that come late,
/// and record/stop presses that are early or late.
/// </summary>
internal sealed class SloppyPlayer
{
    public const int Fs = Take.Fs;
    public readonly Take Take;
    private readonly Random _rng;
    public double Bpm = 110;
    /// <summary>Spread of each strum around its place, ms (standard deviation).</summary>
    public double TimingMs = 18;
    /// <summary>How far the tempo wanders, percent.</summary>
    public double DriftPercent = 3;
    public double MissChance = 0.05;
    public double GhostChance = 0.05;
    public double ChangeLateMs = 45;
    /// <summary>Where each pass of the progression began (its first strum, seconds).</summary>
    public readonly List<double> PassStarts = new();
    private double _drift;

    public SloppyPlayer(double seconds, int seed)
    {
        Take = new Take(seconds, seed);
        _rng = new Random(seed * 7919 + 13);
    }

    public double Gauss()
    {
        double u = 1 - _rng.NextDouble(), v = _rng.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v);
    }

    public double Uniform(double a, double b) => a + (b - a) * _rng.NextDouble();

    public static readonly double[] Em = { 82.4, 123.5, 164.8, 196.0, 246.9, 329.6 };
    public static readonly double[] C = { 130.8, 164.8, 196.0, 261.6, 329.6 };
    public static readonly double[] G = { 98.0, 123.5, 146.8, 196.0, 246.9, 392.0 };
    public static readonly double[] D = { 146.8, 220.0, 293.7, 370.0 };
    public static readonly double[] Am = { 110.0, 164.8, 220.0, 261.6, 329.6 };
    public static readonly double[] E5 = { 82.4, 123.5, 164.8 };
    public static readonly double[] G5 = { 98.0, 146.8, 196.0 };
    public static readonly double[] A5 = { 110.0, 164.8, 220.0 };

    /// <summary>
    /// Plays <paramref name="chords"/> (one per bar) <paramref name="passes"/> times with an eighth-note strumming
    /// <paramref name="pattern"/> per bar: D down, U up, x a muted chk, anything else a rest. Returns the time
    /// after the last bar.
    /// </summary>
    public double Progression(double start, double[][] chords, string pattern, int passes, int beatsPerBar = 4)
    {
        double t = start;
        int slots = pattern.Length;
        double slot = 60.0 / Bpm * beatsPerBar / slots;
        double[]? previous = null;
        for (int p = 0; p < passes; p++)
        {
            PassStarts.Add(t);
            Take.PhraseStarts.Add((int)(t * Fs));
            for (int bar = 0; bar < chords.Length; bar++)
            {
                var chord = chords[bar];
                bool change = previous is not null && !ReferenceEquals(previous, chord);
                for (int s = 0; s < slots; s++)
                {
                    char c = pattern[s];
                    double jitter = Math.Clamp(Gauss() * TimingMs, -2.5 * TimingMs, 2.5 * TimingMs) / 1000;
                    if (s == 0 && change) jitter += Uniform(0, ChangeLateMs) / 1000;
                    double at = t + jitter;
                    bool miss = !(p == 0 && bar == 0 && s == 0) && _rng.NextDouble() < MissChance;
                    if (!miss)
                    {
                        if (c == 'D') Strum(at, chord, down: true, Uniform(0.22, 0.4) * (s == 0 ? 1.15 : 1));
                        else if (c == 'U') Strum(at, chord, down: false, Uniform(0.12, 0.25));
                        else if (c == 'x') Chk(at, Uniform(0.15, 0.3));
                    }
                    if (_rng.NextDouble() < GhostChance) Chk(t + slot * Uniform(0.3, 0.7), Uniform(0.08, 0.18));
                    t += slot * (1 + _drift);
                    _drift = Math.Clamp(_drift * 0.97 + Gauss() * 0.004, -DriftPercent / 100, DriftPercent / 100);
                }
                previous = chord;
            }
        }
        return t;
    }

    /// <summary>Single notes, one per slot ('-' rests), like a simple riff.</summary>
    public double Riff(double start, double[] notes, int passes, double slotBeats = 0.5)
    {
        double t = start;
        double slot = 60.0 / Bpm * slotBeats;
        for (int p = 0; p < passes; p++)
        {
            PassStarts.Add(t);
            Take.PhraseStarts.Add((int)(t * Fs));
            foreach (double f in notes)
            {
                double jitter = Math.Clamp(Gauss() * TimingMs, -2.5 * TimingMs, 2.5 * TimingMs) / 1000;
                if (f > 0 && (p == 0 || _rng.NextDouble() >= MissChance))
                    Take.Note(t + jitter, f, Uniform(0.2, 0.38), decay: 3.5, length: 0.9);
                t += slot * (1 + _drift);
                _drift = Math.Clamp(_drift * 0.97 + Gauss() * 0.004, -DriftPercent / 100, DriftPercent / 100);
            }
        }
        return t;
    }

    private void Strum(double at, double[] chord, bool down, double amp)
    {
        // a down strum sweeps all strings low to high in 10-30 ms; an up strum catches the top three or four
        double sweep = Uniform(0.010, 0.030);
        var strings = down ? chord : chord.Reverse().Take(Math.Min(chord.Length, _rng.Next(3, 5))).ToArray();
        for (int i = 0; i < strings.Length; i++)
            Take.Note(at + sweep * i / Math.Max(1, strings.Length - 1), strings[i], amp * Uniform(0.7, 1.0) / Math.Sqrt(strings.Length),
                      decay: 3.2, length: 0.8);
    }

    private void Chk(double at, double amp)
    {
        int i0 = (int)(at * Fs), n = (int)(0.035 * Fs);
        double lp = 0;
        for (int i = 0; i < n && i0 + i < Take.Audio.Length; i++)
        {
            if (i0 + i < 0) continue;
            lp += 0.35 * ((_rng.NextDouble() - 0.5) * 2 - lp);
            Take.Audio[i0 + i] += (float)(amp * lp * Math.Exp(-i / (0.008 * Fs)));
        }
    }
}

public class SloppyPlayingTests
{
    private const int Fs = Take.Fs;
    private readonly ITestOutputHelper _out;
    public SloppyPlayingTests(ITestOutputHelper output) => _out = output;

    private static readonly double[][] FourChords = { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D };
    private static readonly double[][] TwoChords = { SloppyPlayer.Am, SloppyPlayer.Am, SloppyPlayer.G, SloppyPlayer.G };
    private static readonly double[][] OneChord = { SloppyPlayer.Em, SloppyPlayer.Em, SloppyPlayer.Em, SloppyPlayer.Em };
    private static readonly double[][] PowerChords = { SloppyPlayer.E5, SloppyPlayer.G5, SloppyPlayer.A5, SloppyPlayer.G5 };

    private const string Folk = "D-DU-UDU";
    private const string Straight = "DUDUDUDU";
    private const string Punk = "DDDDDDDD";

    internal enum Verdict { Whole, Double, None, Short, Odd }

    /// <param name="Bar">Bar length in seconds: with <paramref name="AnyBars"/>, any whole number of bars is right
    /// (one chord strummed over and over has no longer phrase to find).</param>
    internal sealed record Case(string Name, Func<int, (SloppyPlayer P, int TakeStart, int End, double Phrase)> Make,
                                bool AnyBars = false, bool NoPhrase = false, Func<int, double>? Bar = null);

    /// <summary>A take: the record press near the first strum, the stop press near the end of pass N.</summary>
    private static (SloppyPlayer, int, int, double) Strummed(int seed, double[][] chords, string pattern, int passes,
                                                            double bpm, bool distort = false, double timingMs = 18)
    {
        double bar = 60.0 / bpm * 4;
        double phrase = bar * chords.Length;
        var p = new SloppyPlayer(phrase * (passes + 1) + 3, seed) { Bpm = bpm, TimingMs = timingMs };
        double start = 0.6;
        p.Progression(start, chords, pattern, passes + 1);
        if (distort) p.Take.Distort(5);
        int takeStart = (int)((start + p.Uniform(-0.2, 0.05)) * Fs);
        double stopAt = p.PassStarts[passes] + p.Uniform(-0.35, 0.6);
        return (p, takeStart, (int)(stopAt * Fs), phrase);
    }

    internal static readonly Case[] Cases =
    {
        new("4 chords × 2, folk strum", s => Strummed(s, FourChords, Folk, 2, 100 + s % 4 * 10)),
        new("4 chords × 2, distorted", s => Strummed(s, FourChords, Straight, 2, 105 + s % 3 * 10, distort: true)),
        new("4 power chords × 2, punk", s => Strummed(s, PowerChords, Punk, 2, 140 + s % 3 * 15, distort: true)),
        new("2 chords of 2 bars × 2", s => Strummed(s, TwoChords, Folk, 2, 95 + s % 4 * 10)),
        new("4 chords × 3, uneven (30 ms)", s => Strummed(s, FourChords, Folk, 3, 90 + s % 3 * 10, timingMs: 30)),
        new("one chord, 4 bars × 2", s => Strummed(s, OneChord, Folk, 2, 100 + s % 3 * 10), AnyBars: true,
            Bar: s => 60.0 / (100 + s % 3 * 10) * 4),
        new("chords, no repeat", s =>
        {
            var all = new[] { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D, SloppyPlayer.Am };
            var r = new Random(s);
            var chords = Enumerable.Range(0, 8).Select(_ => all[r.Next(all.Length)]).ToArray();
            return Strummed(s, chords, s % 2 == 0 ? Folk : Straight, 1, 100 + s % 3 * 10);
        }, NoPhrase: true),
        new("noodling, no repeat", s =>
        {
            var p = new SloppyPlayer(16, s);
            p.Take.Noodle(0.5, 15.5);
            return (p, (int)(0.4 * Fs), (int)(15.6 * Fs), 8.0);
        }, NoPhrase: true),
        new("riff of 1 bar × 4", s =>
        {
            double bpm = 100 + s % 4 * 8;
            var p = new SloppyPlayer(60.0 / bpm * 4 * 5 + 3, s) { Bpm = bpm, TimingMs = 15 };
            p.Riff(0.6, new[] { 82.4, 0, 98.0, 82.4, 110.0, 0, 123.5, 98.0 }, 5);
            int ts = (int)((0.6 + p.Uniform(-0.2, 0.04)) * Fs);
            return (p, ts, (int)((p.PassStarts[4] + p.Uniform(-0.2, 0.4)) * Fs), 60.0 / bpm * 4);
        }),
    };

    internal static Verdict Judge(LoopMatch? m, double phraseSeconds, double bar = 0)
    {
        if (m is null) return Verdict.None;
        double len = m.Length / (double)Fs;
        double r = len / phraseSeconds;
        if (Math.Abs(r - 1) < 0.1) return Verdict.Whole;
        if (Math.Abs(r - 2) < 0.2) return Verdict.Double;
        if (bar > 0)
        {
            double bars = len / bar;
            if (bars >= 0.9 && Math.Abs(bars - Math.Round(bars)) < 0.1 * Math.Max(1, Math.Round(bars) / 2)) return Verdict.Whole;
        }
        return r < 0.9 ? Verdict.Short : Verdict.Odd;
    }

    private Dictionary<Verdict, int> Run(Case c, int seeds, Func<SloppyPlayer, int, int, LoopMatch?> find, double? phraseOverride = null)
    {
        var counts = new Dictionary<Verdict, int>();
        var notes = new List<string>();
        for (int s = 1; s <= seeds; s++)
        {
            var (p, takeStart, end, phrase) = c.Make(s);
            end = Math.Min(end, p.Take.Audio.Length);
            var m = find(p, takeStart, end);
            var v = c.NoPhrase ? (m is null ? Verdict.None : Verdict.Odd)
                  : Judge(m, phraseOverride ?? phrase, c.AnyBars ? c.Bar!(s) : 0);
            counts[v] = counts.GetValueOrDefault(v) + 1;
            if (m is not null)
                notes.Add($"seed {s}: {m.Length / (double)Fs:F2} s of {phrase:F2} s ×{m.Repeats}, conf {m.Confidence:F2} → {v}");
        }
        _out.WriteLine($"{c.Name,-34} whole {counts.GetValueOrDefault(Verdict.Whole),2}  ×2 {counts.GetValueOrDefault(Verdict.Double),2}  none {counts.GetValueOrDefault(Verdict.None),2}  part {counts.GetValueOrDefault(Verdict.Short),2}  odd {counts.GetValueOrDefault(Verdict.Odd),2}");
        foreach (var n in notes) _out.WriteLine("    " + n);
        return counts;
    }

    /// <summary>
    /// Record pressed near the first strum, stop near the end of the second (or third) pass, free tempo: the
    /// loop is the whole progression, or nothing is cut; never a bar or a beat of it. At the default level
    /// ("even") and at "loose", the one for players this uneven.
    /// </summary>
    [Theory]
    [InlineData(PlayerAccuracy.Steady)]
    [InlineData(PlayerAccuracy.Loose)]
    public void A_sloppy_take_is_cut_to_the_whole_progression_or_left_alone(PlayerAccuracy level)
    {
        const int seeds = 8;
        var tol = LoopTolerance.For(level);
        foreach (var c in Cases)
        {
            var n = Run(c, seeds, (p, takeStart, end) => LoopFinder.FindInTake(p.Take.Audio.AsSpan(0, end), Fs, takeStart, tolerance: tol));
            Assert.Equal(0, n.GetValueOrDefault(Verdict.Short));
            Assert.Equal(0, n.GetValueOrDefault(Verdict.Odd));
            if (!c.NoPhrase && !c.AnyBars)
                Assert.True(n.GetValueOrDefault(Verdict.Whole) >= seeds - 1, $"{c.Name}: found only {n.GetValueOrDefault(Verdict.Whole)} of {seeds}");
        }
    }

    /// <summary>
    /// "Loop what I just played" (key C, no record press) after a sloppy progression. "Loose" finds nearly every
    /// one; "even" (the default) lets a few of these, too uneven for it, go rather than risk a false loop.
    /// </summary>
    [Theory]
    [InlineData(PlayerAccuracy.Steady)]
    [InlineData(PlayerAccuracy.Loose)]
    public void Loop_what_I_just_played_finds_a_sloppy_progression(PlayerAccuracy level)
    {
        const int seeds = 6;
        var tol = LoopTolerance.For(level);
        int whole = 0, total = 0;
        foreach (var c in Cases.Where(c => !c.Name.StartsWith("riff")))
        {
            var n = Run(c, seeds, (p, _, end) => LoopFinder.FindRecent(p.Take.Audio.AsSpan(0, end), Fs, tolerance: tol));
            Assert.Equal(0, n.GetValueOrDefault(Verdict.Short));
            Assert.Equal(0, n.GetValueOrDefault(Verdict.Odd));
            if (c.NoPhrase || c.AnyBars) continue;
            int found = n.GetValueOrDefault(Verdict.Whole);
            whole += found;
            total += seeds;
            int least = level == PlayerAccuracy.Loose ? seeds - 1 : seeds - 2;
            Assert.True(found >= least, $"{c.Name}: found only {found} of {seeds}");
        }
        Assert.True(whole >= total * 0.85, $"whole only {whole} of {total}");
    }

    /// <summary>
    /// Fixed tempo: the player strums along the click (less drift, still loose). The loop must be the whole
    /// progression in whole bars, or the take is left as pressed.
    /// </summary>
    [Fact]
    public void On_the_grid_sloppy_strumming_keeps_the_whole_progression()
    {
        int whole = 0, total = 0;
        for (int s = 1; s <= 8; s++)
        {
            double bpm = 100 + s % 4 * 10, bar = 60.0 / bpm * 4;
            var p = new SloppyPlayer(bar * 13 + 2, s) { Bpm = bpm, TimingMs = 20, DriftPercent = 0.8 };
            double start = 1.0;
            p.Progression(start, FourChords, s % 2 == 0 ? Folk : Straight, 3);
            if (s % 3 == 0) p.Take.Distort(5);
            // count-in done, take starts on the grid at "start"; stop pressed a bit after 8 bars (quantized to 8)
            int takeStart = (int)(start * Fs);
            int end = (int)((start + 8 * bar + p.Uniform(0.02, 0.25)) * Fs);
            var plan = SmartCutPlanner.Plan(p.Take.Audio.AsSpan(0, end), Fs, takeStart, bar * Fs, 4, definesCycle: true);
            _out.WriteLine($"seed {s}: {plan.Result}, {plan.Units} bars, phrase {plan.Match?.Length / (double)Fs:F2} s (conf {plan.Match?.Confidence:F2}) of {bar * 4:F2} s");
            total++;
            if (plan.Result == SmartCutResult.Loop)
            {
                Assert.Equal(4, plan.Units);
                whole++;
            }
        }
        Assert.True(whole >= total - 1, $"whole progression only {whole} of {total}");
    }
}
