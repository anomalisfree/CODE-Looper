using CodeLooper.Looper;
using CodeLooper.Session;
using NAudio.Wave;

namespace CodeLooper.Tests;

public class SessionStoreTests
{
    [Fact]
    public void Saved_session_loads_back_sample_exact_and_aligned_to_the_cycle()
    {
        string folder = Path.Combine(Path.GetTempPath(), "CodeLooperTests", Guid.NewGuid().ToString("N"));
        try
        {
            // Track 1: one cycle with two plucks. Track 2: two cycles, recorded later (rotated on save).
            using var rig = new Rig();
            rig.At(10_000, CommandType.RecPlay, 0);
            rig.Pluck(12_000, 0.9f);
            rig.Pluck(40_000, 0.7f);
            rig.At(58_000, CommandType.RecPlay, 0);
            rig.At(58_100, CommandType.RecPlay, 0); // stop overdubbing → play
            rig.At(130_000, CommandType.RecPlay, 1);
            rig.Pluck(140_000, 0.5f);
            rig.At(226_000, CommandType.RecPlay, 1);
            rig.At(226_100, CommandType.RecPlay, 1);
            rig.RunUntil(400_000);

            var e1 = rig.Engine;
            Assert.Equal(48_000, e1.Tracks[0].Length);
            Assert.Equal(96_000, e1.Tracks[1].Length);
            e1.Tracks[1].Volume = 0.5f;
            e1.Tracks[1].Pan = -0.3f;

            var info = SessionStore.Save(folder, e1, new int?[] { 29, null, null, null }, Enumerable.Range(0, 100).Select(i => (string?)$"P{i + 1}").ToList());
            Assert.Equal(2, info.Tracks.Count);
            Assert.Equal("P30", info.Tracks[0].CodePresetName);
            Assert.True(File.Exists(Path.Combine(folder, "track1.wav")));

            using var rig2 = new Rig();
            var loaded = SessionStore.Load(folder, rig2.Engine);
            rig2.RunUntil(Rig.Block * 2);
            var e2 = rig2.Engine;

            Assert.Equal(e1.CycleLength, e2.CycleLength);
            Assert.Equal(e1.BeatsPerCycle, e2.BeatsPerCycle);
            Assert.Equal(29, loaded.Tracks[0].CodePreset);
            for (int k = 0; k < 2; k++)
            {
                var a = e1.Tracks[k];
                var b = e2.Tracks[k];
                Assert.Equal(a.Length, b.Length);
                Assert.Equal(a.Volume, b.Volume);
                Assert.Equal(a.Pan, b.Pan);
                // What plays at the start of a cycle must be the same in both engines.
                var sa = a.CopySamples();
                var sb = b.CopySamples();
                long offA = LooperMath.Mod(a.LoopAnchor - e1.CycleAnchor, a.Length);
                long offB = LooperMath.Mod(b.LoopAnchor - e2.CycleAnchor, b.Length);
                for (int i = 0; i < a.Length; i++)
                    Assert.Equal(sa[LooperMath.Mod(i - offA, a.Length)], sb[LooperMath.Mod(i - offB, b.Length)]);
            }

            // Export: LCM of 48 000 and 96 000 frames, stereo float.
            string wav = Path.Combine(folder, "mix.wav");
            double seconds = SessionStore.ExportMix(wav, e1);
            Assert.Equal(2.0, seconds, 3);
            using var reader = new WaveFileReader(wav);
            Assert.Equal(2, reader.WaveFormat.Channels);
            Assert.Equal(96_000, reader.SampleCount);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch { }
        }
    }
}
