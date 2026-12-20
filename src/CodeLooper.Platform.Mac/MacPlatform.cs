using CodeLooper.Audio;
using CodeLooper.Mac.Audio;
using CodeLooper.Mac.Midi;
using CodeLooper.Midi;

namespace CodeLooper.Mac;

/// <summary>macOS: CoreAudio through PortAudio (<see cref="PortAudioDuplex"/>) and CoreMIDI (<see cref="MacMidiPorts"/>).</summary>
public sealed class MacPlatform : IPlatform
{
    public IMidiPorts Midi { get; } = new MacMidiPorts();

    public IAudioDuplex OpenAudio(AudioOptions options) => new PortAudioDuplex(options);

    public IReadOnlyList<AudioDeviceInfo> CaptureDevices() => MacAudioDevices.Capture();

    public IReadOnlyList<AudioDeviceInfo> RenderDevices() => MacAudioDevices.Render();

    public bool HasExclusiveMode => false;

    public IDisposable? KeepScreenOn(string reason) => MacPower.KeepScreenOn(reason);

    public IDisposable? OnWillSleep(Action willSleep) => MacSleepNotice.Start(willSleep);

    public TimeSpan? TimeAsleep() => MacPower.TimeAsleep();
}
