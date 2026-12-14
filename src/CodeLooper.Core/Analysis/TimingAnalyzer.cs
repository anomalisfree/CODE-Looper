namespace CodeLooper.Analysis;

public enum TimingResult
{
    Ok,
    /// <summary>Too short a take or too few notes to say anything.</summary>
    TooFewNotes,
    /// <summary>The notes do not fall on any grid of the beat (free playing, or the beat is not what it seems).</summary>
    NoGrid,
}

/// <summary>Where a note sits among the beats.</summary>
public enum BeatKind { Downbeat, Beat, Between }

/// <param name="Seconds">From the start of the take.</param>
/// <param name="OffsetMs">From its grid line (negative: early). With no audible grid, from the player's own average.</param>
/// <param name="DeviationMs">From where the neighbouring notes put the beat: the unevenness itself.</param>
public sealed record TimingNote(double Seconds, double OffsetMs, double DeviationMs, BeatKind Kind);

/// <summary>How evenly a take was played.</summary>
/// <param name="Subdivision">Grid steps per beat the notes were played on: 1 quarters, 2 eighths, 3 triplets, 4 sixteenths.</param>
/// <param name="SpreadMs">Typical deviation of a note from the beat, ms (a robust standard deviation).</param>
/// <param name="MeanMs">Median offset from the grid, ms (negative: ahead of the beat). Only means something when <paramref name="Referenced"/>.</param>
/// <param name="Referenced">The player heard the grid (loops, metronome, count-in) while playing.</param>
/// <param name="DriftPercent">How much faster (+) or slower (−) than the grid the take went, percent.</param>
/// <param name="DriftMs">How far the timing moved against the grid from the start of the take to its end, ms.</param>
/// <param name="DownbeatShiftMs">Notes on the first beat of a bar against those on the other beats, ms (negative:
/// earlier); NaN when there are too few of either.</param>
/// <param name="BetweenShiftMs">Notes between the beats against those on the beats, ms; NaN when too few.</param>
public sealed record TimingReport(
    TimingResult Result, int Notes, double Seconds, int Subdivision,
    double SpreadMs, double MeanMs, bool Referenced, double DriftPercent, double DriftMs,
    double DownbeatShiftMs, double BetweenShiftMs, IReadOnlyList<TimingNote> NoteList)
{
    public static TimingReport Nothing(TimingResult result, int notes, double seconds, bool referenced) =>
        new(result, notes, seconds, 0, 0, 0, referenced, 0, 0, double.NaN, double.NaN, Array.Empty<TimingNote>());
}

/// <summary>
/// Timing of a take against the beat grid: finds the attacks (as the smart loop does), works out whether they were
/// played on quarters, eighths, triplets or sixteenths, follows slow drift (so a tempo that wanders does not count
/// as uneven notes) and sums up how far notes are from the beat, whether the player is ahead or behind, how the
/// tempo moved and which beats are off.
/// </summary>
public static class TimingAnalyzer
{
    public const int MinNotes = 8;
    public const double MinSeconds = 2.5;

    private static readonly int[] Subdivisions = { 1, 2, 3, 4 };
    /// <summary>A finer grid fits any playing a little better: it has to fit clearly better to be chosen.</summary>
    private static readonly double[] Penalty = { 1.0, 1.12, 1.3, 1.38 };

    /// <param name="x">Input audio; <paramref name="xStart"/> is the musical time of x[0].</param>
    /// <param name="takeStart">Musical time the take began (notes before it are not counted).</param>
    /// <param name="takeEnd">Musical time it ended.</param>
    /// <param name="gridAnchor">Musical time of a bar start of the grid.</param>
    /// <param name="beatLength">Beat length, frames.</param>
    public static TimingReport Analyze(ReadOnlySpan<float> x, int sampleRate, long xStart, long takeStart, long takeEnd,
                                       double gridAnchor, double beatLength, int beatsPerBar, bool referenced)
    {
        double seconds = (takeEnd - takeStart) / (double)sampleRate;
        if (seconds < MinSeconds || beatLength < sampleRate * 0.15 || beatLength > sampleRate * 3)
            return TimingReport.Nothing(TimingResult.TooFewNotes, 0, seconds, referenced);

        var attacks = Attacks(x, sampleRate)
            .Select(a => xStart + a)
            .Where(t => t >= takeStart - sampleRate / 50 && t < takeEnd - sampleRate / 40)
            .Select(t => (double)t)
            .ToArray();
        if (attacks.Length < MinNotes) return TimingReport.Nothing(TimingResult.TooFewNotes, attacks.Length, seconds, referenced);

        Fit? best = null;
        double bestScore = double.MaxValue;
        for (int i = 0; i < Subdivisions.Length; i++)
        {
            var fit = FitGrid(attacks, sampleRate, gridAnchor, beatLength / Subdivisions[i]);
            // two notes on one grid line: the grid is too coarse for what was played
            double shared = 1 - fit.Index.Distinct().Count() / (double)fit.Index.Length;
            double score = fit.Sigma * Penalty[i] * (1 + 3 * shared);
            if (score < bestScore) { bestScore = score; best = fit with { Subdivision = Subdivisions[i] }; }
        }
        var f = best!;
        double stepMs = beatLength / f.Subdivision * 1000.0 / sampleRate;
        double sigmaMs = f.Sigma * 1000.0 / sampleRate;
        // Notes spread like random times around the grid: there is no beat to compare with.
        if (sigmaMs > 0.19 * stepMs || sigmaMs > 70)
            return TimingReport.Nothing(TimingResult.NoGrid, attacks.Length, seconds, referenced);

        double ms = 1000.0 / sampleRate;
        double median = Median(f.Offset);
        var notes = new TimingNote[attacks.Length];
        var kinds = new List<double>[3] { new(), new(), new() };
        for (int i = 0; i < attacks.Length; i++)
        {
            long k = f.Index[i];
            long beat = FloorDiv(k, f.Subdivision);
            var kind = k - beat * f.Subdivision != 0 ? BeatKind.Between
                     : Mod(beat, beatsPerBar) == 0 ? BeatKind.Downbeat : BeatKind.Beat;
            double dev = f.Offset[i] - f.Trend[i];
            notes[i] = new TimingNote((attacks[i] - takeStart) / sampleRate,
                                      (referenced ? f.Offset[i] : f.Offset[i] - median) * ms, dev * ms, kind);
            kinds[(int)kind].Add(dev * ms);
        }

        // Drift: the trend's straight-line slope over the take.
        double slope = Slope(attacks, f.Trend); // frames per frame
        double span = attacks[^1] - attacks[0];
        double driftMs = slope * span * ms;
        double driftPercent = -slope * 100;

        const int few = 3;
        var onBeats = kinds[0].Concat(kinds[1]).ToList();
        double downbeat = kinds[0].Count >= few && kinds[1].Count >= few ? Median(kinds[0]) - Median(kinds[1]) : double.NaN;
        double between = kinds[2].Count >= few && onBeats.Count >= few ? Median(kinds[2]) - Median(onBeats) : double.NaN;

        return new TimingReport(TimingResult.Ok, attacks.Length, seconds, f.Subdivision, sigmaMs,
                                referenced ? median * ms : 0, referenced, driftPercent, driftMs, downbeat, between, notes);
    }

    // ------------------------------------------------------------------ attacks

    /// <summary>
    /// Sample positions of the note attacks: the peaks of the spectral onset strength (one per 90 ms at most, a strum
    /// is one note), each placed on the sharpest rise of the high-frequency energy (the pick).
    /// </summary>
    internal static List<int> Attacks(ReadOnlySpan<float> x, int sampleRate)
    {
        var result = new List<int>();
        var f = LoopFinder.Features.Extract(x, sampleRate);
        if (f.Count < 8 || !f.HasSignal) return result;
        var o = f.Onset;
        const int radius = 4;
        var peaks = new List<int>();
        for (int i = 1; i < f.Count - 1; i++)
        {
            double v = o[i];
            if (v <= 0) continue;
            bool top = true;
            for (int k = -radius; k <= radius && top; k++)
            {
                int j = i + k;
                if (k == 0 || j < 0 || j >= f.Count) continue;
                if (o[j] > v || (o[j] == v && j < i)) top = false;
            }
            if (top) peaks.Add(i);
        }
        if (peaks.Count == 0) return result;

        // Notes stand out among the peaks; the bumps of ringing strings are far weaker. Compare with the strong ones.
        var strengths = peaks.Select(i => o[i]).OrderBy(v => v).ToArray();
        double strong = strengths[(int)(0.9 * (strengths.Length - 1))];
        double threshold = 0.15 * strong;
        double floor = NoiseFloor(x, sampleRate);
        foreach (int i in peaks)
        {
            if (o[i] < threshold) continue;
            int a = AttackTime(x, f.Hop * i + f.Window / 2, sampleRate);
            if (a < 0) continue;
            if (result.Count > 0 && a - result[^1] < sampleRate * 6 / 100) continue;
            if (!Louder(x, a, sampleRate, floor)) continue;
            result.Add(a);
        }
        return result;
    }

    /// <summary>
    /// Where the attack near <paramref name="center"/> begins, to the millisecond: the pick is a burst of high
    /// frequencies (the sample-to-sample difference). Takes its loudest millisecond within ±30 ms and goes back to
    /// the first millisecond of the 30 ms before it that rises well above what rang before (for a strum, its first
    /// string). −1 when there is no clear burst.
    /// </summary>
    internal static int AttackTime(ReadOnlySpan<float> x, int center, int sampleRate)
    {
        int ms = Math.Max(1, sampleRate / 1000);
        int from = center - 110 * ms, to = center + 32 * ms;
        if (from < 1) from = 1;
        if (to > x.Length) to = x.Length;
        int blocks = (to - from) / ms;
        if (blocks < 60) return -1;
        var e = new double[blocks];
        for (int k = 0; k < blocks; k++)
        {
            double sum = 0;
            int b0 = from + k * ms;
            for (int i = 0; i < ms; i++) { double d = x[b0 + i] - x[b0 + i - 1]; sum += d * d; }
            e[k] = sum / ms;
        }
        int c = (center - from) / ms;
        int peak = -1;
        for (int k = Math.Max(0, c - 30); k < Math.Min(blocks, c + 31); k++)
            if (peak < 0 || e[k] > e[peak]) peak = k;
        if (peak < 0) return -1;

        // what rang before: the quieter part of 35-80 ms before the peak
        int b1 = Math.Max(0, peak - 80), b2 = Math.Max(0, peak - 35);
        if (b2 - b1 < 10) return -1;
        var before = e[b1..b2].OrderBy(v => v).ToArray();
        double bg = before[before.Length / 4];
        if (e[peak] < 8 * bg + 1e-12) return -1;
        double threshold = Math.Max(6 * bg, 0.2 * e[peak]);
        int first = peak;
        for (int k = Math.Max(0, peak - 30); k <= peak; k++)
            if (e[k] >= threshold) { first = k; break; }
        return from + first * ms;
    }

    /// <summary>
    /// A note does not make it quieter: the 35 ms after the attack carry at least the energy of the 35 ms before (a
    /// soft up-strum restarts strings that still ring, it adds little). A string stopped or muted (a click as the
    /// sound ends) leaves less.
    /// </summary>
    private static bool Louder(ReadOnlySpan<float> x, int a, int sampleRate, double floor)
    {
        int w = sampleRate * 35 / 1000, gap = sampleRate * 2 / 1000;
        double before = Energy(x, a - gap - w, a - gap), after = Energy(x, a + 2 * gap, a + 2 * gap + w);
        return after > 1.05 * before + floor;
    }

    private static double Energy(ReadOnlySpan<float> x, int from, int to)
    {
        from = Math.Max(0, from);
        to = Math.Min(x.Length, to);
        if (to <= from) return 0;
        double e = 0;
        for (int i = from; i < to; i++) e += x[i] * x[i];
        return e / (to - from);
    }

    /// <summary>The energy of the quietest 50 ms of the take (hiss): notes have to be well above it.</summary>
    private static double NoiseFloor(ReadOnlySpan<float> x, int sampleRate)
    {
        int w = sampleRate / 20;
        double min = double.MaxValue;
        for (int i = 0; i + w <= x.Length; i += w) min = Math.Min(min, Energy(x, i, i + w));
        return min == double.MaxValue ? 0 : 4 * min;
    }

    // ------------------------------------------------------------------ grid

    private sealed record Fit(double[] Offset, double[] Trend, long[] Index, double Sigma)
    {
        public int Subdivision { get; init; }
    }

    /// <summary>
    /// Puts each attack on its grid line, following the player's slow drift. In time order each note goes to the line
    /// nearest to where the notes of the last two seconds put the beat, so a tempo that runs away keeps its lines;
    /// then the "trend" is the running median of the offsets over ±2 s, and the lines are chosen around it again.
    /// </summary>
    private static Fit FitGrid(double[] t, int sampleRate, double anchor, double step)
    {
        int n = t.Length;
        var trend = new double[n];
        var offset = new double[n];
        var index = new long[n];
        double half = 2.0 * sampleRate;
        var window = new List<double>();
        int back = 0;
        for (int i = 0; i < n; i++)
        {
            while (t[back] < t[i] - half) back++;
            window.Clear();
            for (int j = back; j < i; j++) window.Add(offset[j]);
            double expected = window.Count > 0 ? Median(window) : 0;
            long k = (long)Math.Round((t[i] - anchor - expected) / step);
            index[i] = k;
            offset[i] = t[i] - anchor - k * step;
        }
        for (int pass = 0; pass < 2; pass++)
        {
            int lo = 0, hi = 0;
            for (int i = 0; i < n; i++)
            {
                while (t[lo] < t[i] - half) lo++;
                while (hi < n && t[hi] <= t[i] + half) hi++;
                window.Clear();
                for (int j = lo; j < hi; j++) window.Add(offset[j]);
                trend[i] = Median(window);
            }
            for (int i = 0; i < n; i++)
            {
                long k = (long)Math.Round((t[i] - anchor - trend[i]) / step);
                index[i] = k;
                offset[i] = t[i] - anchor - k * step;
            }
        }
        var dev = new double[n];
        for (int i = 0; i < n; i++) dev[i] = offset[i] - trend[i];
        return new Fit(offset, trend, index, RobustSigma(dev));
    }

    // ------------------------------------------------------------------ statistics

    internal static double Median(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return 0;
        var s = v.OrderBy(a => a).ToArray();
        int m = s.Length / 2;
        return s.Length % 2 == 1 ? s[m] : 0.5 * (s[m - 1] + s[m]);
    }

    /// <summary>Standard deviation from the median absolute deviation: a few stray notes do not change it.</summary>
    internal static double RobustSigma(IReadOnlyList<double> v)
    {
        double m = Median(v);
        return 1.4826 * Median(v.Select(a => Math.Abs(a - m)).ToArray());
    }

    private static double Slope(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average(), sxy = 0, sxx = 0;
        for (int i = 0; i < x.Length; i++) { sxy += (x[i] - mx) * (y[i] - my); sxx += (x[i] - mx) * (x[i] - mx); }
        return sxx > 0 ? sxy / sxx : 0;
    }

    private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    private static long Mod(long a, long b) => ((a % b) + b) % b;
}
