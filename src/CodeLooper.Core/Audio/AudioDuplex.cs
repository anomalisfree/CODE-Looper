using CodeLooper.Looper;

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

public sealed record AudioDeviceInfo(string Id, string Name, int Channels, int SampleRate, bool IsDefault)
{
    public override string ToString() => $"{Name} ({Channels} ch, {SampleRate} Hz){(IsDefault ? " *" : "")}";
}

/// <summary>
/// The audio driver of one system: records the amp's input and plays the looper through the amp. It calls
/// <see cref="LooperEngine.Process"/> from one audio thread, keeps the engine's input and output latencies up to date
/// from the system's timestamps (calibration adds <see cref="ExtraInputLatencyFrames"/>) and reports its errors
/// through <see cref="Error"/>. Windows: <c>WasapiDuplex</c>; macOS: <c>PortAudioDuplex</c>.
/// </summary>
public interface IAudioDuplex : IDisposable
{
    string CaptureName { get; }
    string RenderName { get; }
    int SampleRate { get; }
    bool IsRunning { get; }

    /// <summary>Converter / USB delay not visible in the timestamps (set by calibration).</summary>
    int ExtraInputLatencyFrames { get; set; }

    AudioStats Stats { get; }

    event Action<string>? Error;

    void Start(LooperEngine engine);
    void Stop();

    /// <summary>Applies a new calibration offset immediately (call while nothing records).</summary>
    void ApplyExtraInputLatency(int frames);
}
