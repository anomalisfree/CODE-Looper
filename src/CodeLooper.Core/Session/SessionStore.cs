using System.Text.Json;
using System.Text.Json.Serialization;
using CodeLooper.Localization;
using CodeLooper.Looper;
using NAudio.Wave;

namespace CodeLooper.Session;

public sealed class SessionTrackInfo
{
    public int Index { get; set; }
    public string? File { get; set; }
    public int Length { get; set; }
    public float Volume { get; set; } = 1f;
    public float Pan { get; set; }
    public float Feedback { get; set; } = 1f;
    public bool Reverse { get; set; }
    public bool Sync { get; set; } = true;
    public bool Mute { get; set; }
    public int? CodePreset { get; set; }
    public string? CodePresetName { get; set; }
}

public sealed class SessionInfo
{
    public int Version { get; set; } = 1;
    public int SampleRate { get; set; }
    public long CycleLength { get; set; }
    public double BeatsPerCycle { get; set; }
    public double Bpm { get; set; }
    public DateTime Saved { get; set; }
    public List<SessionTrackInfo> Tracks { get; set; } = new();
}

/// <summary>Saves loops as 32-bit float WAV files plus a session.json, and exports mixdowns.</summary>
public static class SessionStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CODE Looper", "Sessions");

    public static string NewSessionFolder()
    {
        string name = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
        return Path.Combine(DefaultRoot, name);
    }

    /// <summary>Saves all non-empty tracks. Stop overdubbing first for a consistent snapshot.</summary>
    public static SessionInfo Save(string folder, LooperEngine engine, IReadOnlyList<int?> presets, IReadOnlyList<string?> presetNames)
    {
        Directory.CreateDirectory(folder);
        long cycle = engine.CycleLength;
        long cycleAnchor = engine.CycleAnchor;
        var info = new SessionInfo
        {
            SampleRate = engine.SampleRate,
            CycleLength = cycle,
            BeatsPerCycle = engine.BeatsPerCycle,
            Bpm = engine.Bpm,
            Saved = DateTime.Now,
        };

        foreach (var tr in engine.Tracks)
        {
            if (tr.IsEmpty || tr.Length <= 0) continue;
            var samples = tr.CopySamples();
            int len = samples.Length;
            // Rotate synced loops so that sample 0 sits on the start of a master cycle.
            if (tr.Sync && cycle > 0)
            {
                long off = LooperMath.Mod(tr.LoopAnchor - cycleAnchor, len);
                if (off != 0)
                {
                    var rotated = new float[len];
                    for (int i = 0; i < len; i++) rotated[i] = samples[LooperMath.Mod(i - off, len)];
                    samples = rotated;
                }
            }

            string file = $"track{tr.Index + 1}.wav";
            using (var w = new WaveFileWriter(Path.Combine(folder, file), WaveFormat.CreateIeeeFloatWaveFormat(engine.SampleRate, 1)))
                w.WriteSamples(samples, 0, len);

            int? preset = tr.Index < presets.Count ? presets[tr.Index] : null;
            info.Tracks.Add(new SessionTrackInfo
            {
                Index = tr.Index,
                File = file,
                Length = len,
                Volume = tr.Volume,
                Pan = tr.Pan,
                Feedback = tr.Feedback,
                Reverse = tr.Reverse,
                Sync = tr.Sync,
                Mute = tr.Mute,
                CodePreset = preset,
                CodePresetName = preset is int p && p >= 0 && p < presetNames.Count ? presetNames[p] : null,
            });
        }

        File.WriteAllText(Path.Combine(folder, "session.json"), JsonSerializer.Serialize(info, Json));
        return info;
    }

    /// <summary>Loads a session into the engine (replaces all loops).</summary>
    public static SessionInfo Load(string folder, LooperEngine engine)
    {
        var info = ReadInfo(folder);
        if (info.SampleRate != engine.SampleRate)
            throw new InvalidDataException(L.F("session.rateMismatch", info.SampleRate, engine.SampleRate));

        var loads = new List<(int index, TrackLoad load)>();
        foreach (var t in info.Tracks)
        {
            if (t.File is null || t.Index < 0 || t.Index >= engine.Tracks.Count) continue;
            var data = ReadMono(Path.Combine(folder, t.File), engine.SampleRate);
            int len = Math.Min(t.Length > 0 ? t.Length : data.Length, data.Length);
            if (len <= 0) continue;
            var buffer = new float[Math.Max(engine.CapacityFrames, len)];
            Array.Copy(data, buffer, len);
            loads.Add((t.Index, new TrackLoad(buffer, len, t.Sync, t.Volume, t.Pan, t.Reverse)));
        }

        engine.Post(CommandType.StopAll);
        engine.Post(CommandType.ClearAll);
        if (info.CycleLength > 0)
            engine.Post(CommandType.SetCycle, -1, new CycleSetup(info.CycleLength, info.BeatsPerCycle));
        foreach (var (index, load) in loads)
            engine.Post(CommandType.LoadTrack, index, load);
        foreach (var t in info.Tracks)
        {
            if (t.Index < 0 || t.Index >= engine.Tracks.Count) continue;
            engine.Tracks[t.Index].Mute = t.Mute;
            engine.Tracks[t.Index].Feedback = t.Feedback;
        }
        return info;
    }

    /// <summary>Reads a saved session's description (no audio).</summary>
    public static SessionInfo ReadInfo(string folder) =>
        JsonSerializer.Deserialize<SessionInfo>(File.ReadAllText(Path.Combine(folder, "session.json")), Json)
        ?? throw new InvalidDataException(L.T("session.empty"));

    /// <summary>Renders the current loops (as they would play) to a stereo float WAV.</summary>
    public static double ExportMix(string path, LooperEngine engine, double maxSeconds = 600)
    {
        var tracks = engine.Tracks.Where(t => !t.IsEmpty && t.Length > 0 && !t.Mute).ToList();
        if (tracks.Count == 0) throw new InvalidOperationException(L.T("msg.noTracks"));
        bool anySolo = tracks.Any(t => t.Solo);
        if (anySolo) tracks = tracks.Where(t => t.Solo).ToList();

        long total = 1;
        foreach (var t in tracks) total = Lcm(total, t.Length);
        long max = (long)(maxSeconds * engine.SampleRate);
        if (total > max) total = tracks.Max(t => (long)t.Length);

        long start = engine.CycleLength > 0 ? engine.CycleAnchor : tracks[0].LoopAnchor;
        var snapshots = tracks.Select(t => (t, data: t.CopySamples())).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var w = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(engine.SampleRate, 2));
        var block = new float[8192];
        for (long k = 0; k < total; k += block.Length / 2)
        {
            int frames = (int)Math.Min(block.Length / 2, total - k);
            Array.Clear(block);
            foreach (var (t, data) in snapshots)
            {
                int len = data.Length;
                float pan = t.Pan, vol = t.Volume;
                float gl = (pan <= 0 ? 1f : 1f - pan) * vol, gr = (pan >= 0 ? 1f : 1f + pan) * vol;
                for (int i = 0; i < frames; i++)
                {
                    int pos = (int)LooperMath.Mod(start + k + i - t.LoopAnchor, len);
                    float s = data[t.Reverse ? len - 1 - pos : pos];
                    block[2 * i] += s * gl;
                    block[2 * i + 1] += s * gr;
                }
            }
            float mg = engine.MasterGain;
            for (int i = 0; i < frames * 2; i++) block[i] = Math.Clamp(block[i] * mg, -1f, 1f);
            w.WriteSamples(block, 0, frames * 2);
        }
        return total / (double)engine.SampleRate;
    }

    private static float[] ReadMono(string path, int expectedRate)
    {
        using var reader = new WaveFileReader(path);
        if (reader.WaveFormat.SampleRate != expectedRate)
            throw new InvalidDataException(L.F("session.wavRate", Path.GetFileName(path), reader.WaveFormat.SampleRate, expectedRate));
        var sp = reader.ToSampleProvider();
        int ch = sp.WaveFormat.Channels;
        var all = new List<float>((int)(reader.SampleCount / Math.Max(1, ch)));
        var buf = new float[4096 * ch];
        int read;
        while ((read = sp.Read(buf, 0, buf.Length)) > 0)
        {
            for (int i = 0; i + ch <= read; i += ch)
            {
                float sum = 0;
                for (int c = 0; c < ch; c++) sum += buf[i + c];
                all.Add(sum / ch);
            }
        }
        return all.ToArray();
    }

    private static long Gcd(long a, long b) { while (b != 0) (a, b) = (b, a % b); return a; }
    private static long Lcm(long a, long b) => a / Gcd(a, b) * b;
}
