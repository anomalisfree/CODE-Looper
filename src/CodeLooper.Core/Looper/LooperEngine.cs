using System.Collections.Concurrent;
using System.Diagnostics;
using CodeLooper.Audio;

namespace CodeLooper.Looper;

/// <summary>
/// Multi-track looper DSP core with latency compensation.
/// <para>
/// Timeline model ("musical time", in frames): the audio callback for the block starting at engine
/// frame <c>n</c> happens at musical time <c>n</c>. Output rendered in that block is heard
/// <see cref="OutputLatencyFrames"/> later, so it carries the loop for musical time <c>n + Lout</c>.
/// Input delivered in that block was played <see cref="InputLatencyFrames"/> earlier, i.e. at
/// musical time <c>n - Lin</c>. Every loop position is a function of musical time, so overdubs are
/// written exactly where the player heard the loop, and the start/stop of a recording falls exactly
/// on the moment the button was pressed.
/// </para>
/// Commands are posted from any thread and applied at the start of the next audio block.
/// </summary>
public sealed class LooperEngine : IDisposable
{
    private readonly ConcurrentQueue<LoopCommand> _commands = new();
    private readonly ConcurrentQueue<FinishedTake> _finished = new();
    private readonly LoopTrack[] _tracks;
    private readonly float[] _history;
    private readonly int _historyMask;
    private readonly int _crossfade;
    private readonly int _ramp;
    private readonly int _swapFade;
    private readonly int _minLoop;
    private readonly int _undoDepth;
    private readonly int _capacity;
    private readonly float[] _smoothVolume;
    private readonly Thread _allocator;
    private readonly AutoResetEvent _allocSignal = new(false);
    private volatile bool _disposed;

    private long _now;
    private long _blockTicks;
    private long _cycleLength;
    private long _cycleAnchor;
    private double _beatsPerCycle = 4;
    private double _bpm = 120;
    private long _metroAnchor;
    private long _countInUntil = long.MinValue;
    private float _inputPeak;
    private float _outputPeak;
    private int _clipCount;

    // First-note detection (start on sound): a peak envelope against a threshold well above the quietest input of
    // the last seconds (the amp's noise floor), and either a quiet moment before the note or a sharp jump.
    private const int FloorWindows = 250;
    private readonly int _winFrames;
    private readonly float[] _winMeans = new float[FloorWindows];
    private int _winFilled, _winIndex, _winCount;
    private double _winSum;
    private float _env;
    private readonly float _envRelease;
    private readonly float[] _envRing = new float[2048];
    private readonly int _envLag;
    private int _quietRun;
    private float _soundThreshold = 0.01f;
    private readonly int _onsetHoldoff;
    private readonly int _onsetPre;
    private readonly int _quietNeeded;

    private long _lastOnset = long.MinValue;

    // What sounded (loops and drums, after the master volume) by musical time, so that a performance recording can
    // put it together with the guitar played at the same moment (which arrives in-latency + out-latency later).
    private readonly float[] _mix;
    private readonly int _mixMask;
    private SpscRing? _tap;
    private readonly float[] _tapBlock = new float[8192];
    private long _tapDropped;

    // Clears that undo can still take back: each Clear / Clear all that removed loops is one generation.
    private int _clearGen;
    private int _clearAllGen = -1;

    /// <summary>Seconds of input kept for "smart loop" (finding the repeated phrase in what was just played).</summary>
    public const double DefaultHistorySeconds = 64;

    public LooperEngine(int sampleRate, int trackCount = 4, double maxLoopSeconds = 120, int undoDepth = 8,
                        double historySeconds = DefaultHistorySeconds)
    {
        if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        SampleRate = sampleRate;
        _capacity = (int)Math.Min(int.MaxValue / 2, (long)(sampleRate * Math.Max(5, maxLoopSeconds)));
        _crossfade = Math.Max(16, sampleRate / 100);        // 10 ms seam crossfade
        _ramp = Math.Max(16, sampleRate * 3 / 1000);        // 3 ms gain ramps
        _swapFade = Math.Max(16, sampleRate / 100);          // 10 ms crossfade when a playing loop is swapped
        _minLoop = sampleRate / 10;                         // 100 ms
        _undoDepth = Math.Max(1, undoDepth);
        int hist = 1;
        long wanted = Math.Max(sampleRate, (long)(sampleRate * Math.Clamp(historySeconds, 1, 300)));
        while (hist < wanted) hist <<= 1;               // ≥ 1 s of input history
        _history = new float[hist];
        _historyMask = hist - 1;
        _tracks = new LoopTrack[Math.Clamp(trackCount, 1, 16)];
        for (int i = 0; i < _tracks.Length; i++)
            _tracks[i] = new LoopTrack(i, _capacity, _crossfade, _undoDepth);
        _smoothVolume = new float[_tracks.Length];
        for (int i = 0; i < _smoothVolume.Length; i++) _smoothVolume[i] = 1f;
        _winFrames = Math.Max(64, sampleRate / 50);              // 20 ms windows, the last 5 s kept
        _envRelease = (float)Math.Exp(-1.0 / (0.010 * sampleRate)); // 10 ms release
        _envLag = Math.Min(_envRing.Length - 1, sampleRate * 15 / 1000);
        _onsetHoldoff = sampleRate * 80 / 1000;                   // the footswitch press itself is not a note
        _onsetPre = sampleRate * 5 / 1000;                        // keep the very start of the attack
        _quietNeeded = sampleRate * 20 / 1000;
        int mixFrames = 1;
        while (mixFrames < sampleRate * 2) mixFrames <<= 1;   // ≥ 2 s: more than any latency
        _mix = new float[mixFrames * 2];
        _mixMask = mixFrames - 1;
        Metronome = new Metronome(sampleRate);
        Calibrator = new LatencyCalibrator(sampleRate);
        _allocator = new Thread(AllocatorLoop) { IsBackground = true, Name = "Looper undo allocator", Priority = ThreadPriority.BelowNormal };
        _allocator.Start();
    }

    public int SampleRate { get; }
    public int UndoDepth => _undoDepth;

    /// <summary>Input history kept, in frames (indexed by musical time, latency-aligned like recordings).</summary>
    public int HistoryFrames => _history.Length;

    /// <summary>Musical time up to which (exclusive) the input history is filled.</summary>
    public long HistoryEnd => Volatile.Read(ref _now) - _inLatency;

    /// <summary>
    /// Musical time of a control press happening now (the same mapping commands get: current time minus
    /// the controller latency). For keyboard/mouse the controller latency is normally 0.
    /// </summary>
    public long PressTime() => EstimateNow() - _controllerLatency;

    /// <summary>
    /// Copies input history starting at musical time <paramref name="from"/> (any thread). Returns false when the
    /// range is not (or no longer) in the history. A margin of one second is kept away from the write position.
    /// </summary>
    public bool ReadHistory(long from, Span<float> destination)
    {
        long end = HistoryEnd;
        long oldest = end - _history.Length + SampleRate;
        if (from < oldest || from + destination.Length > end || from < 0) return false;
        for (int i = 0; i < destination.Length; i++)
            destination[i] = _history[(from + i) & _historyMask];
        return HistoryEnd - _history.Length + SampleRate <= from; // not overwritten while copying
    }
    public IReadOnlyList<LoopTrack> Tracks => _tracks;

    /// <summary>The next recording that has ended (any thread), oldest first.</summary>
    public bool TryGetFinishedTake(out FinishedTake take) => _finished.TryDequeue(out take);

    /// <summary>
    /// Starts (or with null stops) sending what is heard to <paramref name="ring"/>: interleaved stereo, the guitar
    /// (input) together with the loops and drums that sounded with it, after the master volume. Clicks are left out.
    /// </summary>
    public void SetPerformanceTap(SpscRing? ring) => Volatile.Write(ref _tap, ring);

    /// <summary>Frames the performance tap could not hand over (its reader fell behind).</summary>
    public long PerformanceFramesDropped => Interlocked.Read(ref _tapDropped);
    public Metronome Metronome { get; }
    public LatencyCalibrator Calibrator { get; }
    public int CapacityFrames => _capacity;
    public double MaxLoopSeconds => _capacity / (double)SampleRate;

    // ------------------------------------------------------------------ settings (any thread)

    private volatile int _outLatency;
    private volatile int _inLatency;
    private volatile int _controllerLatency;
    private volatile float _inputGain = 1f;
    private volatile float _masterGain = 1f;
    private volatile float _monitorGain;
    private volatile bool _quantizeToCycle;
    private volatile bool _fixedTempo;
    private volatile bool _countIn;
    private volatile int _countInBars = 1;
    private volatile bool _restartWhenAllStopped = true;
    private volatile int _flow;
    private volatile int _recordBars;
    private volatile bool _startOnSound;

    /// <summary>Frames between the audio callback and the sound leaving the speaker.</summary>
    public int OutputLatencyFrames { get => _outLatency; set => _outLatency = Math.Max(0, value); }

    /// <summary>Frames between the guitar sound and its arrival in the audio callback.</summary>
    public int InputLatencyFrames { get => _inLatency; set => _inLatency = Math.Max(0, value); }

    /// <summary>Extra delay of the controller (footswitch → amp → MIDI) subtracted from command times.</summary>
    public int ControllerLatencyFrames { get => _controllerLatency; set => _controllerLatency = Math.Max(0, value); }

    public float InputGain { get => _inputGain; set => _inputGain = Math.Clamp(value, 0f, 8f); }
    public float MasterGain { get => _masterGain; set => _masterGain = Math.Clamp(value, 0f, 2f); }

    /// <summary>Software monitoring of the input (0 = off). Keep off when the amp plays the guitar itself.</summary>
    public float MonitorGain { get => _monitorGain; set => _monitorGain = Math.Clamp(value, 0f, 2f); }

    /// <summary>Start and stop recordings of additional tracks on cycle boundaries.</summary>
    public bool QuantizeToCycle { get => _quantizeToCycle; set => _quantizeToCycle = value; }

    /// <summary>Fixed tempo: the first loop is rounded to whole bars of <see cref="Bpm"/>.</summary>
    public bool FixedTempo { get => _fixedTempo; set => _fixedTempo = value; }

    /// <summary>With fixed tempo, count in before the first recording.</summary>
    public bool CountIn { get => _countIn; set => _countIn = value; }

    public int CountInBars { get => _countInBars; set => _countInBars = Math.Clamp(value, 1, 4); }

    /// <summary>When everything is stopped, PLAY restarts the loops from their beginning.</summary>
    public bool RestartWhenAllStopped { get => _restartWhenAllStopped; set => _restartWhenAllStopped = value; }

    public RecordFlow Flow { get => (RecordFlow)_flow; set => _flow = (int)value; }

    /// <summary>
    /// Set recording length in bars (0 = a take ends at the press). A take then closes by itself after that many
    /// bars, as if the button had been pressed exactly there. The first loop needs <see cref="FixedTempo"/> (the bar
    /// is known only then); later takes use the bar of the loop's tempo, and synced tracks at least one whole cycle.
    /// </summary>
    public int RecordBars { get => _recordBars; set => _recordBars = Math.Clamp(value, 0, 64); }

    /// <summary>
    /// A take starts with the player's first note instead of the press (a few milliseconds before its attack).
    /// A count-in still decides the start of the first loop.
    /// </summary>
    public bool StartOnSound { get => _startOnSound; set => _startOnSound = value; }

    /// <summary>Undo on this (empty) track would bring back loops removed by a Clear or Clear all (any thread; a hint).</summary>
    public bool CanUndoClear(int track)
    {
        var tr = Track(track);
        if (tr is null || tr.StateValue != TrackState.Empty) return false;
        return Volatile.Read(ref tr.ClearedValid) || (_clearAllGen == _clearGen && _clearGen > 0 && _tracks.Any(x => Volatile.Read(ref x.ClearedValid)));
    }

    /// <summary>Input level (peak) a first note has to reach now, from the noise of the last seconds.</summary>
    public float SoundThreshold => _soundThreshold;

    // ------------------------------------------------------------------ state (UI)

    /// <summary>Musical time at the start of the next audio block.</summary>
    public long Now => Volatile.Read(ref _now);

    /// <summary>Musical time "right now", extrapolated from the last audio block (for smooth UI).</summary>
    public long EstimateNow()
    {
        long n = Volatile.Read(ref _now);
        long ticks = Volatile.Read(ref _blockTicks);
        if (ticks == 0) return n;
        long elapsed = Stopwatch.GetTimestamp() - ticks;
        long frames = elapsed * SampleRate / Stopwatch.Frequency;
        return n + Math.Clamp(frames, 0, SampleRate / 5);
    }

    public long CycleLength => Volatile.Read(ref _cycleLength);
    public long CycleAnchor => Volatile.Read(ref _cycleAnchor);

    /// <summary>Beats in one master cycle (defines the tempo of a free-tempo loop).</summary>
    public double BeatsPerCycle
    {
        get => _beatsPerCycle;
        set { if (value is >= 1 and <= 256) _beatsPerCycle = value; }
    }

    /// <summary>Tempo. Derived from the master cycle once it exists; settable before that.</summary>
    public double Bpm
    {
        get
        {
            long c = CycleLength;
            return c > 0 ? 60.0 * SampleRate * _beatsPerCycle / c : _bpm;
        }
        set
        {
            if (value is < 20 or > 400) return;
            long c = CycleLength;
            if (c > 0) _beatsPerCycle = Math.Max(1, Math.Round(value * c / (60.0 * SampleRate)));
            else _bpm = value;
        }
    }

    /// <summary>Audio thread: true while any track is (or is about to be) written.</summary>
    internal bool IsWritingAudio
    {
        get
        {
            foreach (var t in _tracks)
                if (t.SegmentCount > t.SegmentCursor || t.StateValue is TrackState.Armed or TrackState.Recording) return true;
            return false;
        }
    }

    /// <summary>Audio thread: true while no loop is audible (latency can change without a click).</summary>
    internal bool IsPlaybackSilent
    {
        get
        {
            foreach (var t in _tracks)
                if (t.PlayGain > 0f || t.StateValue is TrackState.Playing or TrackState.Overdubbing) return false;
            return true;
        }
    }

    public float TakeInputPeak() { float p = _inputPeak; _inputPeak = 0; return p; }
    public float TakeOutputPeak() { float p = _outputPeak; _outputPeak = 0; return p; }
    public int ClipCount => _clipCount;

    // ------------------------------------------------------------------ commands

    public void Post(CommandType type, int track = -1, object? payload = null)
        => _commands.Enqueue(new LoopCommand(type, track, Stopwatch.GetTimestamp(), long.MinValue, payload));

    /// <summary>
    /// Ends the first take on <paramref name="track"/> as if the press had been handled at
    /// <paramref name="musicalTime"/>, even if the recording has already gone past it (the smart loop decides a
    /// little after the press). Other commands and other states keep the usual clamping.
    /// </summary>
    public void PostEndAt(CommandType type, int track, long musicalTime)
        => _commands.Enqueue(new LoopCommand(type, track, 0, musicalTime, PastPress.Instance));

    private sealed class PastPress
    {
        public static readonly PastPress Instance = new();
    }

    /// <summary>Posts a command with an explicit musical time (tests, sample-accurate automation).</summary>
    public void PostAt(CommandType type, int track, long musicalTime, object? payload = null)
        => _commands.Enqueue(new LoopCommand(type, track, 0, musicalTime, payload));

    // ------------------------------------------------------------------ audio

    /// <summary>
    /// Processes one block. <paramref name="input"/> is mono, <paramref name="output"/> is interleaved stereo
    /// (frames = output.Length / 2). Must be called from a single audio thread.
    /// </summary>
    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        int frames = output.Length / 2;
        long n = _now;
        int lout = _outLatency;
        int lin = _inLatency;
        long ticks = Stopwatch.GetTimestamp();
        Volatile.Write(ref _blockTicks, ticks);

        DrainCommands(n, lin, lout, ticks);

        bool listening = false;
        foreach (var t in _tracks)
        {
            if (t.WaitSound && t.StateValue == TrackState.Armed) listening = true;
            if (t.Planned > 0 && t.LengthFrames == 0 && t.StateValue == TrackState.Recording && t.Anchor + t.Planned <= n + lout + frames)
                AutoClose(t, n - lin);
        }

        bool anySolo = false;
        foreach (var t in _tracks)
            if (t.Solo && t.StateValue != TrackState.Empty) { anySolo = true; break; }

        Span<float> panL = stackalloc float[_tracks.Length];
        Span<float> panR = stackalloc float[_tracks.Length];
        for (int k = 0; k < _tracks.Length; k++)
        {
            float pan = _tracks[k].Pan;
            panL[k] = pan <= 0 ? 1f : 1f - pan;
            panR[k] = pan >= 0 ? 1f : 1f + pan;
        }

        double beatLen, gridAnchor;
        long cycle = _cycleLength;
        if (cycle > 0) { beatLen = cycle / _beatsPerCycle; gridAnchor = _cycleAnchor; }
        else { beatLen = SampleRate * 60.0 / _bpm; gridAnchor = _metroAnchor; }
        bool metroOn = Metronome.Enabled;
        var sound = Metronome.Sound;
        bool calibrating = Calibrator.State == CalibrationState.Running;
        var tap = Volatile.Read(ref _tap);
        int tapFill = 0;

        float ig = _inputGain, mg = _masterGain, mon = _monitorGain;
        float inPeak = _inputPeak, outPeak = _outputPeak;
        float volStep = 1f / Math.Max(1, _ramp * 4);

        for (int i = 0; i < frames; i++)
        {
            float x = (i < input.Length ? input[i] : 0f) * ig;
            long tIn = n + i - lin;
            long tOut = n + i + lout;
            _history[tIn & _historyMask] = x;
            float ax = Math.Abs(x);
            if (ax > inPeak) inPeak = ax;
            bool onset = FollowInput(tIn, ax);
            if (onset) _lastOnset = tIn;
            if (listening) listening = ListenForTakes(tIn, onset);

            float l = 0f, r = 0f;
            for (int k = 0; k < _tracks.Length; k++)
            {
                var tr = _tracks[k];
                if (tr.SegmentCount > tr.SegmentCursor) RecordSample(tr, tIn, x);

                ref float sv = ref _smoothVolume[k];
                float tv = tr.Volume;
                if (sv != tv) sv = sv < tv ? Math.Min(tv, sv + volStep) : Math.Max(tv, sv - volStep);

                float s = PlaySample(tr, tOut, anySolo) * sv;
                if (s != 0f)
                {
                    l += s * panL[k];
                    r += s * panR[k];
                    float a = Math.Abs(s);
                    if (a > tr.PeakValue) tr.PeakValue = a;
                }
            }

            float click = 0f, drums = 0f;
            if (calibrating)
            {
                click = Calibrator.RenderClick(tOut);
                Calibrator.Analyze(tIn, x);
            }
            else if (tOut < _countInUntil || (metroOn && sound == MetronomeSound.Click))
            {
                click = Metronome.Render(tOut, gridAnchor, beatLen);
            }
            else if (metroOn)
            {
                drums = Metronome.RenderDrums(sound, tOut, gridAnchor, beatLen);
            }

            // what is heard of the music (not the clicks, not the monitored guitar), for a performance recording
            l = (l + drums) * mg;
            r = (r + drums) * mg;
            long mi = (tOut & _mixMask) << 1;
            _mix[mi] = l;
            _mix[mi + 1] = r;
            if (tap is not null)
            {
                long ri = (tIn & _mixMask) << 1; // the music that sounded while this guitar sample was played
                _tapBlock[tapFill++] = _mix[ri] + x;
                _tapBlock[tapFill++] = _mix[ri + 1] + x;
                if (tapFill == _tapBlock.Length) { HandOver(tap, tapFill); tapFill = 0; }
            }

            l += (click + x * mon) * mg;
            r += (click + x * mon) * mg;
            float ao = Math.Max(Math.Abs(l), Math.Abs(r));
            if (ao > outPeak) outPeak = ao;
            if (ao > 1f) { _clipCount++; l = Math.Clamp(l, -1f, 1f); r = Math.Clamp(r, -1f, 1f); }
            output[2 * i] = l;
            output[2 * i + 1] = r;
        }

        if (tap is not null && tapFill > 0) HandOver(tap, tapFill);
        _inputPeak = inPeak;
        _outputPeak = outPeak;
        Volatile.Write(ref _now, n + frames);
        AfterBlock(n + frames);
    }

    private void HandOver(SpscRing tap, int count)
    {
        int written = tap.Write(_tapBlock.AsSpan(0, count));
        if (written < count) Interlocked.Add(ref _tapDropped, (count - written) / 2);
    }

    private float PlaySample(LoopTrack tr, long t, bool anySolo)
    {
        int len = tr.LengthFrames;
        if (len <= 0) return 0f;
        bool audible = (tr.StateValue == TrackState.Playing || tr.StateValue == TrackState.Overdubbing)
                       && !tr.ClearPending && t >= tr.PlayFrom && !tr.Mute && (!anySolo || tr.Solo);
        float g = tr.PlayGain;
        if (audible)
        {
            if (g < 1f) g = Math.Min(1f, g + 1f / _ramp);
        }
        else if (g > 0f)
        {
            g = Math.Max(0f, g - 1f / _ramp);
        }
        tr.PlayGain = g;
        if (g <= 0f)
        {
            if (tr.FadeLeft > 0) { tr.FadeLeft = 0; tr.OldBuffer = null; }
            return 0f;
        }
        int pos = (int)LooperMath.Mod(t - tr.Anchor, len);
        int idx = tr.Reverse ? len - 1 - pos : pos;
        float s = tr.Buffer[idx];
        if (tr.FadeLeft > 0 && tr.OldBuffer is { } old)
        {
            // crossfade from the loop that was swapped out
            int op = (int)LooperMath.Mod(t - tr.OldAnchor, tr.OldLength);
            float w = tr.FadeLeft / (float)_swapFade;
            s = s * (1 - w) + old[tr.OldReverse ? tr.OldLength - 1 - op : op] * w;
            if (--tr.FadeLeft == 0) tr.OldBuffer = null;
        }
        return s * g;
    }

    private void RecordSample(LoopTrack tr, long t, float x)
    {
        int c = tr.SegmentCursor;
        while (c < tr.SegmentCount && t >= tr.Segments[c].End)
        {
            FinalizeSegment(tr, ref tr.Segments[c]);
            c++;
        }
        tr.SegmentCursor = c;
        if (c >= tr.SegmentCount) return;

        ref var seg = ref tr.Segments[c];
        if (t < seg.Start) return;
        if (!seg.Begun) BeginSegment(tr, ref seg, t);

        if (seg.Initial)
        {
            long idx = t - tr.Anchor;
            if (idx < 0) return;
            if (idx >= tr.Buffer.Length)
            {
                // Out of memory for this loop: close it at the capacity limit.
                if (tr.LengthFrames == 0) EndInitialRecording(tr, t, TrackState.Playing, t);
                return;
            }
            tr.Buffer[idx] = x;
        }
        else
        {
            int len = tr.LengthFrames;
            if (len <= 0) return;
            int pos = (int)LooperMath.Mod(t - tr.Anchor, len);
            int idx = tr.Reverse ? len - 1 - pos : pos;
            float g = 1f;
            long a = t - seg.Start;
            if (a < _ramp) g = (a + 1) / (float)_ramp;
            if (seg.End != long.MaxValue)
            {
                long b = seg.End - t;
                if (b < _ramp) g = Math.Min(g, b / (float)_ramp);
            }
            tr.ActiveLayer?.SaveBefore(tr.Buffer, idx);
            float keep = 1f - g * (1f - tr.Feedback);
            tr.Buffer[idx] = tr.Buffer[idx] * keep + x * g;
        }
    }

    /// <summary>
    /// The set recording length: the take ends exactly there, as if the button had been pressed at that moment. It is
    /// closed as soon as the output reaches that point (the recording runs on to it), so the loop's first repeat is
    /// heard whole.
    /// </summary>
    private void AutoClose(LoopTrack tr, long recCursor)
    {
        long end = tr.Anchor + tr.Planned;
        EndInitialRecording(tr, end, Flow == RecordFlow.RecordDubPlay ? TrackState.Overdubbing : TrackState.Playing, recCursor);
        tr.AutoClosedAt = end;
    }

    /// <summary>A RecPlay / Overdub press this close to a take's own end was meant for that end: it is done already.</summary>
    private bool IsLatePressForAutoClose(LoopTrack tr, long t)
    {
        if (tr.AutoClosedAt == long.MinValue || tr.LengthFrames <= 0) return false;
        return Math.Abs(t - tr.AutoClosedAt) <= PressGrace(tr.LengthFrames);
    }

    private long PressGrace(long length) => Math.Min(SampleRate * 2 / 5, length / 4);

    /// <summary>
    /// Input envelope and noise floor, every input sample. True when this sample starts a note: the envelope
    /// crosses the threshold after a quiet moment, or jumps to three times its level of 15 ms before.
    /// </summary>
    private bool FollowInput(long t, float a)
    {
        float env = a > _env ? a : _env * _envRelease;
        _env = env;
        int mask = _envRing.Length - 1;
        float past = _envRing[(int)((t - _envLag) & mask)];
        _envRing[(int)(t & mask)] = env;

        _winSum += a;
        if (++_winCount >= _winFrames)
        {
            _winMeans[_winIndex] = (float)(_winSum / _winCount);
            _winIndex = (_winIndex + 1) % FloorWindows;
            if (_winFilled < FloorWindows) _winFilled++;
            float floor = float.MaxValue;
            for (int k = 0; k < _winFilled; k++) floor = Math.Min(floor, _winMeans[k]);
            _soundThreshold = Math.Clamp(floor * 10f, 0.003f, 0.05f); // 20 dB above the noise, −50…−26 dBFS
            _winSum = 0;
            _winCount = 0;
        }

        if (env <= _soundThreshold)
        {
            if (_quietRun < _quietNeeded) _quietRun++;
            return false;
        }
        bool onset = _quietRun >= _quietNeeded || env > 3f * past;
        _quietRun = 0;
        return onset;
    }

    /// <summary>
    /// Tracks waiting for the first note, every input sample. A note starts the take a few milliseconds before its
    /// attack. Just after the press a note counts only if it still sounds when the pause is over: the press itself
    /// (an effect switched on the amp and back) can make a short noise.
    /// </summary>
    private bool ListenForTakes(long t, bool onset)
    {
        bool still = false;
        foreach (var tr in _tracks)
        {
            if (!tr.WaitSound || tr.StateValue != TrackState.Armed) continue;
            int si = FindOpenSegment(tr, initial: true);
            if (si < 0) { tr.WaitSound = false; continue; }
            if (onset && t < tr.SoundFrom)
            {
                if (tr.PendingOnset == long.MinValue) tr.PendingOnset = t;
            }
            else if (onset)
            {
                StartTakeAt(tr, si, t - _onsetPre, t);
                continue;
            }
            else if (tr.PendingOnset != long.MinValue && t >= tr.SoundFrom)
            {
                if (_env > _soundThreshold) { StartTakeAt(tr, si, tr.PendingOnset - _onsetPre, t); continue; }
                tr.PendingOnset = long.MinValue; // it was the press, not a note
            }
            still = true;
        }
        return still;
    }

    /// <summary>Starts the waiting take at <paramref name="start"/> (in the past): what was played since then is taken from the input history.</summary>
    private void StartTakeAt(LoopTrack tr, int si, long start, long upTo)
    {
        tr.WaitSound = false;
        tr.PendingOnset = long.MinValue;
        tr.Anchor = start;
        tr.ArmedStart = start;
        ref var seg = ref tr.Segments[si];
        seg.Start = start;
        seg.Begun = true;
        MarkReference(ref seg, start);
        seg.OnSound = true;
        seg.Pressed = tr.PressedAt;
        int f = tr.Preroll.Length;
        for (int k = 0; k < f; k++) tr.Preroll[k] = _history[(start - f + k) & _historyMask];
        for (long u = start; u < upTo; u++) tr.Buffer[u - start] = _history[u & _historyMask];
        tr.StateValue = TrackState.Recording;
    }

    private void BeginSegment(LoopTrack tr, ref RecordSegment seg, long t)
    {
        seg.Begun = true;
        MarkReference(ref seg, t);
        if (seg.Initial)
        {
            if (tr.StateValue == TrackState.Armed) tr.StateValue = TrackState.Recording;
            int f = tr.Preroll.Length;
            for (int k = 0; k < f; k++)
                tr.Preroll[k] = _history[(t - f + k) & _historyMask];
        }
        else
        {
            var layer = Interlocked.Exchange(ref tr.Standby, null);
            if (layer is not null && layer.Length == tr.LengthFrames)
            {
                if (layer.SavedCount != 0) layer.Reset();
                tr.ActiveLayer = layer;
            }
            else
            {
                tr.ActiveLayer = null;
                tr.UndoUnavailable++;
            }
            _allocSignal.Set();
        }
    }

    /// <summary>
    /// Whether a player starting at <paramref name="t"/> hears the beat (loops play, the metronome is on or a count-in
    /// just ended), and the grid they hear: the cycle's, or before the first loop the metronome's.
    /// </summary>
    private void MarkReference(ref RecordSegment seg, long t)
    {
        long cycle = _cycleLength;
        bool countIn = _countInUntil != long.MinValue && Math.Abs(t - _countInUntil) < SampleRate / 2;
        seg.Referenced = cycle > 0 || Metronome.Enabled || countIn;
        if (cycle > 0) { seg.GridAnchor = _cycleAnchor; seg.GridBeat = cycle / _beatsPerCycle; }
        else if (seg.Referenced) { seg.GridAnchor = _metroAnchor; seg.GridBeat = SampleRate * 60.0 / _bpm; }
        else seg.GridAnchor = seg.GridBeat = 0;
    }

    private void FinalizeSegment(LoopTrack tr, ref RecordSegment seg)
    {
        if (!seg.Begun) return; // closed before it started
        seg.Begun = false;
        long takeStart = seg.Initial ? tr.Anchor : seg.Start;
        if (seg.End != long.MaxValue && seg.End > takeStart)
            _finished.Enqueue(new FinishedTake(tr.Index, takeStart, seg.End, seg.Initial, seg.Referenced, seg.GridAnchor, seg.GridBeat,
                                               seg.OnSound, seg.Pressed, seg.Initial && tr.AutoClosedAt == seg.End));
        if (seg.Initial)
        {
            int len = tr.LengthFrames;
            if (len <= 0) return;
            // Crossfade the end of the loop into the audio that preceded its start, so that the
            // wrap-around from the last sample to the first one is continuous.
            int f = Math.Min(tr.Preroll.Length, len / 4);
            int pre = tr.Preroll.Length - f;
            for (int k = 0; k < f; k++)
            {
                double w = (k + 1) / (double)(f + 1);
                float wIn = (float)Math.Sin(w * Math.PI / 2);
                float wOut = (float)Math.Cos(w * Math.PI / 2);
                int j = len - f + k;
                tr.Buffer[j] = tr.Buffer[j] * wOut + tr.Preroll[pre + k] * wIn;
            }
            tr.Recorded = true;
            tr.BumpVersion();
            _allocSignal.Set();
        }
        else
        {
            var layer = tr.ActiveLayer;
            tr.ActiveLayer = null;
            if (layer is not null)
            {
                if (layer.SavedCount > 0)
                {
                    tr.UndoStack.Add(layer);
                    if (tr.UndoStack.Count > _undoDepth) tr.UndoStack.RemoveAt(0);
                    tr.RedoStack.Clear();
                }
                else if (tr.Standby is null)
                {
                    Interlocked.CompareExchange(ref tr.Standby, layer, null);
                }
            }
            tr.BumpVersion();
            _allocSignal.Set();
        }
    }

    private void AfterBlock(long now)
    {
        bool cleared = false;
        foreach (var tr in _tracks)
        {
            // Drop finished segments.
            if (tr.SegmentCursor > 0)
            {
                int c = tr.SegmentCursor;
                int remaining = tr.SegmentCount - c;
                for (int k = 0; k < remaining; k++) tr.Segments[k] = tr.Segments[c + k];
                tr.SegmentCount = remaining;
                tr.SegmentCursor = 0;
            }

            if (tr.StateValue == TrackState.Armed && tr.SegmentCount > 0 && now >= tr.ArmedStart)
                tr.StateValue = TrackState.Recording;

            if (tr.SegmentCount == 0 && (tr.PendingUndo > 0 || tr.PendingRedo > 0))
                ApplyUndoRedo(tr);

            if (tr.ClearPending && tr.PlayGain <= 0f)
            {
                ResetTrack(tr);
                cleared = true;
            }
        }

        if (cleared && _tracks.All(t => t.StateValue == TrackState.Empty && t.LengthFrames == 0))
        {
            Volatile.Write(ref _cycleLength, 0);
            Volatile.Write(ref _cycleAnchor, 0);
        }
    }

    private void ApplyUndoRedo(LoopTrack tr)
    {
        bool changed = false;
        while (tr.PendingUndo > 0)
        {
            tr.PendingUndo--;
            if (tr.UndoStack.Count == 0) { tr.PendingUndo = 0; break; }
            var layer = tr.UndoStack[^1];
            tr.UndoStack.RemoveAt(tr.UndoStack.Count - 1);
            layer.Swap(tr.Buffer);
            tr.RedoStack.Add(layer);
            changed = true;
        }
        while (tr.PendingRedo > 0)
        {
            tr.PendingRedo--;
            if (tr.RedoStack.Count == 0) { tr.PendingRedo = 0; break; }
            var layer = tr.RedoStack[^1];
            tr.RedoStack.RemoveAt(tr.RedoStack.Count - 1);
            layer.Swap(tr.Buffer);
            tr.UndoStack.Add(layer);
            changed = true;
        }
        if (changed) tr.BumpVersion();
    }

    private static void ResetTrack(LoopTrack tr)
    {
        tr.ClearPending = false;
        tr.LengthFrames = 0;
        tr.Recorded = false;
        tr.PlayFrom = long.MaxValue;
        tr.SegmentCount = 0;
        tr.SegmentCursor = 0;
        tr.ActiveLayer = null;
        tr.UndoStack.Clear();
        tr.RedoStack.Clear();
        tr.PendingUndo = tr.PendingRedo = 0;
        tr.PlayGain = 0f;
        tr.Planned = 0;
        tr.WaitSound = false;
        tr.PendingOnset = long.MinValue;
        tr.BumpVersion();
    }

    // ------------------------------------------------------------------ command handling (audio thread)

    private void DrainCommands(long n, int lin, int lout, long ticks)
    {
        long recCursor = n - lin; // the recording side has processed everything before this time
        while (_commands.TryDequeue(out var cmd))
        {
            long t;
            if (cmd.MusicalTime != long.MinValue)
            {
                t = cmd.MusicalTime;
            }
            else
            {
                long ageFrames = (ticks - cmd.Timestamp) * SampleRate / Stopwatch.Frequency;
                t = n - Math.Max(0, ageFrames) - _controllerLatency;
            }
            bool past = cmd.Payload is PastPress && Track(cmd.Track) is { StateValue: TrackState.Recording } rec
                        && t >= rec.Anchor && cmd.Type is CommandType.RecPlay or CommandType.Stop or CommandType.Overdub;
            t = past ? Math.Min(t, n) : Math.Clamp(t, recCursor, n);
            try
            {
                Execute(cmd, t, n, lout, recCursor);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Looper command {cmd.Type} failed: {ex}");
            }
        }
    }

    private LoopTrack? Track(int index) => index >= 0 && index < _tracks.Length ? _tracks[index] : null;

    private void Execute(LoopCommand cmd, long t, long n, int lout, long recCursor)
    {
        var tr = Track(cmd.Track);
        if (tr is not null && cmd.Type is CommandType.RecPlay or CommandType.Overdub && IsLatePressForAutoClose(tr, t))
        {
            tr.AutoClosedAt = long.MinValue; // a late press for the end the take reached by itself: done already
            return;
        }
        if (tr is not null && cmd.Type is CommandType.RecPlay or CommandType.Overdub or CommandType.Stop
            && tr.StateValue == TrackState.Recording && tr.Planned > 0 && tr.LengthFrames == 0)
        {
            // A press a moment before the set end is meant for that end.
            long end = tr.Anchor + tr.Planned;
            if (end >= t && end - t <= PressGrace(tr.Planned)) t = end;
        }
        switch (cmd.Type)
        {
            case CommandType.RecPlay when tr is not null:
                switch (tr.StateValue)
                {
                    case TrackState.Empty: StartRecording(tr, t, n, lout, recCursor); break;
                    case TrackState.Armed: CancelTrack(tr); break;
                    case TrackState.Recording:
                        EndInitialRecording(tr, t, Flow == RecordFlow.RecordDubPlay ? TrackState.Overdubbing : TrackState.Playing, recCursor);
                        break;
                    case TrackState.Playing: StartOverdub(tr, t); break;
                    case TrackState.Overdubbing: StopOverdub(tr, t, TrackState.Playing, recCursor); break;
                    case TrackState.Stopped: PlayTrack(tr, n, lout); break;
                }
                break;

            case CommandType.Overdub when tr is not null:
                switch (tr.StateValue)
                {
                    case TrackState.Empty: StartRecording(tr, t, n, lout, recCursor); break;
                    case TrackState.Armed: CancelTrack(tr); break;
                    case TrackState.Recording: EndInitialRecording(tr, t, TrackState.Overdubbing, recCursor); break;
                    case TrackState.Playing:
                    case TrackState.Stopped: StartOverdub(tr, t); break;
                    case TrackState.Overdubbing: StopOverdub(tr, t, TrackState.Playing, recCursor); break;
                }
                break;

            case CommandType.Play when tr is not null:
                if (tr.StateValue == TrackState.Stopped) PlayTrack(tr, n, lout);
                break;

            case CommandType.Stop when tr is not null:
                StopTrack(tr, t, recCursor);
                break;

            case CommandType.Undo when tr is not null:
                switch (tr.StateValue)
                {
                    case TrackState.Empty:
                        RestoreCleared(tr, n, lout);
                        break;
                    case TrackState.Armed:
                    case TrackState.Recording:
                        CancelTrack(tr);
                        break;
                    case TrackState.Overdubbing:
                        StopOverdub(tr, t, TrackState.Playing, recCursor);
                        tr.PendingUndo++;
                        break;
                    default:
                        if (!tr.Recorded && tr.LengthFrames > 0) CancelTrack(tr); // undo while finishing the take
                        else tr.PendingUndo++;
                        break;
                }
                break;

            case CommandType.Redo when tr is not null:
                tr.PendingRedo++;
                break;

            case CommandType.Clear when tr is not null:
                if (KeepCleared(tr, _clearGen + 1)) _clearGen++;
                CancelTrack(tr);
                break;

            case CommandType.PlayAll:
            {
                bool anyPlaying = _tracks.Any(x => x.StateValue is TrackState.Playing or TrackState.Overdubbing or TrackState.Recording);
                if (!anyPlaying && _restartWhenAllStopped && CanReanchor()) RestartAll(n, lout);
                foreach (var x in _tracks)
                {
                    if (x.StateValue != TrackState.Stopped || x.LengthFrames <= 0) continue;
                    x.StateValue = TrackState.Playing;
                    if (x.Recorded) x.PlayFrom = long.MinValue;
                }
                break;
            }

            case CommandType.StopAll:
                foreach (var x in _tracks) StopTrack(x, t, recCursor);
                break;

            case CommandType.ClearAll:
            {
                bool kept = false;
                foreach (var x in _tracks) kept |= KeepCleared(x, _clearGen + 1);
                if (kept) _clearAllGen = ++_clearGen;
                foreach (var x in _tracks) CancelTrack(x);
                break;
            }

            case CommandType.Restart:
                if (CanReanchor()) RestartAll(n, lout);
                break;

            case CommandType.LoadTrack when tr is not null && cmd.Payload is TrackLoad load:
                LoadTrack(tr, load, n, lout, recCursor);
                break;

            case CommandType.SetCycle when cmd.Payload is CycleSetup cs:
                if (cs.Length > 0)
                {
                    DropCleared(null);
                    Volatile.Write(ref _cycleLength, cs.Length);
                    Volatile.Write(ref _cycleAnchor, cs.Anchor ?? n + lout);
                    if (cs.BeatsPerCycle >= 1) _beatsPerCycle = cs.BeatsPerCycle;
                }
                break;

            case CommandType.ResetMetronome:
                _metroAnchor = n + lout;
                break;

            case CommandType.StartCalibration when cmd.Payload is CalibrationSetup cal:
                if (!_tracks.Any(x => x.StateValue is TrackState.Recording or TrackState.Overdubbing or TrackState.Armed))
                {
                    long interval = (long)(cal.IntervalSeconds * SampleRate);
                    Calibrator.Start(n + lout + SampleRate / 2, interval, cal.Clicks, cal.CountInClicks);
                }
                break;

            case CommandType.CancelCalibration:
                Calibrator.Cancel();
                break;
        }
    }

    private void StartRecording(LoopTrack tr, long t, long n, int lout, long recCursor)
    {
        long start = t;
        long cycle = _cycleLength;
        // A new take overwrites this track's buffer; a new first loop makes every cleared loop belong to another cycle.
        DropCleared(cycle == 0 ? null : tr);
        bool countIn = cycle == 0 && _fixedTempo && _countIn;
        bool quantized = cycle > 0 && tr.Sync && _quantizeToCycle;
        bool waitSound = _startOnSound && !countIn && !quantized;
        if (quantized)
        {
            long rel = t - _cycleAnchor;
            long prev = _cycleAnchor + (rel >= 0 ? rel / cycle : -((-rel + cycle - 1) / cycle)) * cycle;
            long lateWindow = Math.Min(cycle / 8, SampleRate / 8);
            // A press slightly after a boundary still counts for that boundary (if not yet recorded past it).
            start = t - prev <= lateWindow && prev >= recCursor ? prev : prev + cycle;
            if (start < t && prev < recCursor) start = prev + cycle;
        }
        else if (countIn)
        {
            double bar = BarFrames();
            _metroAnchor = n + lout;                     // first audible click
            start = _metroAnchor + (long)Math.Round(bar * _countInBars);
            _countInUntil = start;
        }

        if (tr.Buffer.Length < _capacity && tr.Spare is not null)
        {
            tr.Buffer = tr.Spare; // the track held a loaded loop; record into the full-size buffer again
            tr.Spare = null;
        }
        tr.ClearPending = false;
        tr.PlayGain = 0f;
        tr.Anchor = start;
        tr.LengthFrames = 0;
        tr.Recorded = false;
        tr.PlayFrom = long.MaxValue;
        tr.ArmedStart = start;
        tr.UndoStack.Clear();
        tr.RedoStack.Clear();
        tr.PendingUndo = tr.PendingRedo = 0;
        tr.ActiveLayer = null;
        tr.SegmentCount = 0;
        tr.SegmentCursor = 0;
        Volatile.Write(ref tr.Planned, PlanLength(tr, cycle));
        if (tr.Planned > 0) _allocSignal.Set(); // the undo layer for the overdub after the set end is ready by then
        tr.AutoClosedAt = long.MinValue;
        tr.WaitSound = false;
        tr.PendingOnset = long.MinValue;
        if (waitSound)
        {
            // Armed until the first note. A note that began just before the press (and still sounds) starts it at once.
            tr.PressedAt = t;
            tr.SoundFrom = t + _onsetHoldoff;
            if (_lastOnset != long.MinValue && _lastOnset < recCursor && t - _lastOnset <= _onsetHoldoff && _env > _soundThreshold)
            {
                AddSegment(tr, _lastOnset - _onsetPre, long.MaxValue, initial: true);
                StartTakeAt(tr, 0, _lastOnset - _onsetPre, recCursor);
                return;
            }
            const long never = long.MaxValue / 4;
            tr.Anchor = never;
            tr.ArmedStart = never;
            tr.WaitSound = true;
            AddSegment(tr, never, long.MaxValue, initial: true);
            tr.StateValue = TrackState.Armed;
            return;
        }
        AddSegment(tr, start, long.MaxValue, initial: true);
        tr.StateValue = start > t ? TrackState.Armed : TrackState.Recording;
    }

    /// <summary>Frames a take started now closes at by itself (set recording length), 0 = at the press.</summary>
    private int PlanLength(LoopTrack tr, long cycle)
    {
        int bars = _recordBars;
        if (bars <= 0) return 0;
        long len;
        if (cycle == 0)
        {
            if (!_fixedTempo) return 0; // the bar of a free first loop is known only when it ends
            double bar = BarFrames();
            long n = Math.Min(bars, Math.Max(1, (long)(_capacity / bar)));
            len = (long)Math.Round(n * bar);
        }
        else
        {
            double bar = cycle * Metronome.BeatsPerBar / _beatsPerCycle;
            if (tr.Sync)
            {
                long k = Math.Max(1, (long)Math.Ceiling(bars * bar / cycle - 1e-6));
                len = Math.Min(k, Math.Max(1, _capacity / cycle)) * cycle;
            }
            else
            {
                len = Math.Min((long)Math.Round(bars * bar), _capacity);
            }
        }
        return len >= _minLoop ? (int)len : 0;
    }

    /// <summary>Keeps the loop a Clear is about to remove, so that undo can bring it back. False when there is none.</summary>
    private bool KeepCleared(LoopTrack tr, int gen)
    {
        if (!tr.Recorded || tr.LengthFrames <= 0 || tr.ClearPending
            || tr.StateValue is not (TrackState.Playing or TrackState.Overdubbing or TrackState.Stopped))
            return false;
        int len = tr.LengthFrames;
        tr.ClearedGen = gen;
        tr.ClearedLength = len;
        tr.ClearedPhase = LooperMath.Mod(tr.Anchor - _cycleAnchor, len);
        tr.ClearedPlaying = tr.StateValue != TrackState.Stopped;
        tr.ClearedCycle = _cycleLength;
        tr.ClearedBeats = _beatsPerCycle;
        tr.ClearedUndo.Clear();
        tr.ClearedRedo.Clear();
        for (int k = 0; k < tr.UndoStack.Count; k++) tr.ClearedUndo.Add(tr.UndoStack[k]);
        if (tr.ActiveLayer is { SavedCount: > 0 } partial)
            tr.ClearedUndo.Add(partial); // the overdub cut short by the clear can be undone after restoring
        else
            for (int k = 0; k < tr.RedoStack.Count; k++) tr.ClearedRedo.Add(tr.RedoStack[k]);
        Volatile.Write(ref tr.ClearedValid, true);
        return true;
    }

    private void DropCleared(LoopTrack? only)
    {
        foreach (var x in _tracks)
        {
            if (only is not null && x != only) continue;
            if (!x.ClearedValid) continue;
            Volatile.Write(ref x.ClearedValid, false);
            x.ClearedUndo.Clear();
            x.ClearedRedo.Clear();
        }
    }

    /// <summary>
    /// Undo on an empty track: brings back what the last clear of this track removed (with the other loops of a
    /// Clear all), in time with what still plays, or from the cycle start when nothing does.
    /// </summary>
    private void RestoreCleared(LoopTrack tr, long n, int lout)
    {
        int gen;
        if (tr.ClearedValid) gen = tr.ClearedGen;
        else if (_clearAllGen == _clearGen && _clearGen > 0) gen = _clearGen;
        else return;

        bool restored = false;
        foreach (var x in _tracks)
        {
            if (!x.ClearedValid || x.ClearedGen != gen || x.StateValue != TrackState.Empty) continue;
            if (_cycleLength == 0)
            {
                if (x.ClearedCycle <= 0) continue;
                long baseTime = n + lout;
                _beatsPerCycle = x.ClearedBeats;
                Volatile.Write(ref _cycleAnchor, baseTime);
                Volatile.Write(ref _cycleLength, x.ClearedCycle);
                _metroAnchor = baseTime;
            }
            x.ClearPending = false;
            x.LengthFrames = x.ClearedLength;
            x.Anchor = _cycleAnchor + x.ClearedPhase;
            x.Recorded = true;
            x.SegmentCount = x.SegmentCursor = 0;
            x.ActiveLayer = null;
            x.PendingUndo = x.PendingRedo = 0;
            x.UndoStack.Clear();
            x.RedoStack.Clear();
            for (int k = 0; k < x.ClearedUndo.Count; k++) x.UndoStack.Add(x.ClearedUndo[k]);
            for (int k = 0; k < x.ClearedRedo.Count; k++) x.RedoStack.Add(x.ClearedRedo[k]);
            while (x.UndoStack.Count > _undoDepth) x.UndoStack.RemoveAt(0);
            x.ClearedUndo.Clear();
            x.ClearedRedo.Clear();
            Volatile.Write(ref x.ClearedValid, false);
            Volatile.Write(ref x.Planned, 0);
            x.AutoClosedAt = long.MinValue;
            x.PlayFrom = long.MinValue;
            x.StateValue = x.ClearedPlaying ? TrackState.Playing : TrackState.Stopped;
            x.BumpVersion();
            restored = true;
        }
        if (restored)
        {
            if (gen == _clearAllGen) _clearAllGen = -1;
            _allocSignal.Set();
        }
    }

    private void EndInitialRecording(LoopTrack tr, long t, TrackState next, long recCursor)
    {
        int si = FindOpenSegment(tr, initial: true);
        if (si < 0) return;
        long t0 = tr.Anchor;
        long raw = t - t0;
        if (raw < _minLoop)
        {
            CancelTrack(tr);
            return;
        }

        long cycle = _cycleLength;
        bool definesCycle = cycle == 0;
        long len;
        double beats = _beatsPerCycle;
        if (definesCycle)
        {
            if (_fixedTempo)
            {
                double bar = BarFrames();
                long bars = Math.Max(1, (long)Math.Round(raw / bar));
                long cap = Math.Max(1, (long)(_capacity / bar));
                bars = Math.Min(bars, cap);
                len = (long)Math.Round(bars * bar);
                beats = bars * Metronome.BeatsPerBar;
            }
            else
            {
                len = Math.Min(raw, _capacity);
                beats = AutoBeats(len);
            }
        }
        else if (tr.Sync)
        {
            long k = _quantizeToCycle
                ? Math.Max(1, (raw + cycle - 1) / cycle)
                : Math.Max(1, (long)Math.Round(raw / (double)cycle));
            k = Math.Min(k, Math.Max(1, _capacity / cycle));
            len = k * cycle;
        }
        else
        {
            len = Math.Min(raw, _capacity);
        }

        long end = t0 + len;
        tr.Segments[si].End = Math.Max(end, tr.Segments[si].Start + 1);
        tr.LengthFrames = (int)len;
        tr.PlayFrom = end;
        if (definesCycle)
        {
            _beatsPerCycle = beats;
            Volatile.Write(ref _cycleAnchor, t0);
            Volatile.Write(ref _cycleLength, len);
            _countInUntil = long.MinValue;
        }

        tr.StateValue = next;
        if (next == TrackState.Overdubbing)
            AddSegment(tr, Math.Max(end, recCursor + _ramp), long.MaxValue, initial: false);
        _allocSignal.Set();
    }

    private void StartOverdub(LoopTrack tr, long t)
    {
        if (tr.LengthFrames <= 0) return;
        if (tr.StateValue == TrackState.Stopped) tr.PlayFrom = long.MinValue;
        if (AddSegment(tr, t, long.MaxValue, initial: false))
            tr.StateValue = TrackState.Overdubbing;
    }

    private void StopOverdub(LoopTrack tr, long t, TrackState next, long recCursor)
    {
        int si = FindOpenSegment(tr, initial: false);
        if (si >= 0)
        {
            ref var seg = ref tr.Segments[si];
            seg.End = Math.Max(seg.Start, Math.Max(t, recCursor + _ramp));
        }
        tr.StateValue = next;
    }

    private void StopTrack(LoopTrack tr, long t, long recCursor)
    {
        switch (tr.StateValue)
        {
            case TrackState.Armed: CancelTrack(tr); break;
            case TrackState.Recording: EndInitialRecording(tr, t, TrackState.Stopped, recCursor); break;
            case TrackState.Overdubbing: StopOverdub(tr, t, TrackState.Stopped, recCursor); break;
            case TrackState.Playing: tr.StateValue = TrackState.Stopped; break;
        }
    }

    private void PlayTrack(LoopTrack tr, long n, int lout)
    {
        bool anyPlaying = _tracks.Any(x => x != tr && x.StateValue is TrackState.Playing or TrackState.Overdubbing or TrackState.Recording or TrackState.Armed);
        if (!anyPlaying && _restartWhenAllStopped && CanReanchor()) RestartAll(n, lout);
        tr.StateValue = TrackState.Playing;
        if (tr.Recorded) tr.PlayFrom = long.MinValue;
    }

    /// <summary>Re-anchors every loop so that the cycle restarts at the first output we can still affect.</summary>
    private void RestartAll(long n, int lout)
    {
        long baseTime = n + lout;
        long cycle = _cycleLength;
        foreach (var x in _tracks)
        {
            if (x.LengthFrames <= 0) continue;
            x.Anchor = cycle > 0 && x.Sync
                ? baseTime + LooperMath.Mod(x.Anchor - _cycleAnchor, x.LengthFrames)
                : baseTime;
            if (x.PlayFrom != long.MaxValue) x.PlayFrom = long.MinValue;
        }
        if (cycle > 0) Volatile.Write(ref _cycleAnchor, baseTime);
        _metroAnchor = baseTime;
    }

    /// <summary>Loops can be moved on the timeline only when nothing is being written.</summary>
    private bool CanReanchor()
    {
        foreach (var x in _tracks)
        {
            if (x.SegmentCount > x.SegmentCursor || x.StateValue == TrackState.Armed) return false;
            if (x.LengthFrames > 0 && !x.Recorded) return false;
        }
        return true;
    }

    private void CancelTrack(LoopTrack tr)
    {
        if (tr.StateValue == TrackState.Empty && tr.LengthFrames == 0) return;
        tr.StateValue = TrackState.Empty;
        tr.SegmentCount = 0;
        tr.SegmentCursor = 0;
        tr.ActiveLayer = null;
        tr.ClearPending = true;
        if (_countInUntil != long.MinValue && !_tracks.Any(x => x.StateValue == TrackState.Armed))
            _countInUntil = long.MinValue;
    }

    private void LoadTrack(LoopTrack tr, TrackLoad load, long n, int lout, long recCursor)
    {
        bool play = load.Play, overdub = load.Overdub, swap = false;
        if (load.Length <= 0 || load.Buffer.Length < load.Length) return;
        if (load.ReplacesRecordingFrom is long from)
        {
            // Smart loop: replaces the take that is still being recorded, if it is still that take.
            if (tr.StateValue != TrackState.Recording || tr.Anchor != from || tr.LengthFrames != 0) return;
            int open = FindOpenSegment(tr, initial: true);
            if (open >= 0 && tr.Segments[open].Begun && recCursor > from)
            {
                ref var seg = ref tr.Segments[open];
                _finished.Enqueue(new FinishedTake(tr.Index, from, recCursor, true, seg.Referenced, seg.GridAnchor, seg.GridBeat,
                                                   seg.OnSound, seg.Pressed));
            }
        }
        else if (load.ReplacesLoopFrom is long loopFrom)
        {
            // Smart loop on a grid: the loop closed by the press is already playing; swap it for the trimmed one.
            if (tr.Anchor != loopFrom || tr.LengthFrames != load.ReplacesLoopLength || tr.UndoStack.Count != 0
                || tr.StateValue is not (TrackState.Playing or TrackState.Stopped or TrackState.Overdubbing))
                return;
            play = tr.StateValue != TrackState.Stopped;
            overdub = tr.StateValue == TrackState.Overdubbing;
            swap = tr.PlayGain > 0f;
            if (swap)
            {
                tr.OldBuffer = tr.Buffer;
                tr.OldLength = tr.LengthFrames;
                tr.OldAnchor = tr.Anchor;
                tr.OldReverse = tr.Reverse;
                tr.FadeLeft = _swapFade;
            }
        }
        else if (tr.StateValue is TrackState.Recording or TrackState.Overdubbing or TrackState.Armed)
        {
            return;
        }
        DropCleared(_cycleLength == 0 || (load.ResetsCycle && load.ReplacesLoopFrom is not null) ? null : tr);
        Volatile.Write(ref tr.Planned, 0);
        tr.AutoClosedAt = long.MinValue;
        // Keep the full-size buffer: a later recording on this track needs the whole capacity again.
        if (tr.Buffer.Length >= _capacity) tr.Spare = tr.Buffer;
        tr.Buffer = load.Buffer;
        tr.LengthFrames = load.Length;
        tr.Recorded = true;
        tr.ClearPending = false;
        tr.SegmentCount = tr.SegmentCursor = 0;
        tr.ActiveLayer = null;
        tr.PendingUndo = tr.PendingRedo = 0;
        tr.UndoStack.Clear();
        tr.RedoStack.Clear();
        tr.Volume = load.Volume;
        tr.Pan = load.Pan;
        tr.Reverse = load.Reverse;
        tr.Sync = load.Sync;
        if (_cycleLength == 0 || (load.ResetsCycle && load.ReplacesLoopFrom is not null))
        {
            Volatile.Write(ref _cycleLength, load.Length);
            Volatile.Write(ref _cycleAnchor, load.Anchor ?? n + lout);
            _beatsPerCycle = load.Beats >= 1 ? load.Beats : AutoBeats(load.Length);
        }
        tr.Anchor = load.Anchor ?? (load.Sync ? _cycleAnchor : n + lout);
        tr.PlayFrom = long.MinValue;
        if (!swap) tr.PlayGain = 0f;
        tr.StateValue = play ? TrackState.Playing : TrackState.Stopped;
        // The overdub starts a moment later so that the undo layer for the new length is allocated by then.
        if (play && overdub && AddSegment(tr, recCursor + _ramp + SampleRate / 25, long.MaxValue, initial: false))
            tr.StateValue = TrackState.Overdubbing;
        if (_countInUntil != long.MinValue && !_tracks.Any(x => x.StateValue == TrackState.Armed))
            _countInUntil = long.MinValue;
        tr.BumpVersion();
        _allocSignal.Set();
    }

    private bool AddSegment(LoopTrack tr, long start, long end, bool initial)
    {
        if (tr.SegmentCount >= LoopTrack.MaxSegments) return false;
        tr.Segments[tr.SegmentCount++] = new RecordSegment { Start = start, End = end, Initial = initial };
        return true;
    }

    private static int FindOpenSegment(LoopTrack tr, bool initial)
    {
        for (int i = tr.SegmentCount - 1; i >= tr.SegmentCursor; i--)
            if (tr.Segments[i].Initial == initial && tr.Segments[i].End == long.MaxValue) return i;
        return -1;
    }

    private double BarFrames() => SampleRate * 60.0 / _bpm * Metronome.BeatsPerBar;

    /// <summary>Length of a bar at the set tempo, in frames (fixed-tempo grid).</summary>
    public double BarLength => BarFrames();

    /// <summary>Beats a free-tempo loop of this length would get (any thread).</summary>
    public double GuessBeats(long length) => AutoBeats(length);

    /// <summary>Guesses how many beats a free-tempo loop holds so that the tempo lands near 110 BPM.</summary>
    internal double AutoBeats(long length)
    {
        double seconds = length / (double)SampleRate;
        int bpb = Metronome.BeatsPerBar;
        double best = bpb, bestScore = double.MaxValue;
        foreach (double b in new double[] { 1, 2, 3, 4, 6, 8, 12, 16, 24, 32, 48, 64 })
        {
            double bpm = 60 * b / seconds;
            if (bpm is < 50 or > 220) continue;
            double score = Math.Abs(Math.Log(bpm / 110.0)) + (b % bpb == 0 ? 0 : 0.35);
            if (score < bestScore) { bestScore = score; best = b; }
        }
        return best;
    }

    // ------------------------------------------------------------------ background allocation of undo layers

    private void AllocatorLoop()
    {
        while (!_disposed)
        {
            _allocSignal.WaitOne(250);
            if (_disposed) break;
            foreach (var tr in _tracks)
            {
                int len = tr.LengthFrames;
                if (len <= 0 && tr.StateValue is TrackState.Recording or TrackState.Armed) len = Volatile.Read(ref tr.Planned);
                if (len <= 0) continue;
                var current = Volatile.Read(ref tr.Standby);
                if (current is not null && current.Length == len) continue;
                try
                {
                    var layer = new UndoLayer(len);
                    Interlocked.CompareExchange(ref tr.Standby, layer, current);
                }
                catch (OutOfMemoryException)
                {
                    // undo simply becomes unavailable for the next pass
                }
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _allocSignal.Set();
        _allocator.Join(1000);
        _allocSignal.Dispose();
    }
}
