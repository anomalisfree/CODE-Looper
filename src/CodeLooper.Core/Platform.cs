using CodeLooper.Audio;
using CodeLooper.Midi;

namespace CodeLooper;

/// <summary>
/// The devices of the system the looper runs on, as the host needs them: the audio stream and the MIDI ports.
/// Windows: <c>WindowsPlatform</c> (WASAPI, WinMM); macOS: <c>MacPlatform</c> (CoreAudio through PortAudio, CoreMIDI).
/// </summary>
public interface IPlatform
{
    IMidiPorts Midi { get; }

    /// <summary>Opens the audio devices of <paramref name="options"/> for recording and playback; not started yet.</summary>
    IAudioDuplex OpenAudio(AudioOptions options);
}
