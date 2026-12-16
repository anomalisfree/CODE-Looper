using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeLooper.Audio;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Mac.PortAudio;

namespace CodeLooper.Mac.Audio;

/// <summary>
/// The macOS audio driver: one PortAudio duplex stream (CoreAudio), float samples, the looper run in the stream's
/// callback on CoreAudio's real-time I/O thread. Input and output latencies come from the callback's timestamps
/// (when the first input sample was captured, when the first output sample will be heard) and reach the engine by
/// the same rules as in <c>WasapiDuplex</c>: fast during the first seconds, later only while nothing records or
/// plays. Calibration adds <see cref="ExtraInputLatencyFrames"/>.
/// </summary>
public sealed unsafe class PortAudioDuplex : IAudioDuplex
{
    private const double MaxLatencySeconds = 2;

    private readonly int _inChannels;
    private readonly int _outChannels;
    private readonly int _inChannel; // -1 = average of all channels
    private readonly int _bufferFrames;
    private readonly double _streamInLatency; // seconds, PortAudio's figure, used when a callback has no timestamps
    private readonly double _streamOutLatency;
    private GCHandle _self;
    private IntPtr _stream;
    private bool _paInitialized;
    private volatile bool _running;
    private LooperEngine? _engine;
    private float[] _mono;
    private float[] _stereo;

    private double _emaIn = double.NaN;
    private double _emaOut = double.NaN;
    private long _startTicks;
    private long _underruns, _overruns;
    private long _lastCallbackStart, _longestGap, _longestCallback, _longestEntryDelay, _shortestSlack = long.MaxValue;
    private long _callbacks, _timeJumps;
    private double _lastDacTime;
    private int _lastFrames;
    private volatile int _extraInputFrames;
    private int _failed;
    private Timer? _watchTimer;
    private CallbackWatch? _watch;

    public PortAudioDuplex(AudioOptions options)
    {
        Pa.Check(Pa.Pa_Initialize(), "PortAudio");
        _paInitialized = true;
        try
        {
            var (cap, ren) = MacAudioDevices.Choose(MacAudioDevices.List(), options.CaptureDeviceId, options.RenderDeviceId);
            if (cap is null) throw new InvalidOperationException(L.T("audio.noCapture"));
            if (ren is null) throw new InvalidOperationException(L.T("audio.noRender"));
            CaptureName = cap.Name;
            RenderName = ren.Name;
            SampleRate = cap.SampleRate;
            _inChannels = cap.Inputs;
            _outChannels = Math.Min(2, ren.Outputs);
            _inChannel = options.InputChannel >= _inChannels ? -1 : options.InputChannel;
            _bufferFrames = FramesFor(options.BufferMs, SampleRate);
            _mono = new float[_bufferFrames * 2];
            _stereo = new float[_bufferFrames * 4];

            var capInfo = Pa.Pa_GetDeviceInfo(cap.Index);
            var renInfo = Pa.Pa_GetDeviceInfo(ren.Index);
            var inParams = new Pa.StreamParameters
            {
                Device = cap.Index, ChannelCount = _inChannels, SampleFormat = Pa.Float32,
                SuggestedLatency = capInfo->DefaultLowInputLatency,
            };
            var outParams = new Pa.StreamParameters
            {
                Device = ren.Index, ChannelCount = _outChannels, SampleFormat = Pa.Float32,
                SuggestedLatency = renInfo->DefaultLowOutputLatency,
            };
            _self = GCHandle.Alloc(this);
            int err = Pa.Pa_OpenStream(out _stream, &inParams, &outParams, SampleRate, (nuint)_bufferFrames, Pa.ClipOff,
                                       &Callback, (void*)GCHandle.ToIntPtr(_self));
            if (err < 0)
            {
                _stream = IntPtr.Zero;
                throw new InvalidOperationException($"{cap.Name} / {ren.Name}, {SampleRate} Hz: {Pa.Error(err)}");
            }
            var info = Pa.Pa_GetStreamInfo(_stream);
            if (info != null)
            {
                _streamInLatency = info->InputLatency;
                _streamOutLatency = info->OutputLatency;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string CaptureName { get; } = "";
    public string RenderName { get; } = "";
    public int SampleRate { get; }
    public bool IsRunning => _running;

    /// <summary>Converter / USB delay not visible in the timestamps (set by calibration).</summary>
    public int ExtraInputLatencyFrames { get => _extraInputFrames; set => _extraInputFrames = value; }

    public event Action<string>? Error;

    public AudioStats Stats => new(
        SampleRate,
        L.F("audio.format", SampleRate, 32, " float", _inChannels),
        L.F("audio.format", SampleRate, 32, " float", _outChannels),
        _bufferFrames,
        double.IsNaN(_emaIn) ? 0 : _emaIn * 1000.0 / SampleRate,
        double.IsNaN(_emaOut) ? 0 : _emaOut * 1000.0 / SampleRate,
        _stream == IntPtr.Zero ? 0 : Pa.Pa_GetStreamCpuLoad(_stream),
        Interlocked.Read(ref _underruns),
        Interlocked.Read(ref _overruns),
        0,
        false);

    /// <summary>PortAudio's figures for the open stream (seconds): what the system reports, not a measurement.</summary>
    public (double Input, double Output) StreamLatency => (_streamInLatency, _streamOutLatency);

    /// <summary>How the audio thread kept its deadlines since the last call (see <see cref="TakeCallbackTimes"/>).</summary>
    /// <param name="Gap">The longest time between the starts of two callbacks.</param>
    /// <param name="Callback">The longest callback, from its first line to its last.</param>
    /// <param name="EntryDelay">The longest wait between CoreAudio's call and the first line of managed code (a garbage
    /// collection in progress holds the thread there).</param>
    /// <param name="Slack">The shortest time left, when a callback was done, before its first output sample was due at
    /// the converter.</param>
    /// <param name="Count">Callbacks so far.</param>
    /// <param name="TimeJumps">Callbacks so far whose output time did not follow on from the one before: CoreAudio
    /// skipped a cycle, a dropout even when PortAudio raises no flag.</param>
    public readonly record struct CallbackTimes(TimeSpan Gap, TimeSpan Callback, TimeSpan EntryDelay, TimeSpan Slack, long Count, long TimeJumps);

    /// <summary>
    /// How close the audio thread came to its deadlines since the last call (then the longest and shortest figures start
    /// again). A garbage collection pause that holds the thread shows here.
    /// </summary>
    public CallbackTimes TakeCallbackTimes()
    {
        long gap = Interlocked.Exchange(ref _longestGap, 0);
        long callback = Interlocked.Exchange(ref _longestCallback, 0);
        long entry = Interlocked.Exchange(ref _longestEntryDelay, 0);
        long slack = Interlocked.Exchange(ref _shortestSlack, long.MaxValue);
        static TimeSpan Span(long ticks) => Stopwatch.GetElapsedTime(0, ticks);
        return new(Span(gap), Span(callback), Span(entry), slack == long.MaxValue ? TimeSpan.Zero : Span(slack),
                   Interlocked.Read(ref _callbacks), Interlocked.Read(ref _timeJumps));
    }

    /// <summary>The buffer length in frames, from <see cref="AudioOptions.BufferMs"/>.</summary>
    public static int FramesFor(int bufferMs, int sampleRate) => Math.Clamp((int)Math.Round(bufferMs * sampleRate / 1000.0), 32, 8192);

    // ------------------------------------------------------------------ run

    public void Start(LooperEngine engine)
    {
        if (_running) return;
        if (engine.SampleRate != SampleRate)
            throw new InvalidOperationException($"Engine runs at {engine.SampleRate} Hz, device at {SampleRate} Hz.");
        _engine = engine;
        _startTicks = Stopwatch.GetTimestamp();
        _lastCallbackStart = 0;
        _lastDacTime = 0;
        _failed = 0;
        _running = true;
        int err = Pa.Pa_StartStream(_stream);
        if (err < 0)
        {
            _running = false;
            throw new InvalidOperationException(L.F("audio.renderError", Pa.Error(err)));
        }
        _watch = new CallbackWatch(_bufferFrames, SampleRate);
        _watchTimer = new Timer(static s => ((PortAudioDuplex)s!).Watch(), this, WatchPeriodMs, WatchPeriodMs);
    }

    public void Stop()
    {
        StopWatch();
        if (!_running) return;
        _running = false;
        if (_stream != IntPtr.Zero) Pa.Pa_StopStream(_stream);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Callback(void* input, void* output, nuint frameCount, Pa.CallbackTimeInfo* time, nuint status, void* user)
    {
        PortAudioDuplex? self = null;
        try
        {
            self = (PortAudioDuplex)GCHandle.FromIntPtr((IntPtr)user).Target!;
            self.Process((float*)input, (float*)output, (int)frameCount, time, status);
            return Pa.Continue;
        }
        catch (Exception ex)
        {
            // nothing may be thrown back into CoreAudio: stop the stream and report on another thread
            if (self is not null && Interlocked.Exchange(ref self._failed, 1) == 0)
            {
                string message = L.F("audio.renderError", ex.Message);
                ThreadPool.UnsafeQueueUserWorkItem(s => s.Fail(message), self, preferLocal: false);
            }
            if (output != null) new Span<float>(output, (int)frameCount * Math.Max(1, self?._outChannels ?? 2)).Clear();
            return Pa.Abort;
        }
    }

    private void Process(float* input, float* output, int frames, Pa.CallbackTimeInfo* time, nuint status)
    {
        long start = Stopwatch.GetTimestamp();
        if (_lastCallbackStart != 0 && start - _lastCallbackStart > Volatile.Read(ref _longestGap))
            Volatile.Write(ref _longestGap, start - _lastCallbackStart);
        _lastCallbackStart = start;
        // PortAudio's times on the Mac are the host clock in seconds, the clock Stopwatch reads
        bool timed = time != null && time->CurrentTime > 0 && time->OutputBufferDacTime > 0;
        if (timed)
        {
            long entry = start - (long)(time->CurrentTime * Stopwatch.Frequency);
            if (entry > Volatile.Read(ref _longestEntryDelay)) Volatile.Write(ref _longestEntryDelay, entry);
            if (_lastDacTime > 0)
            {
                double step = time->OutputBufferDacTime - _lastDacTime, expected = _lastFrames / (double)SampleRate;
                if (Math.Abs(step - expected) > expected / 2) Interlocked.Increment(ref _timeJumps);
            }
            _lastDacTime = time->OutputBufferDacTime;
            _lastFrames = frames;
        }

        if ((status & (Pa.InputUnderflow | Pa.OutputUnderflow)) != 0) Interlocked.Increment(ref _underruns);
        if ((status & (Pa.InputOverflow | Pa.OutputOverflow)) != 0) Interlocked.Increment(ref _overruns);

        if (frames > _mono.Length)
        {
            // PortAudio keeps to the requested buffer, so this should not happen; it allocates on the audio thread
            _mono = new float[frames * 2];
            _stereo = new float[frames * 4];
        }
        var mono = _mono.AsSpan(0, frames);
        var stereo = _stereo.AsSpan(0, frames * 2);
        ReadInput(input, mono);

        var engine = _engine;
        if (!_running || engine is null)
        {
            stereo.Clear();
        }
        else
        {
            MeasureLatencies(engine, time);
            engine.Process(mono, stereo);
        }
        WriteOutput(stereo, output, frames);

        long end = Stopwatch.GetTimestamp();
        if (end - start > Volatile.Read(ref _longestCallback)) Volatile.Write(ref _longestCallback, end - start);
        if (timed)
        {
            long slack = (long)(time->OutputBufferDacTime * Stopwatch.Frequency) - end;
            if (slack < Volatile.Read(ref _shortestSlack)) Volatile.Write(ref _shortestSlack, slack);
        }
        Interlocked.Increment(ref _callbacks);
    }

    private void ReadInput(float* input, Span<float> mono)
    {
        if (input == null)
        {
            mono.Clear();
            return;
        }
        int ch = _inChannels;
        if (ch == 1)
        {
            new ReadOnlySpan<float>(input, mono.Length).CopyTo(mono);
        }
        else if (_inChannel >= 0)
        {
            for (int f = 0; f < mono.Length; f++) mono[f] = input[f * ch + _inChannel];
        }
        else
        {
            for (int f = 0; f < mono.Length; f++)
            {
                float sum = 0;
                for (int c = 0; c < ch; c++) sum += input[f * ch + c];
                mono[f] = sum / ch;
            }
        }
    }

    private void WriteOutput(ReadOnlySpan<float> stereo, float* output, int frames)
    {
        if (output == null) return;
        int ch = _outChannels;
        for (int f = 0; f < frames; f++)
        {
            float l = Math.Clamp(stereo[2 * f], -1f, 1f), r = Math.Clamp(stereo[2 * f + 1], -1f, 1f);
            if (ch == 1)
            {
                output[f] = (l + r) * 0.5f;
            }
            else
            {
                output[f * ch] = l;
                output[f * ch + 1] = r;
            }
        }
    }

    private void MeasureLatencies(LooperEngine engine, Pa.CallbackTimeInfo* time)
    {
        double elapsed = Stopwatch.GetElapsedTime(_startTicks).TotalSeconds;
        double weight = elapsed < 2 ? 0.2 : 0.01; // converge fast during the first 2 s

        // Input: how long ago the first sample of this block was captured. Output: how long until the first sample
        // of this block is heard. PortAudio's stream figures stand in when a callback brings no timestamps.
        double lin = _streamInLatency, lout = _streamOutLatency;
        if (time != null && time->CurrentTime > 0)
        {
            double tin = time->CurrentTime - time->InputBufferAdcTime;
            double tout = time->OutputBufferDacTime - time->CurrentTime;
            if (tin is > 0 and < MaxLatencySeconds) lin = tin;
            if (tout is > 0 and < MaxLatencySeconds) lout = tout;
        }
        lin *= SampleRate;
        lout *= SampleRate;
        _emaIn = double.IsNaN(_emaIn) ? lin : _emaIn + (lin - _emaIn) * weight;
        _emaOut = double.IsNaN(_emaOut) ? lout : _emaOut + (lout - _emaOut) * weight;

        // Hand the measurements to the engine without disturbing a recording or audible playback.
        bool warmup = elapsed < 1.5;
        int targetIn = (int)Math.Round(_emaIn) + _extraInputFrames;
        int targetOut = (int)Math.Round(_emaOut);
        if (warmup || !engine.IsWritingAudio)
        {
            if (warmup || Math.Abs(targetIn - engine.InputLatencyFrames) >= 24) engine.InputLatencyFrames = Math.Max(0, targetIn);
        }
        if (warmup || engine.IsPlaybackSilent)
        {
            if (warmup || Math.Abs(targetOut - engine.OutputLatencyFrames) >= 24) engine.OutputLatencyFrames = Math.Max(0, targetOut);
        }
    }

    /// <summary>Applies a new calibration offset immediately (call while nothing records).</summary>
    public void ApplyExtraInputLatency(int frames)
    {
        _extraInputFrames = frames;
        if (_engine is not null && !double.IsNaN(_emaIn))
            _engine.InputLatencyFrames = Math.Max(0, (int)Math.Round(_emaIn) + frames);
    }

    private const int WatchPeriodMs = 250;

    /// <summary>On a timer: a stream whose callbacks stopped (device lost, the Mac asleep) is reported once as an
    /// error, as a lost device is on Windows; the looper then waits for the player to restart the audio.</summary>
    private void Watch()
    {
        if (!_running || _watch is not { } watch) return;
        if (!watch.Stalled(Interlocked.Read(ref _callbacks), Stopwatch.GetTimestamp())) return;
        StopWatch();
        if (Interlocked.Exchange(ref _failed, 1) == 0) Fail(L.T("audio.deviceLost"));
    }

    private void StopWatch() => Interlocked.Exchange(ref _watchTimer, null)?.Dispose();

    private void Fail(string message)
    {
        if (!_running) return;
        _running = false;
        Error?.Invoke(message);
    }

    public void Dispose()
    {
        Stop();
        if (_stream != IntPtr.Zero)
        {
            Pa.Pa_CloseStream(_stream);
            _stream = IntPtr.Zero;
        }
        if (_self.IsAllocated) _self.Free();
        if (_paInitialized)
        {
            _paInitialized = false;
            Pa.Pa_Terminate();
        }
    }
}
