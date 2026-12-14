namespace CodeLooper.Analysis;

public enum SmartCutResult
{
    /// <summary>A repeated phrase was found: keep <see cref="SmartCut.Start"/>…+<see cref="SmartCut.Length"/>.</summary>
    Loop,
    /// <summary>Nothing repeats: end the take as the press would have.</summary>
    NoRepeat,
    /// <summary>A phrase repeats but its length is not a whole number of grid units: end the take as usual.</summary>
    OffGrid,
}

/// <summary>What to keep of a first take (positions are indices into the analysed buffer).</summary>
/// <param name="Start">First sample of the loop in the buffer.</param>
/// <param name="Length">Loop length in samples.</param>
/// <param name="Beats">Beats in the loop if it defines the cycle (0 = let the engine guess).</param>
/// <param name="Units">Grid units (bars or cycles) in the loop, 0 without a grid.</param>
/// <param name="PlainLength">
/// Length of the ordinary press-to-press loop if it lies whole in the buffer (for undoing the smart cut), else 0.
/// </param>
/// <param name="PlainBeats">Beats of that ordinary loop on a bar grid (0 = let the engine guess).</param>
public sealed record SmartCut(SmartCutResult Result, LoopMatch? Match, int Start, int Length, double Beats, int Units,
                              int PlainLength, double PlainBeats);

/// <summary>
/// Decides how to cut the first take of a track. Without a grid the loop is exactly one repetition of the
/// phrase (see <see cref="LoopFinder"/>). On a grid (fixed tempo: bars; synced track: the cycle) the loop
/// stays a whole number of grid units: the phrase length is rounded to units and the last whole stretch of
/// that many units, on the grid, is kept.
/// </summary>
public static class SmartCutPlanner
{
    /// <param name="x">Audio from a pre-roll before the take up to the press.</param>
    /// <param name="takeStart">Index in <paramref name="x"/> where the take started (on the grid, if there is one).</param>
    /// <param name="gridUnit">Bar or cycle length in samples, 0 for free tempo.</param>
    public static SmartCut Plan(ReadOnlySpan<float> x, int sampleRate, int takeStart, double gridUnit, int beatsPerBar,
                                bool definesCycle, LoopTolerance? tolerance = null)
    {
        int raw = x.Length - takeStart;
        var match = LoopFinder.FindInTake(x, sampleRate, takeStart, beatsPerBar, tolerance: tolerance);
        if (match is null) return new SmartCut(SmartCutResult.NoRepeat, null, 0, 0, 0, 0, 0, 0);

        if (gridUnit <= 0)
            return new SmartCut(SmartCutResult.Loop, match, match.Start, match.Length, match.Beats, 0, raw, 0);

        int k = (int)Math.Round(match.Length / gridUnit);
        if (k < 1 || Math.Abs(match.Length - k * gridUnit) > Math.Max(0.04 * k * gridUnit, 0.05 * sampleRate))
            return new SmartCut(SmartCutResult.OffGrid, match, 0, 0, 0, 0, 0, 0);

        double span = k * gridUnit;
        long j = (long)Math.Floor(raw / span) - 1; // the last whole stretch of k units that has been played
        if (j < 0) return new SmartCut(SmartCutResult.OffGrid, match, 0, 0, 0, 0, 0, 0);
        int start = takeStart + (int)Math.Round(j * span);
        int length = (int)Math.Round(span);

        int whole = (int)Math.Round(raw / gridUnit);
        int plain = (int)Math.Round(whole * gridUnit);
        bool plainKnown = whole > k && plain <= raw;
        return new SmartCut(SmartCutResult.Loop, match, start, length, definesCycle ? k * beatsPerBar : 0, k,
                            plainKnown ? plain : 0, plainKnown && definesCycle ? whole * beatsPerBar : 0);
    }
}
