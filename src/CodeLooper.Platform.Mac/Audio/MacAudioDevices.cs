using System.Text.RegularExpressions;
using CodeLooper.Audio;
using CodeLooper.Mac.PortAudio;

namespace CodeLooper.Mac.Audio;

/// <summary>A CoreAudio device as PortAudio lists it (<see cref="Index"/> is PortAudio's device number).</summary>
public sealed record MacAudioDevice(int Index, string Name, int Inputs, int Outputs, int SampleRate, bool IsDefaultInput, bool IsDefaultOutput);

/// <summary>
/// The Mac's audio devices. PortAudio gives no stable device ids, so a device's id is its name
/// (<see cref="AudioOptions.CaptureDeviceId"/>, <see cref="AudioOptions.RenderDeviceId"/>).
/// </summary>
public static partial class MacAudioDevices
{
    [GeneratedRegex(@"\bCODE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CodeName();

    public static IReadOnlyList<AudioDeviceInfo> Capture() => WithPortAudio(() =>
        List().Where(d => d.Inputs > 0).Select(d => new AudioDeviceInfo(d.Name, d.Name, d.Inputs, d.SampleRate, d.IsDefaultInput)).ToList());

    public static IReadOnlyList<AudioDeviceInfo> Render() => WithPortAudio(() =>
        List().Where(d => d.Outputs > 0).Select(d => new AudioDeviceInfo(d.Name, d.Name, d.Outputs, d.SampleRate, d.IsDefaultOutput)).ToList());

    /// <summary>
    /// Chooses the recording and playback devices: the ones named, else the CODE, else the system defaults.
    /// The CODE's USB audio has both an input and an output; its Bluetooth audio (when the amp is paired with the
    /// Mac: "CODE" and a serial number) is output only, matches the name too and may come first. So the CODE with
    /// both is preferred, and playback stays on the recording device when it has outputs: one device, one clock, the
    /// lowest latency. (Recording through USB and playing through Bluetooth measured 358 / 132 ms on a Mac.)
    /// </summary>
    public static (MacAudioDevice? Capture, MacAudioDevice? Render) Choose(IReadOnlyList<MacAudioDevice> devices, string? captureId, string? renderId)
    {
        var capture = Named(captureId, d => d.Inputs > 0)
                      ?? devices.FirstOrDefault(d => IsCode(d) && d.Inputs > 0 && d.Outputs > 0)
                      ?? devices.FirstOrDefault(d => IsCode(d) && d.Inputs > 0)
                      ?? devices.FirstOrDefault(d => d.IsDefaultInput && d.Inputs > 0)
                      ?? devices.FirstOrDefault(d => d.Inputs > 0);
        var render = Named(renderId, d => d.Outputs > 0)
                     ?? (capture is { Outputs: > 0 } ? capture : null)
                     ?? devices.FirstOrDefault(d => IsCode(d) && d.Outputs > 0)
                     ?? devices.FirstOrDefault(d => d.IsDefaultOutput && d.Outputs > 0)
                     ?? devices.FirstOrDefault(d => d.Outputs > 0);
        return (capture, render);

        MacAudioDevice? Named(string? id, Func<MacAudioDevice, bool> usable) =>
            string.IsNullOrEmpty(id) ? null : devices.FirstOrDefault(d => d.Name == id && usable(d));
    }

    public static bool IsCode(MacAudioDevice device) => CodeName().IsMatch(device.Name);

    /// <summary>The devices PortAudio sees; PortAudio must be initialized.</summary>
    internal static unsafe List<MacAudioDevice> List()
    {
        int defaultIn = Pa.Pa_GetDefaultInputDevice(), defaultOut = Pa.Pa_GetDefaultOutputDevice();
        var list = new List<MacAudioDevice>();
        int count = Pa.Pa_GetDeviceCount();
        for (int i = 0; i < count; i++)
        {
            var d = Pa.Pa_GetDeviceInfo(i);
            if (d == null) continue;
            list.Add(new MacAudioDevice(i, Pa.Text(d->Name), d->MaxInputChannels, d->MaxOutputChannels,
                                        (int)Math.Round(d->DefaultSampleRate), i == defaultIn, i == defaultOut));
        }
        return list;
    }

    private static T WithPortAudio<T>(Func<T> read)
    {
        Pa.Check(Pa.Pa_Initialize(), "PortAudio");
        try { return read(); }
        finally { Pa.Pa_Terminate(); }
    }
}
