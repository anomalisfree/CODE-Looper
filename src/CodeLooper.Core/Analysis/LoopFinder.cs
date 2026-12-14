namespace CodeLooper.Analysis;

/// <summary>A repeated phrase found in a buffer: one repetition, from <see cref="Start"/> for <see cref="Length"/> samples.</summary>
/// <param name="Start">First sample of the chosen repetition (just before the attack the phrase starts with).</param>
/// <param name="Length">Phrase length in samples (the loop length).</param>
/// <param name="Confidence">How alike the repetitions are, 0..1.</param>
/// <param name="Repeats">How many times the phrase was played (approximately).</param>
/// <param name="Beats">Estimated beats in the phrase.</param>
public sealed record LoopMatch(int Start, int Length, double Confidence, int Repeats, double Beats);

/// <summary>
/// How evenly the player repeats a phrase: the more even, the less two passes may differ and still count as the
/// same phrase, so that a loop is not "found" in playing that only looks alike. <see cref="Loose"/> is the
/// original tuning, <see cref="Steady"/> the default.
/// </summary>
public enum PlayerAccuracy { Loose = 0, Steady = 1, Tight = 2 }

/// <summary>What two passes of a phrase may differ by (see <see cref="LoopFinder"/>).</summary>
/// <param name="MaxShift">How far the later pass may sit off the earlier one, 10 ms frames.</param>
/// <param name="MaxStep">How much that offset may change from one 0.5 s block to the next, frames.</param>
/// <param name="MinConfidence">Similarity a phrase played twice needs (more repeats need more, see Needed).</param>
/// <param name="RecentConfidence">Similarity of the last two passes for "loop what I just played".</param>
/// <param name="WorstStretch">Similarity no 2 s stretch of the two passes may fall below. Playing that is only
/// partly alike (the same strum over other chords, a verse that runs into a chorus) can still reach the mean, but
/// somewhere it does not repeat at all; a steady player's real repeats have no such stretch. Off in the original
/// tuning, where a missed or extra strum may make a bar differ.</param>
public sealed record LoopTolerance(int MaxShift, int MaxStep, double MinConfidence, double RecentConfidence,
                                   double WorstStretch = double.NegativeInfinity)
{
    /// <summary>The original tuning: timing ±18 ms around the beat and a tempo that drifts by 3 % still match.</summary>
    public static readonly LoopTolerance Loose = new(16, 4, 0.5, 0.55);

    /// <summary>What the looper uses unless told otherwise: a false loop has to be noticed and undone, a
    /// missed one only leaves the loop as pressed, so the default is the stricter <see cref="Steady"/>.</summary>
    public static LoopTolerance Default => Steady;

    public static LoopTolerance For(PlayerAccuracy accuracy) => accuracy switch
    {
        PlayerAccuracy.Loose => Loose,
        PlayerAccuracy.Tight => Tight,
        _ => Steady,
    };

    /// <summary>Notes within about ±15 ms of the beat, tempo holds: every 2 s of the repeat must match too.</summary>
    public static readonly LoopTolerance Steady = new(16, 4, 0.55, 0.58, 0.30);

    /// <summary>Notes within about ±8 ms, as when playing to a click: the later pass may drift by 60 ms at most.</summary>
    public static readonly LoopTolerance Tight = new(6, 2, 0.56, 0.6, 0.40);

    /// <summary>Length of the stretch <see cref="WorstStretch"/> is measured over, 0.5 s blocks.</summary>
    internal const int StretchBlocks = 4;

    internal string Describe(double worst) =>
        double.IsNegativeInfinity(WorstStretch) ? "" : $" worst 2 s {worst:F3} floor {WorstStretch:F2}";
}

/// <summary>
/// Finds a phrase that was played several times in a row and cuts exactly one repetition of it.
/// <para>
/// The audio is reduced to 10 ms frames of band loudness, note onsets and the twelve pitch classes (chroma, so
/// that chords strummed alike still differ). Self-similarity over lag proposes phrase lengths; each candidate
/// is then checked block by block with the later copy allowed to drift by up to ±160 ms, so a player whose
/// timing and tempo wander still matches themself. The cut points are placed just before a note attack and
/// aligned between repetitions to the sample, so the loop restarts exactly where the player started the
/// phrase again. A short crossfade with the audio around the cut hides the joint.
/// </para>
/// </summary>
public static class LoopFinder
{
    public const double DefaultMinSeconds = 1.0;

    /// <summary>
    /// The more times a short phrase seems to repeat in a long take, the surer the match must be: cutting 16 s
    /// to a 1 s scrap loses a lot of music if the "phrase" was only the strumming rhythm.
    /// </summary>
    private const double RepeatPenalty = 0.08;

    /// <summary>Ranking handicap of a lag that does not fit a whole number of times between the presses.</summary>
    private const double PressPrior = 0.06;

    /// <summary>Without a record press, how much of what was just played each lag is compared on.</summary>
    private const double RecentSpanSeconds = 6;

    /// <summary>Blocks compared when ranking candidates (16 s): enough to tell, quick on long takes.</summary>
    private const int RankBlocks = 32;

    /// <summary>Similarity a phrase needs when the take holds <paramref name="repeats"/> of it.</summary>
    internal static double Needed(double minConfidence, double repeats) =>
        Math.Min(0.85, minConfidence + RepeatPenalty * Math.Log2(Math.Max(1, repeats / 2)));

    /// <summary>A phrase must be played at least this many times (the last one may be cut short).</summary>
    private const double MinRepeats = 1.6;

    /// <summary>How similar the multiples of a shorter period must be to the best lag (see <see cref="PickWarped"/>).</summary>
    private const double NearBest = 0.92;

    /// <summary>Diagnostics (tests).</summary>
    internal static Action<string>? Trace;

    /// <summary>
    /// Finds the phrase in a take: the player pressed record at <paramref name="takeStart"/>, played the phrase
    /// about two or more times and stopped at the end of <paramref name="x"/>. Audio before
    /// <paramref name="takeStart"/> (a short pre-roll) is used only for the crossfade.
    /// Returns null when no phrase repeats clearly enough.
    /// </summary>
    public static LoopMatch? FindInTake(ReadOnlySpan<float> x, int sampleRate, int takeStart, int beatsPerBar = 4,
                                        double minSeconds = DefaultMinSeconds, LoopTolerance? tolerance = null)
    {
        var tol = tolerance ?? LoopTolerance.Default;
        var f = Features.Extract(x, sampleRate);
        int f0 = Math.Clamp(takeStart / f.Hop, 0, f.Count);
        int end = EffectiveEnd(f, f0);
        int m = end - f0;
        int minLag = Math.Max(2, (int)Math.Round(minSeconds * f.Fps));
        minLag = Math.Max(minLag, m / 32);
        int maxLag = (int)(m / MinRepeats);
        if (maxLag <= minLag + 2 || !f.HasSignal) return null;

        var rho = TakeSimilarity(f.Channels, f0, end, maxLag + 3);
        var rhoC = TakeSimilarity(f.Coarse, f0, end, maxLag + 3);
        TracePeaks(rho, minLag, maxLag, f.Fps);
        TracePeaks(rhoC, minLag, maxLag, f.Fps);
        var cache = new Dictionary<int, WarpMatch?>();
        WarpMatch? At(int lag) => lag < minLag - tol.MaxShift || lag > maxLag + tol.MaxShift ? null
            : cache.TryGetValue(lag, out var w) ? w : cache[lag] = Warp(f, f0, end, lag, tol, RankBlocks);
        // The presses are a hint: a player usually stops about where the phrase starts again.
        double Prior(int lag)
        {
            double k = Math.Max(2, Math.Round(m / (double)lag));
            return PressPrior * Math.Min(1, Math.Abs(m - k * lag) / (0.25 * lag));
        }
        var match = PickWarped(At, Candidates(rho, rhoC, minLag, maxLag), minLag, Prior);
        if (match is null) return null;
        if (match.Shift.Length >= RankBlocks) match = Warp(f, f0, end, match.Lag, tol) ?? match; // the whole path, for walking
        int lag = match.StartLag;
        double need = Needed(tol.MinConfidence, m / (double)lag);
        double worst = match.Worst(LoopTolerance.StretchBlocks);
        Trace?.Invoke($"lag {lag} ({lag / f.Fps:F3} s) score {match.Score:F3} need {need:F3}{tol.Describe(worst)} range {minLag}..{maxLag}");
        if (match.Score < need || worst < tol.WorstStretch) return null;

        int onset = FirstOnset(f, Math.Max(0, f0 - 4), end - lag);
        Trace?.Invoke($"first onset frame {onset} ({onset / f.Fps:F3} s)");
        if (onset < 0) return null;
        int b = Boundary(x, f, onset, sampleRate);
        var segment = LastRepetition(x, f, sampleRate, b, match);
        Trace?.Invoke($"segment {segment}");
        if (segment is null) return null;

        var (start, length) = segment.Value;
        int repeats = Math.Max(2, (int)((x.Length - b) / (double)length + 0.35));
        return new LoopMatch(start, length, match.Score, repeats, EstimateBeats(f, length, beatsPerBar));
    }

    /// <summary>
    /// Finds the phrase that was played over and over right up to the end of <paramref name="x"/> (no record press:
    /// "loop what I just played"). Only the two most recent repetitions are compared.
    /// </summary>
    public static LoopMatch? FindRecent(ReadOnlySpan<float> x, int sampleRate, int beatsPerBar = 4,
                                        double minSeconds = DefaultMinSeconds, double maxSeconds = 12,
                                        LoopTolerance? tolerance = null)
    {
        var tol = tolerance ?? LoopTolerance.Default;
        double minConfidence = tol.RecentConfidence;
        var f = Features.Extract(x, sampleRate);
        // stopped playing a moment before pressing: compare what was played, not the silence after it
        int n = EffectiveEnd(f, 0);
        int minLag = Math.Max(2, (int)Math.Round(minSeconds * f.Fps));
        int maxLag = Math.Min(n / 2, (int)Math.Round(maxSeconds * f.Fps));
        if (maxLag <= minLag + 2 || !f.HasSignal) return null;

        var rho = RecentSimilarity(f.Channels, n, maxLag + 3);
        var rhoC = RecentSimilarity(f.Coarse, n, maxLag + 3);
        TracePeaks(rho, minLag, maxLag, f.Fps);
        TracePeaks(rhoC, minLag, maxLag, f.Fps);
        // Every lag is judged on the same stretch (at least 6 s, or the lag itself): a short lag inside one long
        // chord would otherwise look like a perfect repeat.
        int span = (int)Math.Round(RecentSpanSeconds * f.Fps);
        var cache = new Dictionary<int, WarpMatch?>();
        WarpMatch? At(int lag)
        {
            if (lag < minLag - tol.MaxShift || 2 * lag > n + tol.MaxShift) return null;
            if (cache.TryGetValue(lag, out var w)) return w;
            int compare = Math.Max(lag, Math.Min(span, n - lag));
            return cache[lag] = Warp(f, Math.Max(0, n - compare - lag), n, lag, tol);
        }
        var match = PickWarped(At, Candidates(rho, rhoC, minLag, maxLag), minLag);
        if (match is null) return null;
        int lag = match.Lag;
        // The mean is taken over at least 6 s, which may reach back into whatever was played before the phrase;
        // every 2 s must match only in the last two passes, the ones the loop is cut from.
        int lastPass = Math.Max(LoopTolerance.StretchBlocks, (int)Math.Ceiling(lag / (double)WarpMatch.Block));
        double worst = match.Worst(LoopTolerance.StretchBlocks, lastPass);
        Trace?.Invoke($"lag {lag} ({lag / f.Fps:F3} s) score {match.Score:F3} need {minConfidence:F3}{tol.Describe(worst)} range {minLag}..{maxLag}");
        if (match.Score < minConfidence || worst < tol.WorstStretch) return null;

        // The phrase start: the attack that is strongest in both of the last two repetitions.
        int bestPhase = -1;
        double bestStrength = 0;
        for (int ph = 0; ph < lag; ph++)
        {
            int a = n - lag + ph;
            int c = a - lag - (int)Math.Round(match.ShiftAt(a - lag));
            if (c < 1 || c >= f.Count - 1) continue;
            double s = Math.Min(f.Onset[a], Math.Max(f.Onset[c], Math.Max(f.Onset[c - 1], f.Onset[c + 1])));
            if (s > bestStrength) { bestStrength = s; bestPhase = ph; }
        }
        if (bestPhase < 0) return null;

        int window = AlignWindowAfter(sampleRate);
        int search = WideSearch(sampleRate);
        int endFrame = n - lag + bestPhase;
        int end = Boundary(x, f, endFrame, sampleRate);
        if (end + window > x.Length) return null;
        int p = (int)Math.Round((lag + match.ShiftAt(endFrame - lag)) * f.Hop);
        int guess = end - p;
        if (guess - AlignWindowBefore(sampleRate) - search < 0) return null;
        int start = Align(x, sampleRate, end, guess, out bool matched, search);
        if (!matched) start = AttackNear(x, f, sampleRate, guess, search, out _);
        int length = end - start;
        if (length < p / 2) return null;

        // Only the last two repetitions were compared; older ones may differ (the player was still finding it).
        const int repeats = 2;
        return new LoopMatch(start, length, match.Score, repeats, EstimateBeats(f, length, beatsPerBar));
    }

    /// <summary>
    /// Copies the loop out of <paramref name="x"/> and crossfades its joint with the audio around it, so the
    /// wrap from the last sample to the first is continuous.
    /// </summary>
    public static float[] Render(ReadOnlySpan<float> x, int start, int length, int sampleRate)
    {
        if (start < 0 || length <= 0 || start + length > x.Length)
            throw new ArgumentOutOfRangeException(nameof(start));
        var loop = x.Slice(start, length).ToArray();
        int xf = Math.Min((int)(0.02 * sampleRate), length / 4);
        if (xf < 2) return loop;

        if (start >= xf)
        {
            // The end of the loop fades into what came right before its start.
            for (int i = 0; i < xf; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(Math.PI * (i + 0.5) / xf);
                int j = length - xf + i;
                loop[j] = (float)(loop[j] * (1 - w) + x[start - xf + i] * w);
            }
        }
        else if (start + length + xf <= x.Length)
        {
            // The start of the loop fades in from what came right after its end.
            for (int i = 0; i < xf; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(Math.PI * (i + 0.5) / xf);
                loop[i] = (float)(x[start + length + i] * (1 - w) + loop[i] * w);
            }
        }
        else
        {
            int fade = Math.Min(xf, 64);
            for (int i = 0; i < fade; i++)
            {
                float w = (i + 0.5f) / fade;
                loop[i] *= w;
                loop[length - 1 - i] *= w;
            }
        }
        return loop;
    }

    // ------------------------------------------------------------------ period

    /// <summary>Similarity of the take with itself shifted by each lag (multichannel Pearson, via FFT).</summary>
    private static double[] TakeSimilarity(double[][] chans, int from, int to, int lags)
    {
        int m = to - from;
        lags = Math.Min(lags, m - 1);
        if (lags < 2) return new double[Math.Max(lags, 0) + 3];
        int size = 1;
        while (size < 2 * m) size <<= 1;
        var re = new double[size];
        var im = new double[size];
        var power = new double[size];
        int channels = chans.Length;

        // Σ over channels of each channel's autocorrelation = IFFT(Σ |FFT(channel)|²); two channels per FFT.
        for (int c = 0; c < channels; c += 2)
        {
            Array.Clear(re);
            Array.Clear(im);
            bool pair = c + 1 < channels;
            for (int i = 0; i < m; i++)
            {
                re[i] = chans[c][from + i];
                if (pair) im[i] = chans[c + 1][from + i];
            }
            Fft.Transform(re, im, inverse: false);
            for (int k = 0; k < size; k++)
            {
                int nk = (size - k) & (size - 1);
                double ar = re[k], ai = im[k], cr = re[nk], ci = im[nk];
                power[k] += ((ar + cr) * (ar + cr) + (ai - ci) * (ai - ci)) * 0.25
                          + ((ai + ci) * (ai + ci) + (ar - cr) * (ar - cr)) * 0.25;
            }
        }
        Array.Copy(power, re, size);
        Array.Clear(im);
        Fft.Transform(re, im, inverse: true);

        var num = new double[lags];
        var varA = new double[lags];
        var varB = new double[lags];
        for (int t = 1; t < lags; t++) num[t] = re[t];
        var p1 = new double[m + 1];
        var p2 = new double[m + 1];
        foreach (var ch in chans)
        {
            for (int i = 0; i < m; i++)
            {
                double v = ch[from + i];
                p1[i + 1] = p1[i] + v;
                p2[i + 1] = p2[i] + v * v;
            }
            for (int t = 1; t < lags; t++)
            {
                int n = m - t;
                double sa = p1[n], saa = p2[n];
                double sb = p1[m] - p1[t], sbb = p2[m] - p2[t];
                num[t] -= sa * sb / n;
                varA[t] += saa - sa * sa / n;
                varB[t] += sbb - sb * sb / n;
            }
        }

        var rho = new double[lags];
        for (int t = 1; t < lags; t++)
        {
            double d = Math.Sqrt(varA[t] * varB[t]);
            rho[t] = d > 1e-9 ? num[t] / d : 0;
        }
        return rho;
    }

    /// <summary>Similarity of the last <c>lag</c> frames with the <c>lag</c> frames before them.</summary>
    private static double[] RecentSimilarity(double[][] chans, int n, int lags)
    {
        lags = Math.Min(lags, n / 2 + 1);
        var rho = new double[lags];
        int channels = chans.Length;
        var p1 = new double[channels][];
        var p2 = new double[channels][];
        for (int c = 0; c < channels; c++)
        {
            var ch = chans[c];
            p1[c] = new double[n + 1];
            p2[c] = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                p1[c][i + 1] = p1[c][i] + ch[i];
                p2[c][i + 1] = p2[c][i] + ch[i] * ch[i];
            }
        }

        for (int t = 1; t < lags; t++)
        {
            if (2 * t > n) break;
            int a0 = n - 2 * t, b0 = n - t;
            double num = 0, va = 0, vb = 0;
            for (int c = 0; c < channels; c++)
            {
                var ch = chans[c];
                double sab = 0;
                for (int i = 0; i < t; i++) sab += ch[a0 + i] * ch[b0 + i];
                double sa = p1[c][b0] - p1[c][a0], saa = p2[c][b0] - p2[c][a0];
                double sb = p1[c][n] - p1[c][b0], sbb = p2[c][n] - p2[c][b0];
                num += sab - sa * sb / t;
                va += saa - sa * sa / t;
                vb += sbb - sb * sb / t;
            }
            double d = Math.Sqrt(va * vb);
            rho[t] = d > 1e-9 ? num / d : 0;
        }
        return rho;
    }

    /// <summary>The strongest peaks of the fine and the drift-tolerant similarity: lags worth a closer look.</summary>
    private static IEnumerable<int> Candidates(double[] rho, double[] rhoC, int minLag, int maxLag)
    {
        IEnumerable<int> Top(double[] r) =>
            Enumerable.Range(Math.Max(2, minLag), Math.Max(0, Math.Min(maxLag, r.Length - 3) - Math.Max(2, minLag) + 1))
                      .Where(t => IsPeak(r, t) && r[t] > 0.05).OrderByDescending(t => r[t]).Take(6);
        return Top(rho).Concat(Top(rhoC)).Distinct();
    }

    /// <summary>
    /// Picks the phrase among the candidate lags by how well the repetitions match when each may drift against
    /// the other (see <see cref="Warp"/>). The most similar lag is a whole number of phrases; the phrase is its
    /// shortest divisor whose every multiple matches almost as well. A divisor that does not, such as one bar of a
    /// progression strummed the same way in every bar, is not taken: that would lose music.
    /// </summary>
    private static WarpMatch? PickWarped(Func<int, WarpMatch?> at, IEnumerable<int> candidates, int minLag,
                                         Func<int, double>? prior = null)
    {
        WarpMatch? best = null;
        double bestRank = double.NegativeInfinity;
        foreach (int lag in candidates)
        {
            var w = at(lag);
            if (w is null) continue;
            double rank = w.Score - (prior?.Invoke(w.StartLag) ?? 0);
            if (rank > bestRank) { bestRank = rank; best = w; }
        }
        if (best is null) return null;
        Trace?.Invoke($"best warped lag {best.StartLag} score {best.Score:F3}");
        double need = NearBest * best.Score;
        double full = best.StartLag;
        for (int k = 16; k >= 2; k--)
        {
            double d = full / k;
            if (d < minLag) continue;
            WarpMatch? first = null;
            bool all = true;
            for (int j = 1; j < k && all; j++)
            {
                var w = at((int)Math.Round(j * d));
                if (w is null || w.Score < need) all = false;
                else if (j == 1) first = w;
            }
            if (all && first is not null)
            {
                Trace?.Invoke($"divisor 1/{k}: lag {first.StartLag} score {first.Score:F3}");
                return first;
            }
        }
        return best;
    }

    /// <summary>
    /// How the stretch one <paramref name="lag"/> later lines up with <c>[from, to − lag)</c>: block by block
    /// (0.5 s), each later block may sit up to <see cref="LoopTolerance.MaxShift"/> off (±160 ms by default),
    /// moving by at most <see cref="LoopTolerance.MaxStep"/> from one block to the next (40 ms), so a player whose
    /// tempo wanders still matches themself. The score is the mean similarity (cosine of the standardized wide-band
    /// envelopes) along the best path.
    /// </summary>
    private static WarpMatch? Warp(Features f, int from, int to, int lag, LoopTolerance tol, int maxBlocks = int.MaxValue)
    {
        const int B = WarpMatch.Block;
        int S = tol.MaxShift, W = 2 * S + 1, step = tol.MaxStep;
        var ch = f.Warp;
        var e = f.WarpEnergy;
        to = Math.Min(to, f.Count);
        if (from < 0 || lag <= S) return null;
        int blocks = Math.Min(maxBlocks, (to - lag - from) / B);
        if (blocks < 1) return null;
        var c = new double[blocks * W];
        for (int i = 0; i < blocks; i++)
        {
            int a0 = from + i * B;
            double na = e[a0 + B] - e[a0];
            for (int s = -S; s <= S; s++)
            {
                int b0 = a0 + lag + s;
                int idx = i * W + s + S;
                if (b0 < 0 || b0 + B > to) { c[idx] = double.NaN; continue; }
                double nb = e[b0 + B] - e[b0];
                double dot = 0;
                foreach (var chan in ch)
                    for (int k = 0; k < B; k++) dot += chan[a0 + k] * chan[b0 + k];
                double d = Math.Sqrt(na * nb);
                c[idx] = d > 1e-9 ? dot / d : 0;
            }
        }

        // best path: dp over blocks, the shift moving at most MaxStep frames per block (a small cost per frame)
        var dp = new double[blocks * W];
        var back = new int[blocks * W];
        for (int s = 0; s < W; s++) dp[s] = double.IsNaN(c[s]) ? double.NegativeInfinity : c[s];
        for (int i = 1; i < blocks; i++)
            for (int s = 0; s < W; s++)
            {
                int idx = i * W + s;
                if (double.IsNaN(c[idx])) { dp[idx] = double.NegativeInfinity; continue; }
                double bestPrev = double.NegativeInfinity;
                int arg = s;
                for (int q = Math.Max(0, s - step); q <= Math.Min(W - 1, s + step); q++)
                {
                    double v = dp[(i - 1) * W + q] - WarpMatch.StepCost * Math.Abs(q - s);
                    if (v > bestPrev) { bestPrev = v; arg = q; }
                }
                dp[idx] = bestPrev + c[idx];
                back[idx] = arg;
            }
        int last = blocks - 1, end = -1;
        for (; last >= 0 && end < 0; last--)
        {
            double top = double.NegativeInfinity;
            for (int s = 0; s < W; s++)
                if (dp[last * W + s] > top) { top = dp[last * W + s]; end = s; }
            if (double.IsNegativeInfinity(top)) end = -1;
        }
        last++;
        if (end < 0) return null;
        var shift = new int[last + 1];
        var blocksOnPath = new double[last + 1];
        double sum = 0;
        for (int i = last, s = end; i >= 0; i--)
        {
            shift[i] = s - S;
            blocksOnPath[i] = c[i * W + s];
            sum += c[i * W + s];
            s = back[i * W + s];
        }
        return new WarpMatch(lag, from, sum / (last + 1), shift) { Blocks = blocksOnPath };
    }

    private static bool IsPeak(double[] rho, int t) =>
        t >= 2 && t + 2 < rho.Length &&
        rho[t] >= rho[t - 1] && rho[t] >= rho[t - 2] && rho[t] > rho[t + 1] && rho[t] > rho[t + 2];

    private static void TracePeaks(double[] rho, int minLag, int maxLag, double fps)
    {
        if (Trace is null) return;
        var sb = new System.Text.StringBuilder("peaks:");
        for (int t = Math.Max(2, minLag); t <= Math.Min(maxLag, rho.Length - 3); t++)
            if (rho[t] >= rho[t - 1] && rho[t] >= rho[t - 2] && rho[t] > rho[t + 1] && rho[t] > rho[t + 2] && rho[t] > 0.2)
                sb.Append($" {t / fps:F3}s={rho[t]:F2}");
        Trace(sb.ToString());
    }

    // ------------------------------------------------------------------ cut points

    /// <summary>Half a second after the last clear attack: trailing silence or a long fade is left out.</summary>
    private static int EffectiveEnd(Features f, int from)
    {
        double max = 0;
        for (int i = from; i < f.Count; i++) max = Math.Max(max, f.Onset[i]);
        if (max <= 0) return f.Count;
        for (int i = f.Count - 1; i >= from; i--)
            if (f.Onset[i] >= 0.15 * max)
                return Math.Min(f.Count, i + (int)(0.5 * f.Fps));
        return f.Count;
    }

    /// <summary>The first clear attack at or after frame <paramref name="from"/> (before <paramref name="until"/>).</summary>
    private static int FirstOnset(Features f, int from, int until)
    {
        until = Math.Min(until, f.Count - 1);
        double max = 0;
        for (int i = from; i < f.Count; i++) max = Math.Max(max, f.Onset[i]);
        if (max <= 0) return -1;
        double threshold = 0.25 * max;
        for (int i = Math.Max(1, from); i < until; i++)
        {
            double v = f.Onset[i];
            if (v >= threshold && v >= f.Onset[i - 1] && v >= f.Onset[i + 1]) return i;
        }
        return -1;
    }

    /// <summary>Cut point for an attack detected in frame <paramref name="frame"/>: just before it.</summary>
    internal static int Boundary(ReadOnlySpan<float> x, Features f, int frame, int sampleRate)
    {
        // The attack lies somewhere in the frames around the detected one. Its pick transient is the sharpest
        // jump of high-frequency energy (the sample-to-sample difference), measured in 1 ms blocks on a log scale.
        int from = Math.Max(1, (frame - 2) * f.Hop);
        int to = Math.Min(x.Length, (frame + 1) * f.Hop + f.Window);
        int step = Math.Max(1, sampleRate / 1000);
        int blocks = (to - from) / step;
        if (blocks < 3) return from;
        var level = new double[blocks];
        for (int k = 0; k < blocks; k++)
        {
            double e = 0;
            int b0 = from + k * step;
            for (int i = 0; i < step; i++) { double d = x[b0 + i] - x[b0 + i - 1]; e += d * d; }
            level[k] = Math.Log(e / step + 1e-14);
        }
        int bestK = 1;
        double bestRise = double.NegativeInfinity;
        for (int k = 1; k < blocks; k++)
        {
            double before = k >= 2 ? Math.Max(level[k - 1], level[k - 2]) : level[k - 1];
            double rise = level[k] - before;
            if (rise > bestRise) { bestRise = rise; bestK = k; }
        }
        // one more millisecond of what came before, so the attack stays whole
        return Math.Max(0, from + (bestK - 1) * step);
    }

    /// <summary>
    /// Walks the repetitions from the first phrase start, aligning each next start to the previous one (where the
    /// warp says it is, so a drifting tempo is followed), and returns the last repetition complete in the buffer.
    /// </summary>
    private static (int Start, int Length)? LastRepetition(ReadOnlySpan<float> x, Features f, int sampleRate, int first,
                                                           WarpMatch w)
    {
        int window = AlignWindowAfter(sampleRate);
        int search = WideSearch(sampleRate);
        (int, int)? last = null;
        int b = first;
        for (int guard = 0; guard < 256; guard++)
        {
            int period = (int)Math.Round((w.Lag + w.ShiftAt(b / f.Hop)) * f.Hop);
            int guess = b + period;
            if (guess + search + window > x.Length)
            {
                // The next start is too close to the end to align around it; accept it unaligned if it is in.
                if (last is null && guess + window <= x.Length) last = (b, period);
                break;
            }
            int next = Align(x, sampleRate, b, guess, out bool matched, search);
            if (!matched) next = AttackNear(x, f, sampleRate, guess, search, out matched);
            if (!matched)
            {
                // nothing there that sounds like the phrase starting again (stopped playing): keep what we have
                if (last is null) last = (b, period);
                break;
            }
            if (next - b < period / 2) break;
            last = (b, next - b);
            b = next;
        }
        return last;
    }

    /// <summary>
    /// The clear attack nearest to <paramref name="guess"/> (within <paramref name="search"/>), cut just before
    /// it: for strums whose shape differs too much between repetitions for <see cref="Align"/>.
    /// </summary>
    private static int AttackNear(ReadOnlySpan<float> x, Features f, int sampleRate, int guess, int search, out bool found)
    {
        found = false;
        int g = guess / f.Hop, r = Math.Max(1, search / f.Hop);
        double max = 0;
        foreach (var v in f.Onset) max = Math.Max(max, v);
        int pick = -1;
        double bestScore = 0;
        for (int i = Math.Max(1, g - r); i <= Math.Min(f.Count - 2, g + r); i++)
        {
            double v = f.Onset[i];
            if (v < 0.2 * max || v < f.Onset[i - 1] || v < f.Onset[i + 1]) continue;
            double score = v * (1 - 0.5 * Math.Abs(i - g) / (r + 1.0));
            if (score > bestScore) { bestScore = score; pick = i; }
        }
        if (pick < 0) return guess;
        found = true;
        return Boundary(x, f, pick, sampleRate);
    }

    private static int AlignWindowBefore(int sr) => (int)(0.010 * sr);
    private static int AlignWindowAfter(int sr) => (int)(0.060 * sr);
    private static int AlignSearch(int sr) => (int)(0.030 * sr);
    /// <summary>Search around a start predicted from the drift-tolerant match (strums wander by tens of ms).</summary>
    private static int WideSearch(int sr) => (int)(0.060 * sr);

    /// <summary>
    /// Finds the position near <paramref name="guess"/> whose surroundings best match those of
    /// <paramref name="reference"/>: first on the pick transients (high-frequency energy, 0.25 ms steps), which
    /// pins attacks without being fooled by the waveform of low notes, then on the waveform within half a
    /// millisecond (phase-exact).
    /// </summary>
    internal static int Align(ReadOnlySpan<float> x, int sampleRate, int reference, int guess, out bool matched,
                              int search = 0)
    {
        matched = false;
        int before = AlignWindowBefore(sampleRate), after = AlignWindowAfter(sampleRate);
        if (search <= 0) search = AlignSearch(sampleRate);
        if (reference - before < 1 || reference + after > x.Length) return guess;
        int lo = Math.Max(before + 1, guess - search);
        int hi = Math.Min(x.Length - after, guess + search);
        if (hi < lo) return guess;

        int dec = Math.Max(1, sampleRate / 4000);
        int len = (before + after) / dec;
        var refEnv = Transients(x, reference - before, len, dec);
        int span = (hi - lo) / dec + 1;
        var envAll = Transients(x, lo - before, len + span, dec);
        int bestK = -1;
        double bestScore = double.NegativeInfinity;
        for (int k = 0; k < span; k++)
        {
            double s = Correlate(refEnv, envAll.AsSpan(k, len));
            if (s > bestScore) { bestScore = s; bestK = k; }
        }
        if (bestK < 0 || bestScore < 0.5) return guess;
        // An attack has to be there too, not just a similar shape in a fading tail.
        double refEnergy = 0, candEnergy = 0;
        for (int i = 0; i < len; i++) { refEnergy += refEnv[i]; candEnergy += envAll[bestK + i]; }
        if (candEnergy < 0.3 * refEnergy) return guess;
        matched = true;
        int coarse = lo + bestK * dec;

        int w0 = (int)(0.005 * sampleRate), w1 = (int)(0.040 * sampleRate);
        int fine = Math.Max(dec, (int)(0.0005 * sampleRate));
        if (reference - w0 < 0 || reference + w1 > x.Length) return coarse;
        var refWave = x.Slice(reference - w0, w0 + w1);
        int bestPos = coarse;
        double bestWave = double.NegativeInfinity;
        for (int p = coarse - fine; p <= coarse + fine; p++)
        {
            if (p - w0 < 0 || p + w1 > x.Length) continue;
            double s = Correlate(refWave, x.Slice(p - w0, w0 + w1));
            if (s > bestWave) { bestWave = s; bestPos = p; }
        }
        return bestWave > 0.3 ? bestPos : coarse;
    }

    /// <summary>Energy of the sample-to-sample difference in blocks of <paramref name="dec"/> samples, lightly smoothed.</summary>
    private static float[] Transients(ReadOnlySpan<float> x, int from, int count, int dec)
    {
        var env = new float[count];
        for (int i = 0; i < count; i++)
        {
            double e = 0;
            int b = from + i * dec;
            for (int k = 0; k < dec; k++)
            {
                int j = b + k;
                if (j >= 1 && j < x.Length) { double d = x[j] - x[j - 1]; e += d * d; }
            }
            env[i] = (float)Math.Sqrt(e);
        }
        float prev = env.Length > 0 ? env[0] : 0;
        for (int i = 0; i < env.Length; i++) { prev = 0.5f * prev + 0.5f * env[i]; env[i] = prev; }
        return env;
    }

    private static double Correlate(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        int n = Math.Min(a.Length, b.Length);
        double sa = 0, sb = 0;
        for (int i = 0; i < n; i++) { sa += a[i]; sb += b[i]; }
        double ma = sa / n, mb = sb / n;
        double ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < n; i++)
        {
            double u = a[i] - ma, v = b[i] - mb;
            ab += u * v; aa += u * u; bb += v * v;
        }
        double d = Math.Sqrt(aa * bb);
        return d > 1e-12 ? ab / d : 0;
    }

    // ------------------------------------------------------------------ tempo

    /// <summary>
    /// Guesses how many beats the phrase holds: the beat lag where the onsets repeat best, nudged towards whole
    /// bars and a moderate tempo.
    /// </summary>
    internal static double EstimateBeats(Features f, int lengthSamples, int beatsPerBar)
    {
        double seconds = lengthSamples / (f.Fps * f.Hop);
        var onset = f.Onset;
        int n = onset.Length;
        double mean = 0;
        for (int i = 0; i < n; i++) mean += onset[i];
        mean /= Math.Max(1, n);

        double Similarity(double lagFrames)
        {
            int lag = (int)Math.Round(lagFrames);
            if (lag < 1 || lag >= n - 1) return 0;
            double ab = 0, aa = 0, bb = 0;
            for (int i = 0; i + lag < n; i++)
            {
                double u = onset[i] - mean, v = onset[i + lag] - mean;
                ab += u * v; aa += u * u; bb += v * v;
            }
            double d = Math.Sqrt(aa * bb);
            return d > 1e-12 ? ab / d : 0;
        }

        double best = 0, bestScore = double.NegativeInfinity;
        for (int b = 1; b <= 128; b++)
        {
            double bpm = 60 * b / seconds;
            if (bpm < 55) continue;
            if (bpm > 210) break;
            double score = Similarity(lengthSamples / (double)b / f.Hop)
                           - 0.35 * Math.Abs(Math.Log2(bpm / 110.0))
                           + (b % beatsPerBar == 0 ? 0.15 : beatsPerBar % b == 0 ? 0.05 : -0.1);
            if (score > bestScore) { bestScore = score; best = b; }
        }
        return best > 0 ? best : Math.Max(1, Math.Round(seconds * 2));
    }

    // ------------------------------------------------------------------ features

    internal sealed class Features
    {
        public int Hop;
        public int Window;
        public double Fps;
        public int Count;
        /// <summary>Channels used for similarity: band loudnesses (dB-like) and the onset strength.</summary>
        public double[][] Channels = Array.Empty<double[]>();
        /// <summary>Onset strength (spectral flux) per frame.</summary>
        public double[] Onset = Array.Empty<double>();
        /// <summary>Wide bands (three quarter-octaves each) and onsets, standardized: for matching blocks (<see cref="Warp"/>).</summary>
        public double[][] Warp = Array.Empty<double[]>();
        /// <summary>Prefix sums over frames of Σ <see cref="Warp"/>² (block norms).</summary>
        public double[] WarpEnergy = Array.Empty<double>();
        /// <summary>The warp channels smoothed over ±80 ms: similarity that survives a wandering tempo.</summary>
        public double[][] Coarse = Array.Empty<double[]>();
        public bool HasSignal;

        /// <summary>
        /// 10 ms frames of a ~21 ms Hann-windowed spectrum, summed into quarter-octave bands from 70 Hz to 10 kHz.
        /// Frame <c>i</c> covers samples <c>[i·Hop, i·Hop + Window)</c>.
        /// </summary>
        public static Features Extract(ReadOnlySpan<float> x, int sampleRate)
        {
            int hop = Math.Max(1, sampleRate / 100);
            int win = 64;
            while (win < 0.021 * sampleRate) win <<= 1;
            int count = x.Length >= win ? (x.Length - win) / hop + 1 : 0;
            var f = new Features { Hop = hop, Window = win, Fps = sampleRate / (double)hop, Count = count };
            if (count < 4) return f;

            // bin -> band map
            double top = Math.Min(10000, sampleRate * 0.45);
            var bandOf = new int[win / 2 + 1];
            int bands = 0;
            var used = new Dictionary<int, int>();
            for (int k = 1; k <= win / 2; k++)
            {
                double hz = k * (double)sampleRate / win;
                if (hz < 70 || hz > top) { bandOf[k] = -1; continue; }
                int raw = (int)(Math.Log2(hz / 70) * 4);
                if (!used.TryGetValue(raw, out int b)) { b = bands++; used[raw] = b; }
                bandOf[k] = b;
            }

            var hann = new double[win];
            for (int i = 0; i < win; i++) hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / win);

            var energy = new double[bands][];
            for (int b = 0; b < bands; b++) energy[b] = new double[count];
            var re = new double[win];
            var im = new double[win];
            double peak = 0;
            for (int fr = 0; fr < count; fr += 2)
            {
                // two real frames per complex FFT
                bool pair = fr + 1 < count;
                int s0 = fr * hop, s1 = (fr + 1) * hop;
                for (int i = 0; i < win; i++)
                {
                    re[i] = x[s0 + i] * hann[i];
                    im[i] = pair ? x[s1 + i] * hann[i] : 0;
                }
                Fft.Transform(re, im, inverse: false);
                for (int k = 1; k <= win / 2; k++)
                {
                    int b = bandOf[k];
                    if (b < 0) continue;
                    double ar = re[k], ai = im[k], cr = re[(win - k) % win], ci = im[(win - k) % win];
                    double p0 = ((ar + cr) * (ar + cr) + (ai - ci) * (ai - ci)) * 0.25;
                    double p1 = ((ai + ci) * (ai + ci) + (ar - cr) * (ar - cr)) * 0.25;
                    energy[b][fr] += p0;
                    if (pair) energy[b][fr + 1] += p1;
                }
            }
            for (int b = 0; b < bands; b++)
                for (int i = 0; i < count; i++) peak = Math.Max(peak, energy[b][i]);
            f.HasSignal = peak > win * 1e-8; // well above silence

            // Loudness with 60 dB of range below the loudest band.
            double floor = Math.Max(peak * 1e-6, 1e-20);
            for (int b = 0; b < bands; b++)
                for (int i = 0; i < count; i++)
                    energy[b][i] = Math.Log(1 + energy[b][i] / floor);

            var onset = new double[count];
            for (int i = 1; i < count; i++)
            {
                double s = 0;
                for (int b = 0; b < bands; b++) s += Math.Max(0, energy[b][i] - energy[b][i - 1]);
                onset[i] = s;
            }
            f.Onset = Smooth(onset, 1);

            // Similarity channels: bands smoothed over ±20 ms (timing differences between repetitions),
            // plus onsets weighted like a quarter of all the bands together.
            f.Channels = new double[bands + 1][];
            double bandVar = 0;
            for (int b = 0; b < bands; b++)
            {
                f.Channels[b] = Smooth(energy[b], 2);
                bandVar += Variance(f.Channels[b]);
            }
            var flux = Smooth(onset, 2);
            double fv = Variance(flux);
            double w = fv > 1e-12 ? Math.Sqrt(0.25 * bandVar / fv) : 0;
            for (int i = 0; i < flux.Length; i++) flux[i] *= w;
            f.Channels[bands] = flux;

            int groups = (bands + 2) / 3;
            var chroma = Chroma(x, sampleRate, hop, win, count);
            f.Warp = new double[groups + 1 + chroma.Length][];
            for (int g = 0; g < groups; g++)
            {
                var v = new double[count];
                int n = 0;
                for (int b = g * 3; b < Math.Min(bands, g * 3 + 3); b++, n++)
                    for (int i = 0; i < count; i++) v[i] += f.Channels[b][i];
                for (int i = 0; i < count; i++) v[i] /= n;
                f.Warp[g] = Standardize(v, 1);
            }
            f.Warp[groups] = Standardize(Smooth(onset, 2), 1.5);
            for (int c = 0; c < chroma.Length; c++) f.Warp[groups + 1 + c] = Standardize(Smooth(chroma[c], 2), 1);
            f.WarpEnergy = new double[count + 1];
            for (int i = 0; i < count; i++)
            {
                double e = 0;
                foreach (var ch in f.Warp) e += ch[i] * ch[i];
                f.WarpEnergy[i + 1] = f.WarpEnergy[i] + e;
            }
            f.Coarse = f.Warp.Select(ch => Smooth(ch, 8)).ToArray();
            return f;
        }

        /// <summary>
        /// The twelve pitch classes per frame (which notes sound, whatever the octave and loudness): the guitar
        /// decimated to about 12 kHz, 85 ms windows every fourth frame, bins from 100 Hz to 3 kHz folded onto
        /// the semitones. Each frame is a share of its energy per class (square root); silence is uniform.
        /// </summary>
        private static double[][] Chroma(ReadOnlySpan<float> x, int sampleRate, int hop, int window, int count)
        {
            var result = new double[12][];
            for (int c = 0; c < 12; c++) result[c] = new double[count];
            int dec = Math.Max(1, sampleRate / 12000);
            double sr = sampleRate / (double)dec;
            int win = 256;
            while (win < 0.085 * sr) win <<= 1;

            // low-pass (windowed sinc, cutoff at 0.42 of the new sample rate) and decimate
            int half = 3 * dec;
            var h = new double[2 * half + 1];
            double fc = 0.42 / dec, hs = 0;
            for (int i = -half; i <= half; i++)
            {
                double sinc = i == 0 ? 2 * fc : Math.Sin(2 * Math.PI * fc * i) / (Math.PI * i);
                double w = 0.54 + 0.46 * Math.Cos(Math.PI * i / (half + 1));
                h[i + half] = sinc * w;
                hs += h[i + half];
            }
            for (int i = 0; i < h.Length; i++) h[i] /= hs;
            int n = x.Length / dec;
            var padded = new float[x.Length + 2 * half + 1];
            x.CopyTo(padded.AsSpan(half));
            var y = new double[n];
            int taps = h.Length;
            for (int j = 0; j < n; j++)
            {
                // padded[j·dec + i] is x[j·dec + i − half]
                var seg = padded.AsSpan(j * dec, taps);
                double acc = 0;
                for (int i = 0; i < seg.Length; i++) acc += h[i] * seg[i];
                y[j] = acc;
            }

            var pc = new int[win / 2 + 1];
            for (int k = 0; k <= win / 2; k++)
            {
                double hz = k * sr / win;
                pc[k] = hz < 100 || hz > 3000 ? -1 : (((int)Math.Round(12 * Math.Log2(hz / 440.0)) % 12) + 12) % 12;
            }
            var hann = new double[win];
            for (int i = 0; i < win; i++) hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / win);
            var re = new double[win];
            var im = new double[win];
            var e = new double[2, 12];
            const int step = 4;
            for (int fr = 0; fr < count; fr += 2 * step)
            {
                // two frames per complex FFT: fr and fr + step
                bool pair = fr + step < count;
                for (int q = 0; q < 2; q++)
                {
                    int center = ((fr + q * step) * hop + window / 2) / dec;
                    for (int i = 0; i < win; i++)
                    {
                        int j = center - win / 2 + i;
                        double v = (uint)j < (uint)n && (q == 0 || pair) ? y[j] * hann[i] : 0;
                        if (q == 0) re[i] = v; else im[i] = v;
                    }
                }
                Fft.Transform(re, im, inverse: false);
                Array.Clear(e);
                for (int k = 1; k <= win / 2; k++)
                {
                    int c = pc[k];
                    if (c < 0) continue;
                    double ar = re[k], ai = im[k], cr = re[(win - k) % win], ci = im[(win - k) % win];
                    e[0, c] += ((ar + cr) * (ar + cr) + (ai - ci) * (ai - ci)) * 0.25;
                    e[1, c] += ((ai + ci) * (ai + ci) + (ar - cr) * (ar - cr)) * 0.25;
                }
                for (int q = 0; q < 2; q++)
                {
                    double total = 0;
                    for (int c = 0; c < 12; c++) total += e[q, c];
                    for (int c = 0; c < 12; c++)
                    {
                        double v = total > 1e-12 ? Math.Sqrt(e[q, c] / total) : Math.Sqrt(1 / 12.0);
                        for (int d = 0; d < step; d++)
                        {
                            int i = fr + q * step + d;
                            if (i < count) result[c][i] = v;
                        }
                    }
                }
            }
            return result;
        }

        private static double[] Standardize(double[] v, double weight)
        {
            double m = 0;
            foreach (var a in v) m += a;
            m /= Math.Max(1, v.Length);
            double sd = Math.Sqrt(Variance(v));
            var r = new double[v.Length];
            if (sd < 1e-9) return r;
            for (int i = 0; i < v.Length; i++) r[i] = (v[i] - m) / sd * weight;
            return r;
        }

        private static double Variance(double[] v)
        {
            double m = 0;
            foreach (var a in v) m += a;
            m /= Math.Max(1, v.Length);
            double s = 0;
            foreach (var a in v) s += (a - m) * (a - m);
            return s / Math.Max(1, v.Length);
        }

        private static double[] Smooth(double[] v, int radius)
        {
            var r = new double[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                double s = 0, w = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int j = i + k;
                    if ((uint)j >= (uint)v.Length) continue;
                    double wk = radius + 1 - Math.Abs(k);
                    s += v[j] * wk; w += wk;
                }
                r[i] = s / w;
            }
            return r;
        }
    }
}

/// <summary>How a later copy of the music lines up with an earlier one (see <c>LoopFinder.Warp</c>).</summary>
/// <param name="Lag">The lag the copies were compared at, frames.</param>
/// <param name="From">First frame of the earlier copy.</param>
/// <param name="Score">Mean block similarity along the best path.</param>
/// <param name="Shift">Per 0.5 s block of the earlier copy: how many frames later (or earlier) the later copy sits.</param>
internal sealed record WarpMatch(int Lag, int From, double Score, int[] Shift)
{
    /// <summary>Similarity of each block along the path (the score is their mean).</summary>
    public double[] Blocks { get; init; } = [];

    /// <summary>The lowest mean similarity of <paramref name="count"/> blocks in a row (of all of them when fewer),
    /// among the last <paramref name="tail"/> blocks of the path.</summary>
    public double Worst(int count, int tail = int.MaxValue)
    {
        var b = Blocks.Length > tail ? Blocks[^tail..] : Blocks;
        if (b.Length == 0) return Score;
        if (b.Length <= count) return b.Average();
        double sum = 0, worst = double.MaxValue;
        for (int i = 0; i < b.Length; i++)
        {
            sum += b[i];
            if (i >= count) sum -= b[i - count];
            if (i >= count - 1) worst = Math.Min(worst, sum / count);
        }
        return worst;
    }

    public const int Block = 50;
    public const double StepCost = 0.003;

    /// <summary>The lag at the start of the earlier copy (where the phrase starts).</summary>
    public int StartLag => Lag + (Shift.Length > 0 ? Shift[0] : 0);

    /// <summary>The shift at <paramref name="frame"/> of the earlier copy, interpolated between block centres.</summary>
    public double ShiftAt(int frame)
    {
        if (Shift.Length == 0) return 0;
        double pos = (frame - From) / (double)Block - 0.5;
        if (pos <= 0) return Shift[0];
        if (pos >= Shift.Length - 1) return Shift[^1];
        int i = (int)pos;
        double t = pos - i;
        return Shift[i] * (1 - t) + Shift[i + 1] * t;
    }
}

/// <summary>Minimal in-place radix-2 complex FFT.</summary>
internal static class Fft
{
    private sealed record Plan(int[] Reverse, double[] Cos, double[] Sin);
    [ThreadStatic] private static Dictionary<int, Plan>? _plans;

    private static Plan For(int n)
    {
        _plans ??= new Dictionary<int, Plan>();
        if (_plans.TryGetValue(n, out var plan)) return plan;
        var rev = new int[n];
        int bits = 0;
        while ((1 << bits) < n) bits++;
        for (int i = 0; i < n; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++) if ((i & (1 << b)) != 0) r |= 1 << (bits - 1 - b);
            rev[i] = r;
        }
        var cos = new double[n / 2];
        var sin = new double[n / 2];
        for (int k = 0; k < n / 2; k++)
        {
            cos[k] = Math.Cos(2 * Math.PI * k / n);
            sin[k] = Math.Sin(2 * Math.PI * k / n);
        }
        return _plans[n] = new Plan(rev, cos, sin);
    }

    public static void Transform(double[] re, double[] im, bool inverse)
    {
        int n = re.Length;
        if ((n & (n - 1)) != 0) throw new ArgumentException("FFT size must be a power of two.");
        var plan = For(n);
        var rev = plan.Reverse;
        for (int i = 0; i < n; i++)
        {
            int j = rev[i];
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }
        var cos = plan.Cos;
        var sin = plan.Sin;
        double sign = inverse ? 1 : -1;
        for (int len = 2; len <= n; len <<= 1)
        {
            int half = len >> 1;
            int stride = n / len;
            for (int i = 0; i < n; i += len)
            {
                for (int k = 0, t = 0; k < half; k++, t += stride)
                {
                    double cr = cos[t], ci = sign * sin[t];
                    int a = i + k, b = a + half;
                    double tr = re[b] * cr - im[b] * ci;
                    double ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                }
            }
        }
        if (inverse)
        {
            for (int i = 0; i < n; i++) { re[i] /= n; im[i] /= n; }
        }
    }
}
