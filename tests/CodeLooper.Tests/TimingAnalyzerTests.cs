using CodeLooper.Analysis;
using Xunit.Abstractions;

namespace CodeLooper.Tests;

/// <summary>
/// Synthetic playing with known timing: every strum is put at its grid line plus a known error, so the analysis
/// can be checked against the truth (spread, ahead / behind, drift, which beats are off, the grid itself).
/// </summary>
public class TimingAnalyzerTests
{
    private const int Fs = Take.Fs;
    private readonly ITestOutputHelper _out;
    public TimingAnalyzerTests(ITestOutputHelper output) => _out = output;

    private static readonly double[] Em = { 82.4, 123.5, 164.8, 196.0, 246.9, 329.6 };
    private static readonly double[] G = { 98.0, 123.5, 146.8, 196.0, 246.9, 392.0 };

    /// <summary>What was played and how the take is framed for the analysis.</summary>
    private sealed record Played(float[] Audio, double Start, double End, double Beat, List<double> ErrorsMs);

    /// <param name="pattern">One character per grid step of a beat: D down strum, U up strum, N a single note, '-' rest.</param>
    /// <param name="biasMs">Systematic error of a step (beat number, step in the beat) on top of the random one.</param>
    /// <param name="tempo">Player's tempo against the grid (1.02: 2 % faster).</param>
    private static Played Play(int seed, double bpm, double seconds, string pattern, double jitterMs,
                               Func<int, int, double>? biasMs = null, double tempo = 1, bool distort = false)
    {
        var take = new Take(seconds + 2, seed);
        var rng = new Random(seed * 31 + 7);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        double start = 0.6, beat = 60.0 / bpm, step = beat / pattern.Length;
        var errors = new List<double>();
        for (int b = 0; ; b++)
        {
            if (start + b * beat > start + seconds) break;
            var chord = b / 4 % 2 == 0 ? Em : G;
            for (int s = 0; s < pattern.Length; s++)
            {
                char c = pattern[s];
                if (c == '-') continue;
                double err = Math.Clamp(Gauss() * jitterMs, -2.5 * jitterMs, 2.5 * jitterMs) + (biasMs?.Invoke(b, s) ?? 0);
                double at = start + (b * beat + s * step) / tempo + err / 1000;
                if (at > start + seconds) break;
                errors.Add(err);
                if (c == 'N') take.Note(at, chord[rng.Next(chord.Length)] * 2, 0.3, decay: 3.5, length: 0.9);
                else Strum(take, rng, at, chord, c == 'D', c == 'D' ? 0.32 : 0.2);
            }
        }
        if (distort) take.Distort(5);
        return new Played(take.Audio, start, start + seconds, beat, errors);
    }

    private static void Strum(Take take, Random rng, double at, double[] chord, bool down, double amp)
    {
        double sweep = 0.010 + 0.015 * rng.NextDouble();
        var strings = down ? chord : chord.Reverse().Take(4).ToArray();
        for (int i = 0; i < strings.Length; i++)
            take.Note(at + sweep * i / (strings.Length - 1), strings[i], amp * (0.7 + 0.3 * rng.NextDouble()) / Math.Sqrt(strings.Length),
                      decay: 3.2, length: 0.8);
    }

    private TimingReport Analyze(Played p, bool referenced = true, int beatsPerBar = 4)
    {
        var r = TimingAnalyzer.Analyze(p.Audio, Fs, 0, (long)((p.Start - 0.05) * Fs), (long)((p.End + 0.2) * Fs),
                                       p.Start * Fs, p.Beat * Fs, beatsPerBar, referenced);
        double trueSigma = TimingAnalyzer.RobustSigma(p.ErrorsMs);
        _out.WriteLine($"{r.Result}: notes {r.Notes} (played {p.ErrorsMs.Count}), grid 1/{r.Subdivision}, spread {r.SpreadMs:0.0} ms " +
                       $"(true {trueSigma:0.0}), mean {r.MeanMs:+0.0;-0.0} ms, drift {r.DriftPercent:+0.00;-0.00} % ({r.DriftMs:+0;-0} ms), " +
                       $"downbeats {r.DownbeatShiftMs:+0.0;-0.0}, between {r.BetweenShiftMs:+0.0;-0.0}");
        return r;
    }

    [Theory]
    [InlineData(4.0, 1)]
    [InlineData(12.0, 2)]
    [InlineData(25.0, 3)]
    [InlineData(12.0, 4)]
    public void Spread_of_even_eighths_is_what_was_played(double jitterMs, int seed)
    {
        var p = Play(seed, 96 + seed * 6, 14, "DU", jitterMs);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(2, r.Subdivision);
        Assert.InRange(r.Notes, p.ErrorsMs.Count - 2, p.ErrorsMs.Count + 1);
        double truth = TimingAnalyzer.RobustSigma(p.ErrorsMs);
        Assert.InRange(r.SpreadMs, truth * 0.7 - 2, truth * 1.3 + 2.5);
        Assert.InRange(r.MeanMs, -4, 4);
        Assert.InRange(r.DriftPercent, -0.5, 0.5);
    }

    [Fact]
    public void Distorted_strums_are_measured_as_well()
    {
        var p = Play(5, 120, 12, "DU", 10, distort: true);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(2, r.Subdivision);
        double truth = TimingAnalyzer.RobustSigma(p.ErrorsMs);
        Assert.InRange(r.SpreadMs, truth * 0.7 - 2, truth * 1.3 + 2.5);
    }

    [Theory]
    [InlineData(-15.0)]
    [InlineData(18.0)]
    public void Playing_ahead_or_behind_the_beat_is_found(double biasMs)
    {
        var p = Play(7, 100, 12, "DU", 6, (_, _) => biasMs);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.InRange(r.MeanMs, biasMs - 4, biasMs + 4);
        Assert.InRange(r.SpreadMs, 2, 10);
    }

    [Fact]
    public void Without_an_audible_beat_offsets_are_from_the_players_own_average()
    {
        var p = Play(8, 100, 12, "DU", 6, (_, _) => 20);
        var r = Analyze(p, referenced: false);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(0, r.MeanMs);
        Assert.InRange(r.NoteList.Select(n => n.OffsetMs).OrderBy(v => v).ElementAt(r.Notes / 2), -3, 3);
    }

    [Theory]
    [InlineData(1.02)]
    [InlineData(0.985)]
    public void A_tempo_that_runs_away_is_drift_not_unevenness(double tempo)
    {
        var p = Play(9, 100, 14, "DU", 6, tempo: tempo);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        double percent = (tempo - 1) * 100;
        Assert.InRange(r.DriftPercent, percent - 0.6, percent + 0.6);
        Assert.InRange(r.SpreadMs, 2, 12);
    }

    [Fact]
    public void Shuffle_is_heard_on_triplets()
    {
        var p = Play(10, 92, 14, "D-U", 8);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(3, r.Subdivision);
        Assert.InRange(r.SpreadMs, 3, 13);
    }

    [Fact]
    public void Sixteenths_are_heard_on_sixteenths()
    {
        var p = Play(11, 84, 12, "DUDU", 6);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(4, r.Subdivision);
        Assert.InRange(r.SpreadMs, 2, 10);
    }

    [Fact]
    public void Quarter_notes_stay_on_quarters()
    {
        var p = Play(12, 100, 14, "D", 8);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(1, r.Subdivision);
    }

    [Fact]
    public void Rushed_downbeats_are_pointed_out()
    {
        var p = Play(13, 100, 16, "DU", 6, (b, s) => s == 0 && b % 4 == 0 ? -20 : 0);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.InRange(r.DownbeatShiftMs, -27, -13);
        Assert.InRange(r.BetweenShiftMs, -6, 6);
    }

    [Fact]
    public void Late_notes_between_the_beats_are_pointed_out()
    {
        var p = Play(14, 100, 16, "DU", 6, (_, s) => s == 1 ? 22 : 0);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(2, r.Subdivision);
        Assert.InRange(r.BetweenShiftMs, 15, 29);
    }

    [Fact]
    public void Two_beat_bars_count_their_own_downbeats()
    {
        var p = Play(15, 100, 14, "DU", 6, (b, s) => s == 0 && b % 2 == 0 ? -18 : 0);
        var r = Analyze(p, beatsPerBar: 2);
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.InRange(r.DownbeatShiftMs, -25, -11);
    }

    /// <summary>
    /// The sloppy guitarist of the smart-loop tests: missed and extra (muted) strums, a tempo that wanders by 3 %, chord
    /// changes that come late. The spread found follows how loose the hands were.
    /// </summary>
    [Theory]
    [InlineData(6.0, 21, false)]
    [InlineData(14.0, 22, false)]
    [InlineData(25.0, 23, false)]
    [InlineData(14.0, 24, true)]
    public void Sloppy_strumming_is_rated_by_how_loose_it_was(double timingMs, int seed, bool distort)
    {
        var p = new SloppyPlayer(24, seed) { Bpm = 100, TimingMs = timingMs };
        var chords = new[] { SloppyPlayer.Em, SloppyPlayer.C, SloppyPlayer.G, SloppyPlayer.D };
        double end = p.Progression(0.6, chords, "D-DU-UDU", 2);
        if (distort) p.Take.Distort(5);
        var r = TimingAnalyzer.Analyze(p.Take.Audio, Fs, 0, (long)(0.55 * Fs), (long)(end * Fs), 0.6 * Fs, 0.6 * Fs, 4, referenced: false);
        _out.WriteLine($"{r.Result}: notes {r.Notes}, grid 1/{r.Subdivision}, spread {r.SpreadMs:0.0} ms (hands {timingMs} ms), " +
                       $"drift {r.DriftPercent:+0.00;-0.00} %, downbeats {r.DownbeatShiftMs:+0.0;-0.0}, between {r.BetweenShiftMs:+0.0;-0.0}");
        Assert.Equal(TimingResult.Ok, r.Result);
        Assert.Equal(2, r.Subdivision);
        Assert.InRange(r.SpreadMs, timingMs * 0.6, timingMs * 1.5 + 5);
    }

    [Fact]
    public void Free_noodling_has_no_grid()
    {
        var take = new Take(16, 16);
        take.Noodle(0.5, 15.5);
        var r = TimingAnalyzer.Analyze(take.Audio, Fs, 0, Fs / 2, (long)(15.6 * Fs), 0.5 * Fs, 0.6 * Fs, 4, true);
        _out.WriteLine($"{r.Result}: notes {r.Notes}, grid 1/{r.Subdivision}, spread {r.SpreadMs:0.0} ms");
        Assert.Equal(TimingResult.NoGrid, r.Result);
    }

    [Fact]
    public void A_few_notes_are_not_enough()
    {
        var p = Play(17, 100, 2.6, "D", 5);
        var r = Analyze(p);
        Assert.Equal(TimingResult.TooFewNotes, r.Result);
    }

    [Fact]
    public void Single_notes_are_measured_like_strums()
    {
        var p = Play(18, 110, 12, "NN", 10);
        var r = Analyze(p);
        Assert.Equal(TimingResult.Ok, r.Result);
        double truth = TimingAnalyzer.RobustSigma(p.ErrorsMs);
        Assert.InRange(r.SpreadMs, truth * 0.7 - 2, truth * 1.3 + 2.5);
    }
}
