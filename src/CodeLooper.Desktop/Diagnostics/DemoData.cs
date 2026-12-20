using CodeLooper.Desktop.ViewModels;
using CodeLooper.Looper;
using CodeLooper.Marshall;

namespace CodeLooper.Desktop.Diagnostics;

/// <summary>
/// Made-up content for developer pictures and checks: amp presets and loops that make no sound. A copy of the WPF
/// app's DemoData (CodeLooper.App/Diagnostics), until the WPF app goes.
/// </summary>
internal static class DemoData
{
    /// <summary>Two real preset dumps (from the protocol tests) varied into 24 presets with familiar names.</summary>
    public static IReadOnlyList<CodePreset> Presets()
    {
        var a = Preset("4A 54 4D 20 43 68 69 6C 6C 20 20 20 20 20 20 20 20 20 00 12 33 35 1D 64 00 01 00 64 1F 32 01 00 18 00 03 33 2A 00 00 00 00 03 74 41 00 30 01 01 2B 0A 25 2F 01 01 01 02 20 16 03 04 01 02 03 04");
        var b = Preset("44 53 4C 20 43 6C 65 61 6E 20 20 20 20 20 20 20 20 20 00 23 3E 22 52 07 00 00 2D 38 3F 30 01 01 19 00 01 15 34 00 47 00 00 07 68 14 64 32 00 00 30 26 2B 25 01 00 01 06 0A 0B 0C 0D 1A 1B 1C 1D");
        string[] names = ["JTM Chill", "DSL Clean", "Plexi Crunch", "JCM800 Lead", "Silver Jubilee", "Bluesbreaker", "Acoustic Sim", "OD JVM Solo"];
        var list = new List<CodePreset>();
        for (int i = 0; i < 24; i++)
        {
            var p = (i % 2 == 0 ? a : b).Clone();
            p.Name = names[i % names.Length];
            p.SetType(FxBlock.Amp, (i * 4) % 15);
            p.SetType(FxBlock.Cabinet, i % 8);
            p.SetEnabled(FxBlock.Pedal, i % 3 == 0);
            p.SetEnabled(FxBlock.Delay, true);
            p.SetEnabled(FxBlock.Modulation, i % 2 == 1);
            list.Add(p);
        }
        return list;
    }

    private static CodePreset Preset(string hex) => new(hex.Split(' ').Select(h => Convert.ToByte(h, 16)).ToArray());

    /// <summary>
    /// Three synthetic loops on tracks 1–3, playing at zero volume (nothing is heard). Optionally track 4 starts
    /// recording, into memory only: waiting for the first note and/or with a set length of 8 bars.
    /// </summary>
    public static void PlaySilentLoops(MainViewModel vm, bool waitForSound = false, bool setLength = false)
    {
        var engine = vm.Host.Engine;
        if (engine is null) return;
        engine.MasterGain = 0f;
        int fs = engine.SampleRate;
        int cycle = fs * 2;
        engine.Post(CommandType.SetCycle, -1, new CycleSetup(cycle, 4));
        engine.Post(CommandType.LoadTrack, 0, new TrackLoad(Tone(fs, cycle, 0.5, 110, 1), cycle, true, 1f, 0f, false));
        engine.Post(CommandType.LoadTrack, 1, new TrackLoad(Tone(fs, cycle * 2, 0.25, 330, 2), cycle * 2, true, 0.8f, -0.4f, false));
        engine.Post(CommandType.LoadTrack, 2, new TrackLoad(Tone(fs, cycle, 1.0, 220, 3), cycle, true, 1f, 0.4f, true));
        engine.Post(CommandType.PlayAll);
        if (waitForSound || setLength)
        {
            engine.QuantizeToCycle = false;
            engine.StartOnSound = waitForSound;
            engine.RecordBars = setLength ? 8 : 0;
            engine.Post(CommandType.RecPlay, 3);
        }
    }

    /// <summary>A plucked tone repeating every <paramref name="beat"/> seconds, with a little noise.</summary>
    private static float[] Tone(int fs, int length, double beat, double freq, int seed)
    {
        var b = new float[length];
        var rnd = new Random(seed);
        for (int i = 0; i < length; i++)
        {
            double t = i / (double)fs;
            double env = Math.Exp(-(t % beat * 6)) * (0.6 + 0.4 * Math.Sin(t * 0.9 + seed));
            b[i] = (float)(env * (0.5 * Math.Sin(2 * Math.PI * freq * t) + 0.15 * (rnd.NextDouble() - 0.5)));
        }
        return b;
    }
}
