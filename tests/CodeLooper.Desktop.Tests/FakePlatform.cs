using CodeLooper.Audio;
using CodeLooper.Looper;
using CodeLooper.Midi;

namespace CodeLooper.Desktop.Tests;

/// <summary>Devices that are not there: an audio stream that never calls the engine, no MIDI ports.</summary>
internal sealed class FakePlatform : IPlatform
{
    public IMidiPorts Midi { get; } = new NoMidi();

    public FakeAudio? Audio { get; private set; }

    public IAudioDuplex OpenAudio(AudioOptions options) => Audio = new FakeAudio();

    private sealed class NoMidi : IMidiPorts
    {
        public IReadOnlyList<string> Inputs() => [];
        public IReadOnlyList<string> Outputs() => [];
        public IMidiInput OpenInput(int index) => throw new ArgumentOutOfRangeException(nameof(index));
        public IMidiOutput OpenOutput(int index) => throw new ArgumentOutOfRangeException(nameof(index));
    }
}

internal sealed class FakeAudio : IAudioDuplex
{
    public string CaptureName => "Test input";
    public string RenderName => "Test output";
    public int SampleRate => 48000;
    public bool IsRunning { get; private set; }
    public int ExtraInputLatencyFrames { get; set; }
    public long Underruns { get; set; }

    public AudioStats Stats => new(SampleRate, "48000 Hz, 32-bit float, 1 ch", "48000 Hz, 32-bit float, 2 ch", 960,
                                   20, 40, 0.01, Underruns, 0, 0, false);

    public event Action<string>? Error;

    public void Start(LooperEngine engine) => IsRunning = true;
    public void Stop() => IsRunning = false;
    public void ApplyExtraInputLatency(int frames) => ExtraInputLatencyFrames = frames;
    public void Fail(string message) => Error?.Invoke(message);
    public void Dispose() => IsRunning = false;
}
