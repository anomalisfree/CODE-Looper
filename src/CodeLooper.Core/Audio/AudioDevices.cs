using NAudio.CoreAudioApi;

namespace CodeLooper.Audio;

public sealed record AudioDeviceInfo(string Id, string Name, int Channels, int SampleRate, bool IsDefault)
{
    public override string ToString() => $"{Name} ({Channels} ch, {SampleRate} Hz){(IsDefault ? " *" : "")}";
}

public static class AudioDevices
{
    public static IReadOnlyList<AudioDeviceInfo> Capture() => List(DataFlow.Capture);
    public static IReadOnlyList<AudioDeviceInfo> Render() => List(DataFlow.Render);


    public static MMDevice GetMMDevice(string id)
    {
        using var en = new MMDeviceEnumerator();
        return en.GetDevice(id);
    }

    /// <summary>Picks the first device whose name contains <paramref name="hint"/>, or the system default.</summary>
    public static AudioDeviceInfo? Pick(IReadOnlyList<AudioDeviceInfo> devices, string? id, string hint)
    {
        if (!string.IsNullOrEmpty(id))
        {
            var byId = devices.FirstOrDefault(d => d.Id == id);
            if (byId is not null) return byId;
        }
        return devices.FirstOrDefault(d => d.Name.Contains(hint, StringComparison.OrdinalIgnoreCase))
            ?? devices.FirstOrDefault(d => d.IsDefault)
            ?? devices.FirstOrDefault();
    }

    private static IReadOnlyList<AudioDeviceInfo> List(DataFlow flow)
    {
        var result = new List<AudioDeviceInfo>();
        using var en = new MMDeviceEnumerator();
        string? defaultId = null;
        try
        {
            if (en.HasDefaultAudioEndpoint(flow, Role.Multimedia))
                defaultId = en.GetDefaultAudioEndpoint(flow, Role.Multimedia).ID;
        }
        catch { /* no default */ }

        foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            int ch = 0, sr = 0;
            try
            {
                var mf = d.AudioClient.MixFormat;
                ch = mf.Channels;
                sr = mf.SampleRate;
            }
            catch { /* device busy */ }
            result.Add(new AudioDeviceInfo(d.ID, d.FriendlyName, ch, sr, d.ID == defaultId));
        }
        return result;
    }
}
