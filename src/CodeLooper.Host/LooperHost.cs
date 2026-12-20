using System.IO;
using System.Runtime;
using CodeLooper.Audio;
using CodeLooper.Control;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using CodeLooper.Session;
using CodeLooper.Settings;

namespace CodeLooper.Services;

/// <summary>
/// Owns the audio engine, the audio driver and the CODE connection, and turns footswitch / MIDI /
/// keyboard input into looper actions. The devices come from the <see cref="IPlatform"/> the app passes in. MIDI is handled on the driver thread so commands keep their
/// exact timing; UI notifications are raised through the events below (any thread).
/// </summary>
public sealed class LooperHost : IDisposable
{
    private readonly object _learnLock = new();
    private readonly IPlatform _platform;
    private IMidiInput? _extraMidi;
    private (LooperAction action, int track, bool revert)? _learn;
    private int _selected;
    private readonly SmartLoop _smart;

    /// <param name="sandbox">
    /// Settings to run with instead of the saved ones (developer pictures and checks): nothing is saved, no journal
    /// is kept and the amp is left alone.
    /// </param>
    public LooperHost(IPlatform platform, AppSettings? sandbox = null)
    {
        _platform = platform;
        Amp = new CodeAmp(platform.Midi);
        _smart = new SmartLoop(this);
        Takes = new TakeWatcher(this);
        Settings = sandbox ?? AppSettings.Load();
        IsSandbox = sandbox is not null;
        if (!IsSandbox) OpenJournal();
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        Amp.MessageReceived += OnAmpMessage;
        Amp.Log += m => Log?.Invoke(m);
    }

    public AppSettings Settings { get; }

    /// <summary>Running on settings of its own that are never saved (see the constructor).</summary>
    public bool IsSandbox { get; }

    /// <summary>Finished takes: journal lines and the timing check.</summary>
    internal TakeWatcher Takes { get; }

    /// <summary>Output muted regardless of settings (developer snapshot runs).</summary>
    public bool Silent { get; set; }
    public LooperEngine? Engine { get; private set; }
    public IAudioDuplex? Audio { get; private set; }
    public CodeAmp Amp { get; }
    public string? AudioError { get; private set; }

    public int SelectedTrack
    {
        get => _selected;
        set
        {
            int count = Engine?.Tracks.Count ?? Settings.TrackCount;
            _selected = Math.Clamp(value, 0, Math.Max(0, count - 1));
            SelectedTrackChanged?.Invoke(_selected);
        }
    }

    public event Action<string>? Log;
    public event Action? AudioStateChanged;
    public event Action<int>? SelectedTrackChanged;
    /// <summary>(message, fromAmp, isEcho, handledAsBinding)</summary>
    public event Action<MidiMessage, bool, bool, bool>? MidiActivity;
    public event Action<MidiBinding>? BindingLearned;
    public event Action<LooperAction, int>? ActionExecuted;
    /// <summary>A short message worth showing to the player (smart loop results).</summary>
    public event Action<string>? Notice;

    internal void RaiseNotice(string message)
    {
        Log?.Invoke(message);
        Journal(message);
        Notice?.Invoke(message);
    }

    /// <summary>A line for the log list and the journal file, not shown as a notice.</summary>
    internal void RaiseLog(string message)
    {
        Log?.Invoke(message);
        Journal(message);
    }

    /// <summary>A line for the journal file only (details for diagnosis).</summary>
    internal void JournalOnly(string message) => Journal(message);

    // ------------------------------------------------------------------ journal file

    private readonly object _journalLock = new();
    private StreamWriter? _journal;

    /// <summary>What the looper did and decided (commands with the track state, smart loop analysis), for diagnosis.</summary>
    public static string JournalPath => Path.Combine(AppSettings.Folder, "looper.log");

    private void OpenJournal()
    {
        try
        {
            Directory.CreateDirectory(AppSettings.Folder);
            var info = new FileInfo(JournalPath);
            bool append = !info.Exists || info.Length < 2_000_000;
            _journal = new StreamWriter(JournalPath, append, System.Text.Encoding.UTF8) { AutoFlush = true };
            _journal.WriteLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  CODE Looper ====");
        }
        catch { _journal = null; }
    }

    /// <summary>Every line the journal gets, also in a sandbox, where no file is written (the tests read it).</summary>
    internal event Action<string>? Journaled;

    private void Journal(string message)
    {
        Journaled?.Invoke(message);
        lock (_journalLock)
        {
            try { _journal?.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {message}"); }
            catch { /* the journal is best effort */ }
        }
    }

    private static string Describe(LoopTrack tr, int sr) =>
        tr.State + (tr.Length > 0 ? FormattableString.Invariant($" {tr.Length / (double)sr:0.00} s") : "") + (tr.UndoCount > 0 ? $", layers {tr.UndoCount}" : "");

    // ------------------------------------------------------------------ audio

    public bool StartAudio()
    {
        StopAudio();
        AudioError = null;
        try
        {
            var audio = _platform.OpenAudio(new AudioOptions
            {
                CaptureDeviceId = Settings.CaptureDeviceId,
                RenderDeviceId = Settings.RenderDeviceId,
                Exclusive = Settings.Exclusive,
                BufferMs = Settings.BufferMs,
                InputChannel = Settings.InputChannel,
            });

            if (Engine is null || Engine.SampleRate != audio.SampleRate || Engine.Tracks.Count != Settings.TrackCount
                || Math.Abs(Engine.MaxLoopSeconds - Settings.MaxLoopSeconds) > 1 || Engine.UndoDepth != Math.Max(1, Settings.UndoDepth))
            {
                StopPerformance();
                Engine?.Dispose();
                Engine = new LooperEngine(audio.SampleRate, Settings.TrackCount, Settings.MaxLoopSeconds, Settings.UndoDepth);
            }
            ApplyEngineSettings();
            audio.ExtraInputLatencyFrames = MsToFrames(Settings.CurrentLatencyOffsetMs);
            audio.Error += OnAudioError;
            audio.Start(Engine);
            Audio = audio;
            RaiseLog(L.F("log.audio", audio.CaptureName, audio.RenderName, audio.SampleRate, L.T(Settings.Exclusive ? "audio.exclusiveMode" : "audio.sharedMode"), Settings.BufferMs));
            Journal(FormattableString.Invariant($"Latencies: in {Engine.InputLatencyFrames * 1000.0 / audio.SampleRate:0.0} ms, out {Engine.OutputLatencyFrames * 1000.0 / audio.SampleRate:0.0} ms, ") +
                    FormattableString.Invariant($"footswitch {Engine.ControllerLatencyFrames * 1000.0 / audio.SampleRate:0.0} ms; flow: {Settings.Flow}, fixed tempo {(Settings.FixedTempo ? $"{Settings.Bpm} BPM, {Settings.BeatsPerBar} beats" : "no")}, ") +
                    $"quantize {(Settings.QuantizeToCycle ? "yes" : "no")}, count-in {(Settings.CountIn ? "yes" : "no")}, smart loop {(Settings.SmartLoop ? "yes" : "no")} (player {Settings.PlayerAccuracy}), " +
                    $"record length {(Settings.RecordBars > 0 ? $"{Settings.RecordBars} bars" : "by press")}, start on sound {(Settings.StartOnSound ? "yes" : "no")}, " +
                    $"metronome {(Settings.Metronome ? "on" : "off")} ({Settings.MetronomeSound}), timing analysis {(Settings.TimingAnalysis ? "yes" : "no")}, " +
                    $"double stop clears {(Settings.DoubleStopClears ? "yes" : "no")}, autosave {(Settings.Autosave ? "yes" : "no")}, language {L.Language}.");
            AudioStateChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            AudioError = ex.Message;
            RaiseLog(L.F("log.audioFailed", ex.Message));
            AudioStateChanged?.Invoke();
            return false;
        }
    }

    public void StopAudio()
    {
        var a = Audio;
        Audio = null;
        if (a is null) return;
        a.Error -= OnAudioError;
        a.Dispose();
        AudioStateChanged?.Invoke();
    }

    private void OnAudioError(string message)
    {
        AudioError = message;
        RaiseLog(message); // in the journal too: a lost device is found there afterwards
        AudioStateChanged?.Invoke();
    }

    public void ApplyEngineSettings()
    {
        var e = Engine;
        if (e is null) return;
        var s = Settings;
        e.Flow = s.Flow;
        e.QuantizeToCycle = s.QuantizeToCycle;
        e.FixedTempo = s.FixedTempo;
        e.CountIn = s.CountIn;
        e.RecordBars = s.RecordBars;
        e.StartOnSound = s.StartOnSound;
        if (e.CycleLength == 0) e.Bpm = s.Bpm;
        e.Metronome.BeatsPerBar = s.BeatsPerBar;
        e.Metronome.Enabled = s.Metronome;
        e.Metronome.Volume = (float)s.MetronomeVolume;
        e.Metronome.Sound = Enum.TryParse<MetronomeSound>(s.MetronomeSound, out var sound) ? sound : MetronomeSound.Click;
        e.InputGain = (float)DbToGain(s.InputGainDb);
        e.MasterGain = Silent ? 0f : (float)DbToGain(s.MasterGainDb);
        e.MonitorGain = s.SoftwareMonitoring ? 1f : 0f;
        e.ControllerLatencyFrames = MsToFrames(s.ControllerLatencyMs);
    }

    public void ApplyLatencyOffset(double ms)
    {
        Settings.CurrentLatencyOffsetMs = ms;
        Audio?.ApplyExtraInputLatency(MsToFrames(ms));
        SaveSettings();
    }

    public int MsToFrames(double ms) => (int)Math.Round(ms * (Engine?.SampleRate ?? 48000) / 1000.0);

    public static double DbToGain(double db) => Math.Pow(10, db / 20);

    public void SaveSettings()
    {
        if (IsSandbox) return;
        try { Settings.Save(); }
        catch (Exception ex) { Log?.Invoke(L.F("log.settingsFailed", ex.Message)); }
    }

    // ------------------------------------------------------------------ CODE

    public bool ConnectAmp()
    {
        Amp.Channel = Settings.CodeMidiChannel;
        bool ok = Amp.TryConnect(Settings.CodeMidiDevice);
        if (ok)
        {
            _ = Task.Run(async () =>
            {
                await Amp.RequestCurrentSettingsAsync(1000);
                int n = await Amp.ReadAllPresetsAsync();
                Log?.Invoke(L.F("log.presetsRead", n));
            });
        }
        return ok;
    }

    public void ConnectExtraMidi()
    {
        _extraMidi?.Dispose();
        _extraMidi = null;
        var name = Settings.ExtraMidiInput;
        if (string.IsNullOrWhiteSpace(name)) return;
        int idx = MidiNames.Find(_platform.Midi.Inputs(), name);
        if (idx < 0) { Log?.Invoke(L.F("log.midiNotFound", name)); return; }
        try
        {
            _extraMidi = _platform.Midi.OpenInput(idx);
            _extraMidi.MessageReceived += m => OnMidi(m, fromAmp: false, echo: false);
            Log?.Invoke(L.F("log.midiConnected", _extraMidi.Name));
        }
        catch (Exception ex)
        {
            Log?.Invoke(L.F("log.midiFailed", ex.Message));
        }
    }

    private void OnAmpMessage(MidiMessage msg, bool echo) => OnMidi(msg, fromAmp: true, echo);

    private void OnMidi(MidiMessage msg, bool fromAmp, bool echo)
    {
        bool handled = false;
        try
        {
            if (!echo && msg.Kind is MidiKind.ControlChange or MidiKind.ProgramChange or MidiKind.NoteOn)
            {
                // CODE echoes delay time as MSB/LSB pairs; never bind those.
                bool bindable = !(fromAmp && msg.Kind == MidiKind.ControlChange && msg.Data1 is CodeCC.DelayTimeLsb or CodeCC.DelayTimeMsb);
                (LooperAction action, int track, bool revert)? learn;
                lock (_learnLock) { learn = _learn; if (bindable) _learn = null; }

                if (learn is { } l && bindable)
                {
                    var binding = new MidiBinding
                    {
                        Trigger = MidiTrigger.FromMessage(msg, fromAmp),
                        Action = l.action,
                        Track = l.track,
                        RevertAmp = fromAmp && l.revert,
                    };
                    if (binding.RevertAmp) RevertAmp(msg);
                    BindingLearned?.Invoke(binding);
                    handled = true;
                }
                else
                {
                    foreach (var b in Settings.MidiBindings)
                    {
                        if (!b.Trigger.Matches(msg, fromAmp)) continue;
                        if (b.RevertAmp && fromAmp) RevertAmp(msg);
                        Execute(b.Action, b.Track);
                        handled = true;
                        break;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log?.Invoke(L.F("log.midiError", ex.Message));
        }
        MidiActivity?.Invoke(msg, fromAmp, echo, handled);
    }

    /// <summary>Undo the amp-side effect of a footswitch press that we use as a looper switch.</summary>
    private void RevertAmp(MidiMessage msg)
    {
        if (msg.Kind == MidiKind.ControlChange && CodeCC.BlockForOnOffCc(msg.Data1) is not null)
        {
            Amp.SendControlChange(msg.Data1, msg.Data2 == 0 ? 1 : 0);
        }
        else if (msg.Kind == MidiKind.ProgramChange && Amp.PreviousProgram >= 0 && Amp.PreviousProgram != msg.Data1)
        {
            Amp.SelectPreset(Amp.PreviousProgram);
        }
    }

    public void BeginLearn(LooperAction action, int track, bool revert)
    {
        lock (_learnLock) _learn = (action, track, revert);
    }

    public void CancelLearn()
    {
        lock (_learnLock) _learn = null;
    }

    public bool IsLearning { get { lock (_learnLock) return _learn is not null; } }

    // ------------------------------------------------------------------ actions

    private const long DoubleStopMs = 500;
    private int _lastStopTrack = -1;
    private long _lastStopMs = long.MinValue / 2;

    public void Execute(LooperAction action, int track = -1)
    {
        if (action == LooperAction.ToggleTuner)
        {
            // only the screen changes: the window opens or closes the tuner
            Journal("Command ToggleTuner");
            ActionExecuted?.Invoke(action, -1);
            return;
        }
        var e = Engine;
        if (e is null) return;
        int t = track >= 0 && track < e.Tracks.Count ? track : _selected;
        var tr = e.Tracks[t];
        Journal($"Command {action} -> track {t + 1} ({Describe(tr, e.SampleRate)})" +
                (e.CycleLength > 0 ? FormattableString.Invariant($", cycle {e.CycleLength / (double)e.SampleRate:0.00} s") : ""));

        switch (action)
        {
            case LooperAction.RecPlay:
                if (WillWrite(tr)) RecallTrackPreset(t);
                if (tr.State == TrackState.Recording
                    && _smart.TryClose(e, t, CommandType.RecPlay, Settings.Flow == RecordFlow.RecordDubPlay ? SmartNext.Dub : SmartNext.Play))
                    break;
                if (tr.State == TrackState.Empty) _smart.Forget(t);
                e.Post(CommandType.RecPlay, t);
                break;
            case LooperAction.Overdub:
                if (tr.State != TrackState.Overdubbing) RecallTrackPreset(t);
                if (tr.State == TrackState.Recording && _smart.TryClose(e, t, CommandType.Overdub, SmartNext.Dub)) break;
                e.Post(CommandType.Overdub, t);
                break;
            case LooperAction.Stop:
            {
                // The first press acts at once; a second one on the same track within half a second clears it.
                long ms = Environment.TickCount64;
                bool twice = Settings.DoubleStopClears && _lastStopTrack == t && ms - _lastStopMs <= DoubleStopMs;
                _lastStopTrack = t;
                _lastStopMs = twice ? long.MinValue / 2 : ms;
                if (twice)
                {
                    if (tr.State != TrackState.Empty) ClearTrack(e, t);
                    break;
                }
                if (tr.State == TrackState.Recording && _smart.TryClose(e, t, CommandType.Stop, SmartNext.Stop)) break;
                e.Post(CommandType.Stop, t);
                break;
            }
            case LooperAction.Undo:
                if (tr.State is TrackState.Playing or TrackState.Stopped && tr.UndoCount == 0 && _smart.TryRevert(e, t)) break;
                if (tr.State == TrackState.Empty && e.CanUndoClear(t)) RaiseNotice(L.T("notice.restored"));
                e.Post(CommandType.Undo, t);
                break;
            case LooperAction.Redo: e.Post(CommandType.Redo, t); break;
            case LooperAction.UndoRedo:
                if (tr.State is TrackState.Playing or TrackState.Stopped && tr.UndoCount == 0 && _smart.TryRevert(e, t)) break;
                if (tr.State == TrackState.Empty && e.CanUndoClear(t)) RaiseNotice(L.T("notice.restored"));
                e.Post(tr.UndoCount > 0 || tr.State is TrackState.Overdubbing or TrackState.Recording || tr.RedoCount == 0 ? CommandType.Undo : CommandType.Redo, t);
                break;
            case LooperAction.Clear:
                ClearTrack(e, t);
                break;
            case LooperAction.CaptureRecent:
                _smart.CaptureRecent(e, t);
                break;
            case LooperAction.RecordPerformance:
                if (Performance?.IsRecording == true) StopPerformance();
                else StartPerformance();
                break;
            case LooperAction.SelectTrack:
                SelectedTrack = t;
                RecallTrackPreset(t);
                break;
            case LooperAction.NextTrack:
                SelectedTrack = (_selected + 1) % e.Tracks.Count;
                RecallTrackPreset(_selected);
                break;
            case LooperAction.PreviousTrack:
                SelectedTrack = (_selected + e.Tracks.Count - 1) % e.Tracks.Count;
                RecallTrackPreset(_selected);
                break;
            case LooperAction.PlayAll: e.Post(CommandType.PlayAll); break;
            case LooperAction.StopAll: e.Post(CommandType.StopAll); break;
            case LooperAction.PlayStopAll:
                bool anyPlaying = e.Tracks.Any(x => x.State is TrackState.Playing or TrackState.Overdubbing or TrackState.Recording);
                e.Post(anyPlaying ? CommandType.StopAll : CommandType.PlayAll);
                break;
            case LooperAction.Restart: e.Post(CommandType.Restart); break;
            case LooperAction.ClearAll:
                for (int i = 0; i < e.Tracks.Count; i++) _smart.Forget(i);
                if (e.Tracks.Any(HasLoop)) RaiseNotice(L.T("notice.clearedAll"));
                e.Post(CommandType.ClearAll);
                break;
            case LooperAction.ToggleMetronome:
                Settings.Metronome = !Settings.Metronome;
                e.Metronome.Enabled = Settings.Metronome;
                if (Settings.Metronome && e.CycleLength == 0) e.Post(CommandType.ResetMetronome);
                break;
            case LooperAction.NextPreset:
                if (Amp.IsConnected) Amp.SelectPreset((Math.Max(0, Amp.CurrentProgram) + 1) % CodeCatalog.PresetCount);
                break;
            case LooperAction.PreviousPreset:
                if (Amp.IsConnected) Amp.SelectPreset((Math.Max(0, Amp.CurrentProgram) + CodeCatalog.PresetCount - 1) % CodeCatalog.PresetCount);
                break;
        }
        ActionExecuted?.Invoke(action, t);
    }

    /// <summary>A finished loop that a clear would remove (and undo bring back).</summary>
    private static bool HasLoop(LoopTrack tr) =>
        tr.Length > 0 && !tr.IsFinishing && tr.State is TrackState.Playing or TrackState.Stopped or TrackState.Overdubbing;

    private void ClearTrack(LooperEngine e, int t)
    {
        _smart.Forget(t);
        if (HasLoop(e.Tracks[t])) RaiseNotice(L.F("notice.cleared", t + 1));
        e.Post(CommandType.Clear, t);
    }

    private static bool WillWrite(LoopTrack tr) => tr.State switch
    {
        TrackState.Empty => true,
        TrackState.Playing => true, // REC/PLAY on a playing track starts an overdub
        _ => false,
    };

    private void RecallTrackPreset(int track)
    {
        if (!Settings.RecallPresetOnRecord || !Amp.IsConnected) return;
        if (track < 0 || track >= Settings.TrackPresets.Length) return;
        if (Settings.TrackPresets[track] is int p && p != Amp.CurrentProgram) Amp.SelectPreset(p);
    }

    // ------------------------------------------------------------------ performance recording

    /// <summary>The performance being recorded (or the last one), null before the first.</summary>
    public PerformanceRecorder? Performance { get; private set; }

    /// <summary>A performance recording started or stopped (any thread).</summary>
    public event Action? PerformanceChanged;

    public bool IsRecordingPerformance => Performance?.IsRecording == true;

    public void StartPerformance()
    {
        var e = Engine;
        if (e is null || Silent || IsRecordingPerformance) return;
        try
        {
            Performance = new PerformanceRecorder(e);
            string path = PerformanceRecorder.NewPath(PerformanceRecorder.DefaultFolder, DateTime.Now);
            Performance.Start(path);
            RaiseLog(L.F("log.perfStarted", path));
        }
        catch (Exception ex)
        {
            Performance = null;
            RaiseNotice(L.F("perf.failed", ex.Message));
        }
        PerformanceChanged?.Invoke();
    }

    /// <summary>Stops the performance recording, if one is going on, and says where it is.</summary>
    public void StopPerformance()
    {
        var rec = Performance;
        if (rec is null) return;
        RecordingResult? result;
        try { result = rec.Stop(); }
        catch (Exception ex)
        {
            RaiseNotice(L.F("perf.failed", ex.Message));
            PerformanceChanged?.Invoke();
            return;
        }
        if (result is null) return;
        Performance = null;
        RaiseNotice(L.F(result.LimitReached ? "perf.savedLimit" : "perf.saved", Path.GetFileName(result.Path), Duration(result.Seconds)));
        Journal(FormattableString.Invariant($"Performance: {result.Path}, {result.Seconds:0.0} s, dropped {result.Dropped} frames, clipped {result.Clipped} samples."));
        if (result.Dropped > 0) RaiseLog(L.F("log.perfDropped", result.Dropped * 1000.0 / (Engine?.SampleRate ?? 48000)));
        if (result.Clipped > 0) RaiseLog(L.T("log.perfClipped"));
        PerformanceChanged?.Invoke();
    }

    /// <summary>m:ss or h:mm:ss.</summary>
    public static string Duration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, Math.Round(seconds)));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    public void Dispose()
    {
        StopPerformance();
        StopAudio();
        Engine?.Dispose();
        _extraMidi?.Dispose();
        Amp.Dispose();
        lock (_journalLock)
        {
            _journal?.Dispose();
            _journal = null;
        }
    }
}
