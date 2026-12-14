using System.Text.Json;
using CodeLooper.Analysis;
using CodeLooper.Settings;
using Xunit.Abstractions;

namespace CodeLooper.Tests;

/// <summary>
/// "How evenly you play" (next to the smart loop switch): the stricter levels still find an even player's phrase
/// whole, and no longer find a loop in playing that only looks like a repeat. The default is "even"
/// (<see cref="PlayerAccuracy.Steady"/>), which <see cref="SloppyPlayingTests"/> and <see cref="LoopFinderTests"/>
/// use; the original, forgiving tuning is still there for very uneven playing.
/// </summary>
public class PlayerAccuracyTests
{
    private const int Fs = Take.Fs;
    private readonly ITestOutputHelper _out;
    public PlayerAccuracyTests(ITestOutputHelper output) => _out = output;

    private static readonly double[][] FourChords = { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D };
    private static readonly double[][] TwoChords = { SloppyPlayer.Am, SloppyPlayer.Am, SloppyPlayer.G, SloppyPlayer.G };
    private static readonly double[][] PowerChords = { SloppyPlayer.E5, SloppyPlayer.G5, SloppyPlayer.A5, SloppyPlayer.G5 };

    private sealed record Played(SloppyPlayer P, int TakeStart, int End, double Phrase);

    /// <summary>A take: record pressed near the first strum, stop near the end of the second pass.</summary>
    private static Played Strummed(int seed, double[][] chords, string pattern, int passes, double bpm,
                                   double timingMs, double drift, bool distort = false)
    {
        double phrase = 60.0 / bpm * 4 * chords.Length;
        var p = new SloppyPlayer(phrase * (passes + 1) + 3, seed) { Bpm = bpm, TimingMs = timingMs, DriftPercent = drift };
        double start = 0.6;
        p.Progression(start, chords, pattern, passes + 1);
        if (distort) p.Take.Distort(5);
        int takeStart = (int)((start + p.Uniform(-0.2, 0.05)) * Fs);
        int end = Math.Min(p.Take.Audio.Length, (int)((p.PassStarts[passes] + p.Uniform(-0.35, 0.6)) * Fs));
        return new Played(p, takeStart, end, phrase);
    }

    private static readonly (string Name, Func<int, double, double, Played> Make)[] Phrases =
    {
        ("4 chords, folk strum", (s, ms, d) => Strummed(s, FourChords, "D-DU-UDU", 2, 100 + s % 4 * 10, ms, d)),
        ("4 chords, distorted", (s, ms, d) => Strummed(s, FourChords, "DUDUDUDU", 2, 105 + s % 3 * 10, ms, d, distort: true)),
        ("power chords, punk", (s, ms, d) => Strummed(s, PowerChords, "DDDDDDDD", 2, 140 + s % 3 * 15, ms, d, distort: true)),
        ("2 chords of 2 bars", (s, ms, d) => Strummed(s, TwoChords, "D-DU-UDU", 2, 95 + s % 4 * 10, ms, d)),
    };

    /// <summary>Playing with no phrase repeated, but parts of it alike (same strum, same chords in places).</summary>
    private static readonly (string Name, Func<int, double, double, Played> Make)[] NoRepeat =
    {
        ("8 random chords", (s, ms, d) =>
        {
            var all = new[] { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D, SloppyPlayer.Am };
            var r = new Random(s);
            var chords = Enumerable.Range(0, 8).Select(_ => all[r.Next(all.Length)]).ToArray();
            return Strummed(s, chords, s % 2 == 0 ? "D-DU-UDU" : "DUDUDUDU", 1, 100 + s % 3 * 10, ms, d);
        }),
        ("same strum, other chords", (s, ms, d) =>
        {
            var chords = new[] { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D,
                                 SloppyPlayer.Am, SloppyPlayer.C, SloppyPlayer.D, SloppyPlayer.G };
            return Strummed(s, chords, s % 2 == 0 ? "D-DU-UDU" : "DUDUDUDU", 1, 100 + s % 3 * 10, ms, d);
        }),
        ("verse running into a chorus", (s, ms, d) =>
        {
            var chords = new[] { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D,
                                 SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D, SloppyPlayer.Em };
            return Strummed(s, chords, s % 2 == 0 ? "D-DU-UDU" : "DUDUDUDU", 1, 100 + s % 3 * 10, ms, d);
        }),
    };

    private static LoopMatch? Find(Played t, LoopTolerance tol, bool recent) => recent
        ? LoopFinder.FindRecent(t.P.Take.Audio.AsSpan(0, t.End), Fs, tolerance: tol)
        : LoopFinder.FindInTake(t.P.Take.Audio.AsSpan(0, t.End), Fs, t.TakeStart, tolerance: tol);

    [Fact]
    public void The_default_is_even()
    {
        var s = new AppSettings();
        Assert.Equal(nameof(PlayerAccuracy.Steady), s.PlayerAccuracy);
        Assert.Same(LoopTolerance.Steady, s.LoopTolerance);
        Assert.Same(LoopTolerance.Steady, LoopTolerance.Default);

        // a settings file from before the option, or with a value this version does not know
        Assert.Same(LoopTolerance.Steady, JsonSerializer.Deserialize<AppSettings>("{}")!.LoopTolerance);
        s.PlayerAccuracy = "Sloppy";
        Assert.Same(LoopTolerance.Steady, s.LoopTolerance);
        s.PlayerAccuracy = nameof(PlayerAccuracy.Loose);
        Assert.Same(LoopTolerance.Loose, s.LoopTolerance);
        s.PlayerAccuracy = nameof(PlayerAccuracy.Tight);
        Assert.Same(LoopTolerance.Tight, s.LoopTolerance);

        // "loose" is the looper's original tuning, unchanged
        Assert.Equal(new LoopTolerance(16, 4, 0.5, 0.55), LoopTolerance.Loose);
        Assert.True(double.IsNegativeInfinity(LoopTolerance.Loose.WorstStretch));
    }

    [Fact]
    public void Each_level_is_stricter_than_the_one_before()
    {
        var levels = Enum.GetValues<PlayerAccuracy>().Select(LoopTolerance.For).ToArray();
        for (int i = 1; i < levels.Length; i++)
        {
            Assert.True(levels[i].MaxShift <= levels[i - 1].MaxShift);
            Assert.True(levels[i].MaxStep <= levels[i - 1].MaxStep);
            Assert.True(levels[i].MinConfidence > levels[i - 1].MinConfidence);
            Assert.True(levels[i].RecentConfidence > levels[i - 1].RecentConfidence);
            Assert.True(levels[i].WorstStretch > levels[i - 1].WorstStretch);
        }
    }

    /// <summary>
    /// A player as even as the level says (the Timing tab's "even" is ±15 ms, "very even" ±8 ms) keeps the
    /// whole progression, by the smart loop and by "loop what I just played"; never a bar or a beat of it.
    /// </summary>
    [Theory]
    [InlineData(PlayerAccuracy.Steady, 15, 2.0)]
    [InlineData(PlayerAccuracy.Tight, 8, 1.0)]
    public void An_even_player_keeps_the_whole_progression(PlayerAccuracy accuracy, double timingMs, double drift)
    {
        const int seeds = 5;
        var tol = LoopTolerance.For(accuracy);
        foreach (bool recent in new[] { false, true })
        {
            int whole = 0, total = 0;
            foreach (var (name, make) in Phrases)
            {
                int found = 0;
                for (int s = 1; s <= seeds; s++)
                {
                    var t = make(s, timingMs, drift);
                    var m = Find(t, tol, recent);
                    total++;
                    if (m is null) continue;
                    double ratio = m.Length / (double)Fs / t.Phrase;
                    Assert.True(Math.Abs(ratio - 1) < 0.1, $"{name}, seed {s}: {m.Length / (double)Fs:F2} s of {t.Phrase:F2} s");
                    found++;
                }
                whole += found;
                _out.WriteLine($"{(recent ? "loop played" : "smart loop "),-13} {accuracy,-6} {name,-26} {found}/{seeds}");
            }
            Assert.True(whole >= total * 0.85, $"{accuracy}, {(recent ? "recent" : "take")}: whole only {whole} of {total}");
        }
    }

    /// <summary>
    /// The loose default forgives a bar that differs; this is what lets it now and then take playing that only
    /// looks like a repeat. The stricter levels find nothing there.
    /// </summary>
    [Theory]
    [InlineData(PlayerAccuracy.Steady, 12)]
    [InlineData(PlayerAccuracy.Tight, 6)]
    public void Stricter_levels_find_no_loop_where_nothing_repeats(PlayerAccuracy accuracy, double timingMs)
    {
        const int seeds = 6;
        var tol = LoopTolerance.For(accuracy);
        foreach (var (name, make) in NoRepeat)
            for (int s = 1; s <= seeds; s++)
            {
                var t = make(s, timingMs, 1);
                var m = Find(t, tol, recent: false);
                Assert.True(m is null, $"{name}, seed {s}: smart loop found {m?.Length / (double)Fs:F2} s");
                // "loop what I just played" looks at the end only: the verse that runs into the chorus does
                // repeat there (C G D, C G D), so only the other two have nothing to find
                if (name.StartsWith("verse")) continue;
                m = Find(t, tol, recent: true);
                Assert.True(m is null, $"{name}, seed {s}: loop what I played found {m?.Length / (double)Fs:F2} s");
            }
    }
}
