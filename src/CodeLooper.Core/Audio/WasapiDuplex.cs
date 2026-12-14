using System.Runtime.InteropServices;
using CodeLooper.Localization;
using CodeLooper.Looper;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CodeLooper.Audio;

public sealed class AudioOptions
{
    public string? CaptureDeviceId { get; set; }
    public string? RenderDeviceId { get; set; }

    /// <summary>Exclusive mode: lowest latency, the device is reserved for the looper.</summary>
    public bool Exclusive { get; set; }

    /// <summary>Shared mode: buffer length. Exclusive mode: device period.</summary>
    public int BufferMs { get; set; } = 20;

    /// <summary>Input channel to record (-1 = mix of all channels).</summary>
    public int InputChannel { get; set; } = -1;
}

public sealed record AudioStats(
    int SampleRate,
    string CaptureFormat,
    string RenderFormat,
    int BufferFrames,
    double InputLatencyMs,
    double OutputLatencyMs,
    double CpuLoad,
    long Underruns,
    long Overruns,
    long Drops,
    bool Exclusive);

/// <summary>
/// Event-driven WASAPI duplex driver: one capture thread feeding a lock-free ring, one render thread
/// running the looper. Input and output latencies are measured continuously from the hardware
/// timestamps (capture QPC position and render audio clock) and handed to the engine, so recordings
/// line up with playback without manual tuning; calibration only removes the converter delay.
/// </summary>
public sealed class WasapiDuplex : IDisposable
{
    private const int AudclntEBufferSizeNotAligned = unchecked((int)0x88890019);

    private readonly AudioOptions _options;
    private readonly MMDevice _captureDevice;
    private readonly MMDevice _renderDevice;
    private AudioClient? _capClient;
    private AudioClient? _renClient;
    private WaveFormat? _capFormat;
    private WaveFormat? _renFormat;
    private InputConverter? _converter;
    private OutputWriter? _writer;
    private SpscRing? _ring;
    private readonly EventWaitHandle _capEvent = new(false, EventResetMode.AutoReset);
    private readonly EventWaitHandle _renEvent = new(false, EventResetMode.AutoReset);
    private Thread? _capThread;
    private Thread? _renThread;
    private volatile bool _running;
    private LooperEngine? _engine;
    private int _renBufferFrames;
    private int _capPacketFrames;

    // capture timestamp (seqlock): index of the first frame of the newest packet and its QPC time
    private int _tsSeq;
    private long _tsIndex;
    private long _tsQpc;

    private double _emaIn = double.NaN;
    private double _emaOut = double.NaN;
    private double _cpu;
    private long _underruns, _overruns, _drops;
    private long _renderedFrames;
    private long _startQpc;
    private ulong _clockFreq;
    private volatile int _extraInputFrames;

    public WasapiDuplex(AudioOptions options)
    {
        _options = options;
        var captures = AudioDevices.Capture();
        var renders = AudioDevices.Render();
        var cap = AudioDevices.Pick(captures, options.CaptureDeviceId, "CODE")
                  ?? throw new InvalidOperationException(L.T("audio.noCapture"));
        var ren = AudioDevices.Pick(renders, options.RenderDeviceId, "CODE")
                  ?? throw new InvalidOperationException(L.T("audio.noRender"));
        CaptureName = cap.Name;
        RenderName = ren.Name;
        _captureDevice = AudioDevices.GetMMDevice(cap.Id);
        _renderDevice = AudioDevices.GetMMDevice(ren.Id);
        Initialize();
    }

    public string CaptureName { get; }
    public string RenderName { get; }
    public int SampleRate { get; private set; }
    public bool IsRunning => _running;

    /// <summary>Converter / USB delay not visible in the timestamps (set by calibration).</summary>
    public int ExtraInputLatencyFrames { get => _extraInputFrames; set => _extraInputFrames = value; }

    public event Action<string>? Error;

    public AudioStats Stats => new(
        SampleRate,
        Describe(_capFormat),
        Describe(_renFormat),
        _renBufferFrames,
        double.IsNaN(_emaIn) ? 0 : _emaIn * 1000.0 / SampleRate,
        double.IsNaN(_emaOut) ? 0 : _emaOut * 1000.0 / SampleRate,
        _cpu,
        Interlocked.Read(ref _underruns),
        Interlocked.Read(ref _overruns),
        Interlocked.Read(ref _drops),
        _options.Exclusive);

    // ------------------------------------------------------------------ setup

    private void Initialize()
    {
        var shareMode = _options.Exclusive ? AudioClientShareMode.Exclusive : AudioClientShareMode.Shared;
        var capMix = _captureDevice.AudioClient.MixFormat;
        var renMix = _renderDevice.AudioClient.MixFormat;

        if (!_options.Exclusive)
        {
            if (capMix.SampleRate != renMix.SampleRate)
                throw new InvalidOperationException(
                    L.F("audio.rateMismatch", capMix.SampleRate, renMix.SampleRate));
            SampleRate = renMix.SampleRate;
            _capFormat = capMix;
            _renFormat = renMix;
        }
        else
        {
            int[] rates = [renMix.SampleRate, 48000, 44100, 96000];
            foreach (int rate in rates.Distinct())
            {
                var cf = FindExclusiveFormat(_captureDevice, rate, capMix.Channels);
                var rf = FindExclusiveFormat(_renderDevice, rate, renMix.Channels);
                if (cf is null || rf is null) continue;
                SampleRate = rate;
                _capFormat = cf;
                _renFormat = rf;
                break;
            }
            if (_capFormat is null || _renFormat is null)
                throw new InvalidOperationException(L.T("audio.noCommonFormat"));
        }

        long requested = Math.Max(1, _options.BufferMs) * 10_000L;
        _renClient = Open(_renderDevice, shareMode, requested, _renFormat!, _renEvent);
        _capClient = Open(_captureDevice, shareMode, _options.Exclusive ? requested : Math.Max(requested, 100_000), _capFormat!, _capEvent);
        _renBufferFrames = _renClient.BufferSize;
        _capPacketFrames = _capClient.BufferSize;
        _converter = new InputConverter(_capFormat!, _options.InputChannel);
        _writer = new OutputWriter(_renFormat!);
        _ring = new SpscRing(Math.Max(SampleRate, _capPacketFrames * 8));
        try { _clockFreq = _renClient.AudioClockClient.Frequency; } catch { _clockFreq = 0; }
    }

    private static WaveFormat? FindExclusiveFormat(MMDevice device, int rate, int channels)
    {
        var client = device.AudioClient;
        try
        {
            foreach (int ch in new[] { channels, 2, 1 }.Distinct())
            {
                WaveFormat[] candidates =
                [
                    new WaveFormatExtensible(rate, 32, ch),
                    new WaveFormatExtensible(rate, 24, ch),
                    new WaveFormatExtensible(rate, 16, ch),
                    new WaveFormat(rate, 16, ch),
                ];
                foreach (var f in candidates)
                    if (client.IsFormatSupported(AudioClientShareMode.Exclusive, f)) return f;
            }
        }
        catch { /* not supported */ }
        finally { client.Dispose(); }
        return null;
    }

    private static AudioClient Open(MMDevice device, AudioClientShareMode mode, long duration, WaveFormat format, EventWaitHandle evt)
    {
        var client = device.AudioClient;
        try
        {
            if (mode == AudioClientShareMode.Exclusive)
            {
                duration = Math.Max(duration, client.MinimumDevicePeriod);
                client.Initialize(mode, AudioClientStreamFlags.EventCallback, duration, duration, format, Guid.Empty);
            }
            else
            {
                client.Initialize(mode, AudioClientStreamFlags.EventCallback, duration, 0, format, Guid.Empty);
            }
        }
        catch (COMException ex) when (ex.HResult == AudclntEBufferSizeNotAligned)
        {
            int frames = client.BufferSize;
            client.Dispose();
            duration = (long)(10_000_000.0 * frames / format.SampleRate + 0.5);
            client = device.AudioClient;
            client.Initialize(mode, AudioClientStreamFlags.EventCallback, duration, duration, format, Guid.Empty);
        }
        client.SetEventHandle(evt.SafeWaitHandle.DangerousGetHandle());
        return client;
    }

    // ------------------------------------------------------------------ run

    public void Start(LooperEngine engine)
    {
        if (_running) return;
        if (engine.SampleRate != SampleRate)
            throw new InvalidOperationException($"Engine runs at {engine.SampleRate} Hz, device at {SampleRate} Hz.");
        _engine = engine;
        _running = true;
        _startQpc = Qpc.Now100ns();
        _capThread = new Thread(CaptureLoop) { IsBackground = true, Name = "WASAPI capture", Priority = ThreadPriority.Highest };
        _renThread = new Thread(RenderLoop) { IsBackground = true, Name = "WASAPI render", Priority = ThreadPriority.Highest };
        _capThread.Start();
        _renThread.Start();
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        _capEvent.Set();
        _renEvent.Set();
        _capThread?.Join(1000);
        _renThread?.Join(1000);
        try { _capClient?.Stop(); } catch { }
        try { _renClient?.Stop(); } catch { }
    }

    private unsafe void CaptureLoop()
    {
        using var mmcss = new MmcssScope();
        var client = _capClient!;
        var capture = client.AudioCaptureClient;
        var mono = new float[Math.Max(_capPacketFrames, 4096) * 2];
        int frameBytes = _capFormat!.BlockAlign;
        try
        {
            client.Start();
            while (_running)
            {
                if (!_capEvent.WaitOne(200) || !_running) continue;
                int packet = capture.GetNextPacketSize();
                while (packet > 0 && _running)
                {
                    IntPtr ptr = capture.GetBuffer(out int frames, out var flags, out _, out long qpc);
                    if (frames > mono.Length) mono = new float[frames * 2];
                    if ((flags & AudioClientBufferFlags.Silent) != 0 || ptr == IntPtr.Zero)
                        Array.Clear(mono, 0, frames);
                    else
                        _converter!.Convert(new ReadOnlySpan<byte>((void*)ptr, frames * frameBytes), mono);
                    capture.ReleaseBuffer(frames);

                    long index = _ring!.WrittenTotal;
                    int written = _ring.Write(mono.AsSpan(0, frames));
                    if (written < frames) Interlocked.Increment(ref _overruns);
                    if ((flags & AudioClientBufferFlags.DataDiscontinuity) != 0 && index > 0) Interlocked.Increment(ref _overruns);

                    // publish the timestamp of this packet's first frame
                    Interlocked.Increment(ref _tsSeq);
                    _tsIndex = index;
                    _tsQpc = qpc != 0 ? qpc : Qpc.Now100ns() - (long)(frames * 10_000_000.0 / SampleRate);
                    Interlocked.Increment(ref _tsSeq);

                    packet = capture.GetNextPacketSize();
                }
            }
        }
        catch (Exception ex)
        {
            Fail(L.F("audio.captureError", ex.Message));
        }
    }

    private void RenderLoop()
    {
        using var mmcss = new MmcssScope();
        var client = _renClient!;
        var render = client.AudioRenderClient;
        int maxFrames = _renBufferFrames;
        var input = new float[maxFrames];
        var output = new float[maxFrames * 2];
        bool shared = !_options.Exclusive;
        var sw = new System.Diagnostics.Stopwatch();
        try
        {
            // prefill with silence so the device starts with a full buffer
            render.GetBuffer(maxFrames);
            render.ReleaseBuffer(maxFrames, AudioClientBufferFlags.Silent);
            _renderedFrames = maxFrames;
            client.Start();

            while (_running)
            {
                if (!_renEvent.WaitOne(200) || !_running) continue;
                int padding = shared ? client.CurrentPadding : 0;
                int frames = maxFrames - padding;
                if (frames <= 0) continue;

                sw.Restart();
                long now = Qpc.Now100ns();
                MeasureLatencies(now, padding);
                FillInput(input.AsSpan(0, frames));
                var outSpan = output.AsSpan(0, frames * 2);
                _engine!.Process(input.AsSpan(0, frames), outSpan);

                IntPtr ptr = render.GetBuffer(frames);
                _writer!.Write(outSpan, ptr, frames);
                render.ReleaseBuffer(frames, AudioClientBufferFlags.None);
                _renderedFrames += frames;

                double load = sw.Elapsed.TotalSeconds / (frames / (double)SampleRate);
                _cpu = _cpu * 0.95 + load * 0.05;
            }
        }
        catch (Exception ex)
        {
            Fail(L.F("audio.renderError", ex.Message));
        }
    }

    private void FillInput(Span<float> dest)
    {
        var ring = _ring!;
        int frames = dest.Length;
        int available = ring.Count;

        // Keep the ring short: at most one capture packet of slack beyond what this block needs.
        int maxSlack = frames + _capPacketFrames * 2;
        if (available > maxSlack)
        {
            int drop = available - (frames + _capPacketFrames);
            Interlocked.Add(ref _drops, ring.Skip(drop));
        }

        int got = ring.Read(dest);
        if (got < frames)
        {
            dest[got..].Clear();
            if (Volatile.Read(ref _tsSeq) != 0) Interlocked.Increment(ref _underruns);
        }
    }

    private void MeasureLatencies(long now, int padding)
    {
        var engine = _engine!;
        double weight = now - _startQpc < 20_000_000 ? 0.2 : 0.01; // converge fast during the first 2 s

        // Input: age of the oldest unread sample, from the capture timestamps.
        long readIndex = _ring!.ReadTotal;
        int s1, s2;
        long idx, qpc;
        do
        {
            s1 = Volatile.Read(ref _tsSeq);
            idx = _tsIndex;
            qpc = _tsQpc;
            s2 = Volatile.Read(ref _tsSeq);
        } while (s1 != s2 || (s1 & 1) != 0);

        if (s1 != 0)
        {
            double captureTime = qpc + (readIndex - idx) * 10_000_000.0 / SampleRate;
            double lin = (now - captureTime) * SampleRate / 10_000_000.0;
            if (lin is > 0 and < 48000 * 2)
                _emaIn = double.IsNaN(_emaIn) ? lin : _emaIn + (lin - _emaIn) * weight;
        }

        // Output: frames queued ahead of the block we are about to write.
        double lout = padding;
        if (_clockFreq > 0)
        {
            try
            {
                if (_renClient!.AudioClockClient.GetPosition(out ulong pos, out ulong posQpc))
                {
                    double played = pos * (double)SampleRate / _clockFreq + ((long)now - (long)posQpc) * SampleRate / 10_000_000.0;
                    double queued = _renderedFrames - played;
                    if (queued > 0 && queued < SampleRate) lout = queued;
                }
            }
            catch { _clockFreq = 0; }
        }
        _emaOut = double.IsNaN(_emaOut) ? lout : _emaOut + (lout - _emaOut) * weight;

        // Hand the measurements to the engine without disturbing a recording or audible playback.
        bool warmup = now - _startQpc < 15_000_000;
        int targetIn = (int)Math.Round(double.IsNaN(_emaIn) ? 0 : _emaIn) + _extraInputFrames;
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

    private void Fail(string message)
    {
        if (!_running) return;
        _running = false;
        Error?.Invoke(message);
    }

    private static string Describe(WaveFormat? f)
    {
        if (f is null) return "-";
        bool isFloat = f.Encoding == WaveFormatEncoding.IeeeFloat
                       || (f is WaveFormatExtensible e && e.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        return L.F("audio.format", f.SampleRate, f.BitsPerSample, isFloat ? " float" : "", f.Channels);
    }

    public void Dispose()
    {
        Stop();
        _capClient?.Dispose();
        _renClient?.Dispose();
        _capEvent.Dispose();
        _renEvent.Dispose();
    }
}
