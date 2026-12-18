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

    /// <summary>The devices that can record, for the settings (<see cref="AudioOptions.CaptureDeviceId"/> is an <see cref="AudioDeviceInfo.Id"/>).</summary>
    IReadOnlyList<AudioDeviceInfo> CaptureDevices();

    /// <summary>The devices that can play, for the settings.</summary>
    IReadOnlyList<AudioDeviceInfo> RenderDevices();

    /// <summary>The audio has an exclusive mode (<see cref="AudioOptions.Exclusive"/>): WASAPI has, CoreAudio has not.</summary>
    bool HasExclusiveMode { get; }

    /// <summary>
    /// Keeps the screen on, and so the computer awake, until the returned handle is disposed; the player can still
    /// put the computer to sleep or close the lid. Null where the system offers no way. Windows ties it to the
    /// calling thread: take and release it on the UI thread.
    /// </summary>
    IDisposable? KeepScreenOn(string reason) => null;

    /// <summary>
    /// Calls <paramref name="willSleep"/>, on a thread of its own, when the computer is about to sleep; the sleep
    /// waits until it returns, so it must be short. Disposing the handle stops it. Null where the system does not tell
    /// (the looper then notices the sleep only after it: <see cref="TimeAsleep"/>).
    /// </summary>
    IDisposable? OnWillSleep(Action willSleep) => null;

    /// <summary>
    /// How long the computer has slept since it started, from two clocks of the system, one that counts the sleep
    /// and one that does not: it only grows, and setting the clock does not move it. Null where unknown.
    /// </summary>
    TimeSpan? TimeAsleep() => null;
}
