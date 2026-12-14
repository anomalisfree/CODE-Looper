using CodeLooper.Analysis;
using CodeLooper.Looper;

namespace CodeLooper.App.Services;

/// <summary>A take and how evenly it was played.</summary>
public sealed record TimingEntry(FinishedTake Take, TimingReport Report, DateTime When, int SampleRate);

/// <summary>
/// Follows the takes the engine finishes: writes each one into the journal (where it began and why it ended) and,
/// a moment later (when the smart loop has cut it and the input history holds all of it), checks its timing in the
/// background.
/// </summary>
internal sealed class TakeWatcher
{
    /// <summary>Wait this long after a take: the smart loop decides its cut, the history fills up.</summary>
    private const double SettleSeconds = 1.5;
    private const double MaxSeconds = 60;

    private readonly LooperHost _host;
    private readonly List<(FinishedTake Take, double Due)> _pending = new();
    private Task? _running;

    public TakeWatcher(LooperHost host) => _host = host;

    /// <summary>A take was checked (raised on a background thread).</summary>
    public event Action<TimingEntry>? Analyzed;

    /// <summary>Called often on the UI thread with the time in seconds.</summary>
    public void Poll(LooperEngine e, double now)
    {
        while (e.TryGetFinishedTake(out var take))
        {
            _host.JournalOnly(Describe(take, e.SampleRate));
            if (_host.Settings.TimingAnalysis && !_host.Silent) _pending.Add((take, now + SettleSeconds));
        }
        if (_pending.Count == 0 || _running is { IsCompleted: false }) return;
        int i = _pending.FindIndex(p => p.Due <= now);
        if (i < 0) return;
        var next = _pending[i].Take;
        _pending.RemoveAt(i);
        // the grid of a take without one is the loop's own, as it is now that the loop is cut
        double anchor = next.GridAnchor, beat = next.BeatLength;
        if (beat <= 0)
        {
            long cycle = e.CycleLength;
            if (cycle <= 0) return; // cleared meanwhile
            anchor = e.CycleAnchor;
            beat = cycle / e.BeatsPerCycle;
        }
        int bpb = e.Metronome.BeatsPerBar;
        _running = Task.Run(() => Analyze(e, next, anchor, beat, bpb));
    }

    public void Forget() => _pending.Clear();

    private void Analyze(LooperEngine e, FinishedTake take, double anchor, double beat, int beatsPerBar)
    {
        try
        {
            int sr = e.SampleRate;
            long end = Math.Min(take.End + sr / 20, e.HistoryEnd - sr / 100);
            long from = Math.Max(take.Start - sr / 10, end - (long)(MaxSeconds * sr));
            if (end - from < sr) return;
            var x = new float[end - from];
            if (!e.ReadHistory(from, x))
            {
                _host.JournalOnly($"Timing: track {take.Track + 1}, the take is no longer in the input history.");
                return;
            }
            var report = TimingAnalyzer.Analyze(x, sr, from, Math.Max(take.Start, from), take.End, anchor, beat, beatsPerBar, take.Referenced);
            _host.JournalOnly(FormattableString.Invariant(
                $"Timing: track {take.Track + 1}, {report.Result}, {report.Notes} notes, grid 1/{report.Subdivision}, spread {report.SpreadMs:0.0} ms, ") +
                FormattableString.Invariant(
                $"mean {(report.Referenced ? $"{report.MeanMs:+0.0;-0.0} ms" : "(no audible grid)")}, drift {report.DriftPercent:+0.00;-0.00} % ({report.DriftMs:+0;-0} ms), ") +
                FormattableString.Invariant(
                $"downbeats {report.DownbeatShiftMs:+0.0;-0.0}, between {report.BetweenShiftMs:+0.0;-0.0}, beat {beat * 1000.0 / sr:0.0} ms."));
            if (report.Result == TimingResult.TooFewNotes) return;
            Analyzed?.Invoke(new TimingEntry(take, report, DateTime.Now, sr));
        }
        catch (Exception ex)
        {
            _host.JournalOnly($"Timing analysis failed: {ex.Message}");
        }
    }

    private static string Describe(FinishedTake t, int sr)
    {
        string text = FormattableString.Invariant(
            $"Take: track {t.Track + 1}, {(t.Initial ? "first take" : "overdub")}, {(t.End - t.Start) / (double)sr:0.00} s, ") +
            (t.Referenced ? "the beat was audible" : "no beat to play to");
        if (t.OnSound)
            text += FormattableString.Invariant($", started on the first note {(t.Start - t.Pressed) * 1000.0 / sr:0} ms after the press");
        if (t.SetLength) text += ", closed by itself at the set length";
        return text + ".";
    }
}
