using CodeLooper.Audio;
using CodeLooper.Midi;

namespace CodeLooper;

/// <summary>Windows: WASAPI audio (<see cref="WasapiDuplex"/>) and WinMM MIDI (<see cref="WindowsMidiPorts"/>).</summary>
public sealed class WindowsPlatform : IPlatform
{
    public IMidiPorts Midi { get; } = new WindowsMidiPorts();

    public IAudioDuplex OpenAudio(AudioOptions options) => new WasapiDuplex(options);

    public IReadOnlyList<AudioDeviceInfo> CaptureDevices() => AudioDevices.Capture();

    public IReadOnlyList<AudioDeviceInfo> RenderDevices() => AudioDevices.Render();

    public bool HasExclusiveMode => true;
}
