using CodeLooper.Audio;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Looper;
using CodeLooper.Midi;

namespace CodeLooper.Desktop.Tests;

/// <summary>
/// Devices that are not there: an audio stream that calls the engine only when a test pumps it (with silence), no
/// MIDI ports.
/// </summary>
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

    private LooperEngine? _engine;

    public void Start(LooperEngine engine)
    {
        _engine = engine;
        IsRunning = true;
    }

    public void Stop() => IsRunning = false;

    private long _frames;

    /// <summary>
    /// <paramref name="blocks"/> blocks of 20 ms through the engine, as the audio thread would: the commands posted so
    /// far take effect. The input is silence, or <paramref name="input"/> of the frame's number since the start.
    /// </summary>
    public void Pump(int blocks = 1, Func<long, float>? input = null)
    {
        if (_engine is null || !IsRunning) return;
        var samples = new float[960];
        var output = new float[960 * 2];
        for (int i = 0; i < blocks; i++)
        {
            for (int f = 0; f < samples.Length; f++) samples[f] = input?.Invoke(_frames + f) ?? 0f;
            _frames += samples.Length;
            _engine.Process(samples, output);
        }
    }
    public void ApplyExtraInputLatency(int frames) => ExtraInputLatencyFrames = frames;

    /// <summary>As the real drivers do on a lost device: stop, then report.</summary>
    public void Fail(string message)
    {
        IsRunning = false;
        Error?.Invoke(message);
    }

    public void Dispose() => IsRunning = false;
}

/// <summary>Dialogs answered by the test: what was asked is kept; nothing opens.</summary>
internal sealed class FakeDialogs : IDialogs
{
    public List<string> Messages { get; } = [];
    public List<string> Questions { get; } = [];
    public List<string> Files { get; } = [];
    public List<string> Folders { get; } = [];

    /// <summary>The answer to every question.</summary>
    public bool Answer { get; set; }

    /// <summary>The file "chosen" in a save or open dialog; null as Cancel.</summary>
    public string? File { get; set; }

    public Task Message(string text, bool error = false)
    {
        Messages.Add(text);
        return Task.CompletedTask;
    }

    public Task<bool> Ask(string question)
    {
        Questions.Add(question);
        return Task.FromResult(Answer);
    }

    public Task<string?> SaveFile(string title, string folder, string fileName, FileKind kind)
    {
        Files.Add(title);
        return Task.FromResult(File);
    }

    public Task<string?> OpenFile(string title, string folder, FileKind kind)
    {
        Files.Add(title);
        return Task.FromResult(File);
    }

    public void ShowFolder(string folder) => Folders.Add(folder);
}
