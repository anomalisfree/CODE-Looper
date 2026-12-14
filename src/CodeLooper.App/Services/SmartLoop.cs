using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Globalization;
using CodeLooper.Analysis;
using CodeLooper.Localization;
using CodeLooper.Looper;
using NAudio.Wave;

namespace CodeLooper.App.Services;

/// <summary>What the track does once the smart loop is cut.</summary>
public enum SmartNext { Play, Dub, Stop }

/// <summary>
/// Smart loop: when the first take is closed, finds the phrase that was played over and over in it and keeps
/// exactly one repetition, cut just before the attack it starts with and playing on in time with what was
/// played. Also "loop what I just played": the same without pressing record first, from the input history.
/// <para>
/// On a grid (fixed tempo, synced tracks) the press closes the loop at once as usual, so nothing starts late;
/// the shorter loop is swapped in after the analysis with a short crossfade. In free tempo the loop's length and
/// phase come from the analysis, so it starts a few tens of milliseconds after the press.
/// </para>
/// Every analysed take is saved with what was decided (<see cref="TakesFolder"/>), to tune the analysis on
/// real playing.
/// </summary>
internal sealed class SmartLoop
{
    private const double PreRollSeconds = 0.25;
    private const int KeepTakes = 12;
    private readonly LooperHost _host;
    private readonly object _lock = new();
    private readonly Dictionary<int, Revert> _revert = new();
    private int _closing;
    private int _capturing;

    /// <summary>The loop a smart cut replaced, so Undo can bring it back.</summary>
    private sealed record Revert(TrackLoad Plain, long SmartAnchor, int SmartLength, bool DefinedCycle);

    public SmartLoop(LooperHost host) => _host = host;

    public static string TakesFolder => Path.Combine(Settings.AppSettings.Folder, "smart-takes");

    private void Notify(string message) => _host.RaiseNotice(message);
    private void Log(string message) => _host.RaiseLog(message);

    // ------------------------------------------------------------------ closing the first take

    /// <summary>
    /// Called instead of posting <paramref name="command"/> when it would end the first take. Returns false when
    /// the smart loop does not apply (the caller then posts the command as usual).
    /// </summary>
    public bool TryClose(LooperEngine e, int track, CommandType command, SmartNext next)
    {
        var s = _host.Settings;
        var tr = e.Tracks[track];
        if (!s.SmartLoop || tr.State != TrackState.Recording || tr.Length != 0) return false;
        if (tr.PlannedLength > 0) return false; // a set recording length already says where the loop ends

        long t0 = tr.LoopAnchor;
        long tEnd = e.PressTime();
        int sr = e.SampleRate;
        int pre = (int)(PreRollSeconds * sr);
        long raw = tEnd - t0;
        if (raw < sr / 2 || raw > e.CapacityFrames || raw + pre > e.HistoryFrames - 2L * sr) return false;

        // On a grid (fixed tempo: bars; synced track: the cycle) the loop stays a whole number of grid units.
        bool definesCycle = e.CycleLength == 0;
        double unit = definesCycle ? (s.FixedTempo ? e.BarLength : 0) : (tr.Sync ? e.CycleLength : 0);
        string unitName = definesCycle ? "bar" : "cycle";
        if (unit > 0 && raw < 1.5 * unit)
        {
            Log(L.F(definesCycle ? "smart.tooShortBars" : "smart.tooShortCycles", Sec(raw, sr), Sec((long)unit, sr)));
            return false;
        }
        if (Interlocked.CompareExchange(ref _closing, 1, 0) != 0) return true; // this take is being closed already

        if (unit > 0)
        {
            // Close as usual right now (exact timing, nothing late); trim afterwards if a phrase repeats.
            e.Post(command, track);
            Task.Run(() => TrimOnGrid(e, track, t0, tEnd, pre, unit, unitName, definesCycle));
        }
        else
        {
            Task.Run(() => CloseFree(e, track, command, next, t0, tEnd, pre, definesCycle));
        }
        return true;
    }

    private void CloseFree(LooperEngine e, int track, CommandType command, SmartNext next,
                           long t0, long tEnd, int pre, bool definesCycle)
    {
        int sr = e.SampleRate;
        long from = t0 - pre;
        var sw = Stopwatch.StartNew();
        try
        {
            // Analyse what has arrived so far: the last repetition only has to be whole, not the last milliseconds.
            long avail = Math.Min(tEnd, e.HistoryEnd);
            var x = new float[(int)Math.Max(0, avail - from)];
            if (x.Length <= pre || !e.ReadHistory(from, x))
            {
                e.PostEndAt(command, track, tEnd);
                Log(L.T("smart.noHistory"));
                return;
            }

            var tr = e.Tracks[track];
            var cut = SmartCutPlanner.Plan(x, sr, pre, 0, _host.Settings.BeatsPerBar, definesCycle, _host.Settings.LoopTolerance);
            double analysisMs = sw.Elapsed.TotalMilliseconds;
            double gapMs = double.NaN;
            if (cut.Result == SmartCutResult.Loop)
            {
                var loop = LoopFinder.Render(x, cut.Start, cut.Length, sr);
                e.Post(CommandType.LoadTrack, track, new TrackLoad(
                    loop, cut.Length, tr.Sync, tr.Volume, tr.Pan, tr.Reverse,
                    Anchor: from + cut.Start, Play: next != SmartNext.Stop, Beats: cut.Beats,
                    Overdub: next == SmartNext.Dub, ReplacesRecordingFrom: t0));
                gapMs = (e.EstimateNow() + e.OutputLatencyFrames - tEnd) * 1000.0 / sr;
            }
            else
            {
                e.PostEndAt(command, track, tEnd);
            }

            // The whole take (up to the press) for undo and for the diagnostic copy.
            var full = new float[(int)(tEnd - from)];
            bool haveFull = WaitForInput(e, tEnd) && e.ReadHistory(from, full);
            int rawLength = (int)(tEnd - t0);
            lock (_lock)
            {
                if (cut.Result == SmartCutResult.Loop && haveFull)
                    _revert[track] = new Revert(
                        new TrackLoad(LoopFinder.Render(full, pre, rawLength, sr), rawLength, tr.Sync, tr.Volume, tr.Pan,
                                      tr.Reverse, Anchor: t0, Play: true),
                        from + cut.Start, cut.Length, definesCycle);
                else _revert.Remove(track);
            }

            Report(cut, sr, rawLength, 0, "", definesCycle, analysisMs, gapMs, cut.Result == SmartCutResult.Loop && haveFull);
            SaveTake(haveFull ? full : x, sr, track, "free", pre, 0, definesCycle, cut, rawLength, analysisMs, gapMs);
        }
        catch (Exception ex)
        {
            Notify(L.F("smart.failed", ex.Message));
            e.PostEndAt(command, track, tEnd);
        }
        finally
        {
            Volatile.Write(ref _closing, 0);
        }
    }

    private void TrimOnGrid(LooperEngine e, int track, long t0, long tEnd, int pre, double unit, string unitName,
                            bool definesCycle)
    {
        int sr = e.SampleRate;
        long from = t0 - pre;
        var sw = Stopwatch.StartNew();
        try
        {
            var x = new float[(int)(tEnd - from)];
            if (!WaitForInput(e, tEnd) || !e.ReadHistory(from, x))
            {
                Log(L.T("smart.noHistoryKept"));
                return;
            }
            var tr = e.Tracks[track];
            var cut = SmartCutPlanner.Plan(x, sr, pre, unit, _host.Settings.BeatsPerBar, definesCycle, _host.Settings.LoopTolerance);
            double analysisMs = sw.Elapsed.TotalMilliseconds;
            int rawLength = (int)(tEnd - t0);

            // What the press made of the take (the engine applied it long ago).
            int closed = tr.Length;
            bool same = tr.LoopAnchor == t0 && closed > 0;
            string mode = definesCycle ? "bars" : "cycles";
            if (cut.Result != SmartCutResult.Loop || !same || cut.Length >= closed)
            {
                Forget(track);
                string? why = !same ? L.T("smart.trackChanged")
                    : cut.Result == SmartCutResult.Loop ? L.F("smart.wholeTake", Count(definesCycle, cut.Units))
                    : null;
                if (why is not null) Log(why);
                else Report(cut, sr, rawLength, unit, unitName, definesCycle, analysisMs, double.NaN, false, closed);
                SaveTake(x, sr, track, mode, pre, unit, definesCycle, cut, rawLength, analysisMs, double.NaN, closed);
                return;
            }
            if (definesCycle && e.Tracks.Any(o => o.Index != track && !o.IsEmpty))
            {
                Log(L.T("smart.othersHaveLoops"));
                return;
            }

            var loop = LoopFinder.Render(x, cut.Start, cut.Length, sr);
            long anchor = from + cut.Start;
            e.Post(CommandType.LoadTrack, track, new TrackLoad(
                loop, cut.Length, tr.Sync, tr.Volume, tr.Pan, tr.Reverse,
                Anchor: anchor, Beats: cut.Beats,
                ReplacesLoopFrom: t0, ReplacesLoopLength: closed, ResetsCycle: definesCycle));
            if (!WaitFor(() => tr.Length == cut.Length && tr.LoopAnchor == anchor, 400))
            {
                Forget(track);
                Log(L.F("smart.swapFailed", Sec(cut.Length, sr), track + 1, tr.State, Sec(tr.Length, sr)));
                SaveTake(x, sr, track, mode, pre, unit, definesCycle, cut, rawLength, analysisMs, double.NaN, closed);
                return;
            }

            bool undo = closed <= x.Length - pre;
            lock (_lock)
            {
                if (undo)
                    _revert[track] = new Revert(
                        new TrackLoad(LoopFinder.Render(x, pre, closed, sr), closed, tr.Sync, tr.Volume, tr.Pan, tr.Reverse,
                                      Anchor: t0, Play: true,
                                      Beats: definesCycle ? Math.Round(closed / unit) * _host.Settings.BeatsPerBar : 0),
                        from + cut.Start, cut.Length, definesCycle);
                else _revert.Remove(track);
            }
            Report(cut, sr, rawLength, unit, unitName, definesCycle, analysisMs, 0, undo, closed);
            SaveTake(x, sr, track, mode, pre, unit, definesCycle, cut, rawLength, analysisMs, 0, closed);
        }
        catch (Exception ex)
        {
            Notify(L.F("smart.failed", ex.Message));
        }
        finally
        {
            Volatile.Write(ref _closing, 0);
        }
    }

    /// <summary>A short message for the screen and a detailed line for the journal.</summary>
    private void Report(SmartCut cut, int sr, int rawLength, double unit, string unitName, bool definesCycle,
                        double analysisMs, double gapMs, bool canUndo, int closed = 0)
    {
        var m = cut.Match;
        string detail = Inv($"Smart loop [analysis]: take {S(rawLength, sr)}") +
                        (unit > 0 ? Inv($", grid {S((long)unit, sr)} ({unitName}), by the presses {S(closed, sr)}") : ", free tempo") +
                        (m is null ? ", no repeat found"
                                   : Inv($", phrase {S(m.Length, sr)} x{m.Repeats}, match {m.Confidence * 100:F0}%, ") +
                                     Inv($"cut from {S(m.Start, sr)} after the buffer start")) +
                        $", decision: {cut.Result}" +
                        (cut.Result == SmartCutResult.Loop ? $" -> {S(cut.Length, sr)}" : "") +
                        Inv($", analysis {analysisMs:F0} ms") +
                        (double.IsNaN(gapMs) ? "" : gapMs == 0 ? ", the loop played without a gap" : Inv($", the loop started ~{gapMs:F0} ms after the press"));
        Log(detail);

        if (cut.Result == SmartCutResult.NoRepeat)
        {
            Notify(L.T("smart.noRepeat"));
            return;
        }
        if (cut.Result == SmartCutResult.OffGrid)
        {
            Notify(L.F(definesCycle ? "smart.offGridBars" : "smart.offGridCycles", Sec(m!.Length, sr), Sec((long)unit, sr)));
            return;
        }
        string size = cut.Units > 0 ? $"{Count(definesCycle, cut.Units)} ({Sec(cut.Length, sr)})" : Sec(cut.Length, sr);
        string tempo = definesCycle && unit == 0 && cut.Beats >= 1
            ? L.F("smart.tempo", L.P("unit.beats", (long)Math.Round(cut.Beats)), 60 * cut.Beats * sr / cut.Length)
            : "";
        string was = unit > 0 ? L.F("smart.was", Sec(closed, sr)) : "";
        string undo = canUndo ? L.T("smart.undoHint") : "";
        Notify(L.F("smart.found", size, L.P("unit.times", m!.Repeats), m.Confidence, tempo) + was + undo);
    }

    /// <summary>Undo right after a smart cut (no overdub on it yet): bring back the loop it replaced.</summary>
    public bool TryRevert(LooperEngine e, int track)
    {
        Revert? r;
        lock (_lock)
        {
            if (!_revert.TryGetValue(track, out r)) return false;
            _revert.Remove(track);
        }
        var tr = e.Tracks[track];
        if (tr.State is not (TrackState.Playing or TrackState.Stopped) || tr.UndoCount != 0
            || tr.LoopAnchor != r.SmartAnchor || tr.Length != r.SmartLength)
            return false;
        if (r.DefinedCycle && e.Tracks.Any(x => x.Index != track && !x.IsEmpty))
            return false; // the other loops were recorded to this cycle
        var plain = r.Plain;
        e.Post(CommandType.LoadTrack, track, plain with
        {
            Volume = tr.Volume, Pan = tr.Pan, Reverse = tr.Reverse,
            Beats = plain.Beats >= 1 ? plain.Beats : e.GuessBeats(plain.Length),
            ReplacesLoopFrom = r.SmartAnchor, ReplacesLoopLength = r.SmartLength, ResetsCycle = r.DefinedCycle,
        });
        Notify(L.F("smart.reverted", Sec(plain.Length, e.SampleRate)));
        return true;
    }

    public void Forget(int track)
    {
        lock (_lock) _revert.Remove(track);
    }

    // ------------------------------------------------------------------ loop what was just played

    /// <summary>
    /// Makes a loop out of what was just played, without a record press: the phrase repeated right up to now
    /// (or, over running loops, the last whole cycles).
    /// </summary>
    public void CaptureRecent(LooperEngine e, int preferredTrack)
    {
        int target = e.Tracks[preferredTrack].IsEmpty
            ? preferredTrack
            : e.Tracks.FirstOrDefault(x => x.IsEmpty)?.Index ?? -1;
        if (target < 0)
        {
            Notify(L.T("recent.noTrack"));
            return;
        }
        if (Interlocked.CompareExchange(ref _capturing, 1, 0) != 0) return;
        long tEnd = e.PressTime();
        Task.Run(() =>
        {
            try { Capture(e, target, tEnd); }
            catch (Exception ex) { Notify(L.F("recent.failed", ex.Message)); }
            finally { Volatile.Write(ref _capturing, 0); }
        });
    }

    private void Capture(LooperEngine e, int target, long tEnd)
    {
        var sw = Stopwatch.StartNew();
        int sr = e.SampleRate;
        var tr = e.Tracks[target];
        long cycle = e.CycleLength;
        bool grid = cycle > 0 && tr.Sync;
        long maxWindow = e.HistoryFrames - 2L * sr;
        long window = Math.Min(maxWindow, Math.Max(30L * sr, grid ? 2 * cycle + sr : 0));
        if (grid && cycle + sr / 4 > window)
        {
            Notify(L.T("recent.cycleTooLong"));
            return;
        }
        long from = tEnd - window;
        var x = new float[window];
        if (!WaitForInput(e, tEnd) || !e.ReadHistory(from, x))
        {
            Notify(L.T("recent.noHistory"));
            return;
        }

        var match = LoopFinder.FindRecent(x, sr, _host.Settings.BeatsPerBar, maxSeconds: Math.Min(12, window / 2.0 / sr),
                                          tolerance: _host.Settings.LoopTolerance);
        int start, length;
        double beats = 0;
        string what;
        if (grid)
        {
            // Over running loops: the last whole cycles before the press, so it stays in time with them.
            int k = match is null ? 1 : (int)Math.Clamp(Math.Round(match.Length / (double)cycle), 1, Math.Max(1, (window - sr / 4) / cycle));
            long anchor = e.CycleAnchor;
            long end = anchor + (long)Math.Floor((tEnd - anchor) / (double)cycle) * cycle;
            long begin = end - k * cycle;
            if (begin - from < sr / 4)
            {
                k = 1;
                begin = end - cycle;
            }
            if (begin - from < sr / 4)
            {
                Notify(L.T("recent.cycleTooLong"));
                return;
            }
            start = (int)(begin - from);
            length = (int)(k * cycle);
            what = L.F("recent.gridCycles", L.P("unit.cycles", k));
        }
        else
        {
            if (match is null)
            {
                Notify(L.F("recent.noPhrase", window / sr));
                Log(Inv($"Loop what I just played [analysis]: window {S(window, sr)}, no repeat found, analysis {sw.ElapsedMilliseconds} ms."));
                SaveTake(x, sr, target, "recent", 0, 0, e.CycleLength == 0, null, (int)window, sw.Elapsed.TotalMilliseconds, double.NaN);
                return;
            }
            start = match.Start;
            length = match.Length;
            beats = match.Beats;
            what = L.F("recent.phrase", Sec(length, sr), match.Confidence);
        }

        var loop = LoopFinder.Render(x, start, length, sr);
        e.Post(CommandType.LoadTrack, target, new TrackLoad(
            loop, length, tr.Sync, tr.Volume, tr.Pan, tr.Reverse, Anchor: from + start, Play: true, Beats: beats));
        Forget(target);
        _host.SelectedTrack = target;
        Notify(L.F("recent.done", target + 1, what));
        Log(Inv($"Loop what I just played [analysis]: window {S(window, sr)}, ") +
            (match is null ? "no repeat found" : Inv($"phrase {S(match.Length, sr)}, match {match.Confidence * 100:F0}%")) +
            Inv($", took {S(length, sr)} from {S(start, sr)} after the window start, analysis {sw.ElapsedMilliseconds} ms."));
        SaveTake(x, sr, target, grid ? "recent-grid" : "recent", 0, grid ? cycle : 0, e.CycleLength == 0, null,
                 (int)window, sw.Elapsed.TotalMilliseconds, double.NaN, 0, match, start, length);
    }

    // ------------------------------------------------------------------ diagnostics

    /// <summary>
    /// Keeps a copy of the analysed audio and of the decision (last <see cref="KeepTakes"/> takes), so the analysis
    /// can be checked and tuned on real playing. Runs after the loop is posted; never delays it.
    /// </summary>
    private void SaveTake(float[] x, int sr, int track, string mode, int takeStart, double unit, bool definesCycle,
                          SmartCut? cut, int rawLength, double analysisMs, double gapMs, int closed = 0,
                          LoopMatch? recent = null, int recentStart = 0, int recentLength = 0)
    {
        try
        {
            Directory.CreateDirectory(TakesFolder);
            string name = $"{DateTime.Now:yyyyMMdd-HHmmss}-t{track + 1}-{mode}";
            string wav = Path.Combine(TakesFolder, name + ".wav");
            using (var w = new WaveFileWriter(wav, WaveFormat.CreateIeeeFloatWaveFormat(sr, 1)))
                w.WriteSamples(x, 0, x.Length);
            var m = cut?.Match ?? recent;
            var meta = new
            {
                Mode = mode,
                SampleRate = sr,
                TakeStart = takeStart,
                TakeLength = rawLength,
                GridUnit = unit,
                BeatsPerBar = _host.Settings.BeatsPerBar,
                PlayerAccuracy = _host.Settings.PlayerAccuracy,
                Bpm = _host.Settings.Bpm,
                FixedTempo = _host.Settings.FixedTempo,
                DefinesCycle = definesCycle,
                Result = cut?.Result.ToString() ?? (recent is null ? "NoRepeat" : "Loop"),
                Match = m is null ? null : new { m.Start, m.Length, m.Confidence, m.Repeats, m.Beats },
                Cut = cut is null ? new { Start = recentStart, Length = recentLength, Units = 0 } : new { cut.Start, cut.Length, cut.Units },
                ClosedLength = closed,
                AnalysisMs = Math.Round(analysisMs, 1),
                GapMs = double.IsNaN(gapMs) ? (double?)null : Math.Round(gapMs, 1),
            };
            File.WriteAllText(Path.Combine(TakesFolder, name + ".json"),
                              JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }));

            foreach (var old in new DirectoryInfo(TakesFolder).GetFiles("*.wav").OrderByDescending(f => f.Name).Skip(KeepTakes))
            {
                old.Delete();
                var json = Path.ChangeExtension(old.FullName, ".json");
                if (File.Exists(json)) File.Delete(json);
            }
        }
        catch (Exception ex)
        {
            Log($"Could not save the take for analysis: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ helpers

    private static bool WaitFor(Func<bool> condition, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > ms) return false;
            Thread.Sleep(2);
        }
        return true;
    }

    /// <summary>Waits until the input up to <paramref name="time"/> has reached the history (input latency).</summary>
    private static bool WaitForInput(LooperEngine e, long time)
    {
        var sw = Stopwatch.StartNew();
        while (e.HistoryEnd < time)
        {
            if (sw.ElapsedMilliseconds > 800) return false;
            Thread.Sleep(2);
        }
        return true;
    }

    /// <summary>Seconds for the player, in the chosen language.</summary>
    private static string Sec(long frames, int sr) => L.F("unit.sec2", frames / (double)sr);

    /// <summary>Seconds for the analysis lines of the journal, which stay in English.</summary>
    private static string S(long frames, int sr) => (frames / (double)sr).ToString("0.00", CultureInfo.InvariantCulture) + " s";

    private static string Inv(FormattableString s) => FormattableString.Invariant(s);

    private static string Count(bool bars, long n) => L.P(bars ? "unit.bars" : "unit.cycles", n);
}
