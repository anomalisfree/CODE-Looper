using CodeLooper.Audio;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Looper;
using CodeLooper.Midi;

namespace CodeLooper.Desktop.Tests;

/// <summary>
/// Devices that are not there: an audio stream that calls the engine only when a test pumps it, two made-up devices
/// each way, no MIDI ports (or a CODE in memory: <see cref="FakeCode"/>).
/// </summary>
internal sealed class FakePlatform : IPlatform
{
    public IMidiPorts Midi { get; set; } = new NoMidi();

    public FakeAudio? Audio { get; private set; }

    /// <summary>The options of the last stream opened.</summary>
    public AudioOptions? Options { get; private set; }

    /// <summary>How many streams were opened.</summary>
    public int Opened { get; private set; }

    public List<AudioDeviceInfo> Captures { get; } =
        [new("in-1", "Test input", 1, 48000, true), new("in-2", "Interface", 4, 48000, false)];

    public List<AudioDeviceInfo> Renders { get; } =
        [new("out-1", "Test output", 2, 48000, true), new("out-2", "Interface", 4, 48000, false)];

    public bool HasExclusiveMode { get; set; }

    public IAudioDuplex OpenAudio(AudioOptions options)
    {
        Options = options;
        Opened++;
        return Audio = new FakeAudio();
    }

    public IReadOnlyList<AudioDeviceInfo> CaptureDevices() => Captures;

    public IReadOnlyList<AudioDeviceInfo> RenderDevices() => Renders;

    /// <summary>How many times the screen is held now (0 or 1 as the looper should keep it).</summary>
    public int ScreenHeld { get; private set; }

    /// <summary>The reasons given, one for every time the screen was taken.</summary>
    public List<string> ScreenReasons { get; } = [];

    /// <summary>False: the system offers no way to keep the screen on.</summary>
    public bool OffersScreen { get; set; } = true;

    public IDisposable? KeepScreenOn(string reason)
    {
        if (!OffersScreen) return null;
        ScreenReasons.Add(reason);
        ScreenHeld++;
        return new Release(() => ScreenHeld--);
    }

    /// <summary>What the looper asked to be told before a sleep; a test calls it as the system would.</summary>
    public Action? WillSleep { get; private set; }

    /// <summary>False: the system does not say before it sleeps (Windows, as the looper uses it).</summary>
    public bool SaysBeforeSleep { get; set; } = true;

    public IDisposable? OnWillSleep(Action willSleep)
    {
        if (!SaysBeforeSleep) return null;
        WillSleep = willSleep;
        return new Release(() => WillSleep = null);
    }

    /// <summary>The computer's time asleep: a test moves it on to make it look as if the computer slept.</summary>
    public TimeSpan? Asleep { get; set; } = TimeSpan.Zero;

    public TimeSpan? TimeAsleep() => Asleep;

    private sealed class Release(Action release) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            release();
        }
    }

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
        engine.InputLatencyFrames = ExtraInputLatencyFrames;
        IsRunning = true;
    }

    /// <summary>
    /// The output comes back into the input this many frames later (at least a block), as through the amp and a
    /// microphone; 0 for none.
    /// </summary>
    public int LoopbackFrames { get; set; }

    private readonly float[] _played = new float[1 << 20];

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
        int mask = _played.Length - 1;
        for (int i = 0; i < blocks; i++)
        {
            for (int f = 0; f < samples.Length; f++)
            {
                long frame = _frames + f;
                samples[f] = (input?.Invoke(frame) ?? 0f) + (LoopbackFrames > 0 && frame >= LoopbackFrames ? _played[(frame - LoopbackFrames) & mask] : 0f);
            }
            _engine.Process(samples, output);
            for (int f = 0; f < samples.Length; f++) _played[(_frames + f) & mask] = (output[2 * f] + output[2 * f + 1]) / 2;
            _frames += samples.Length;
        }
    }

    /// <summary>As the real drivers: the calibration's correction is added to the input latency at once.</summary>
    public void ApplyExtraInputLatency(int frames)
    {
        ExtraInputLatencyFrames = frames;
        if (_engine is not null) _engine.InputLatencyFrames = frames;
    }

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
