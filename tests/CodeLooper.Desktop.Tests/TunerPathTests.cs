using Avalonia.Headless.XUnit;
using CodeLooper.Analysis;
using Xunit;

namespace CodeLooper.Desktop.Tests;

/// <summary>
/// The tuner as the Mac app runs it: a synthetic string through the audio stream in 20 ms blocks, read from the
/// engine's history at the window's frames (about 60 a second, unevenly). What it shows must be as steady as the tuner
/// itself is on the same string read evenly.
/// </summary>
public sealed class TunerPathTests(ITestOutputHelper output)
{
    private const int Fs = 48000;

    private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    /// <summary>
    /// A string ringing through a driven amp (as in the core's tuner tests): <paramref name="cents"/> off
    /// <paramref name="f0"/>, thrown 12 cents sharp by each pick, with the mains hum, picked again every
    /// <paramref name="pickEvery"/> seconds.
    /// </summary>
    private static float[] Ringing(double f0, double seconds, double cents, double pickEvery, int seed = 1, double hum = 0.004)
    {
        var rnd = new Random(seed);
        var x = new float[(int)(seconds * Fs)];
        var phase = new double[16];
        int picks = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double t = i / (double)Fs, since = pickEvery > 0 ? t % pickEvery : t;
            if (pickEvery > 0 && (int)(t / pickEvery) != picks)
            {
                picks = (int)(t / pickEvery);
                for (int n = 0; n < phase.Length; n++) phase[n] = rnd.NextDouble() * 2 * Math.PI;
            }
            double f = f0 * Math.Pow(2, (cents + 12 * Math.Exp(-since / 0.07)) / 1200);
            double v = 0;
            for (int n = 1; n <= 16 && n * f < Fs / 2.2; n++)
            {
                phase[n - 1] += 2 * Math.PI * n * f * Math.Sqrt(1 + 1e-4 * n * n) / Fs;
                v += Math.Sin(phase[n - 1]) / n * Math.Exp(-since * (0.5 + 0.25 * n));
            }
            v *= Math.Exp(-since / 1.8);
            if (since < 0.01) v += (rnd.NextDouble() - 0.5) * 0.6 * (1 - since / 0.01);
            double y = Math.Tanh(3 * v) / Math.Tanh(3) * 0.35;
            y += hum * (Math.Sin(2 * Math.PI * 50 * t) + 0.5 * Math.Sin(2 * Math.PI * 100 * t + 1) + 0.3 * Math.Sin(2 * Math.PI * 150 * t));
            x[i] = (float)(y + Gauss(rnd) * 0.001);
        }
        return x;
    }

    /// <summary>The tuner alone, read evenly 30 times a second: the cents shown after <paramref name="from"/> s.</summary>
    private static List<double> Direct(float[] x, double from)
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Standard };
        var shown = new List<double>();
        for (int end = tuner.FrameLength; end <= x.Length; end += Fs / 30)
        {
            var r = tuner.Update(x.AsSpan(end - tuner.FrameLength, tuner.FrameLength), end / (double)Fs, 0.003f);
            if (end / (double)Fs >= from) shown.Add(r.HasNote ? r.Cents : double.NaN);
        }
        return shown;
    }

    /// <summary>The window: 20 ms blocks into the engine, frames every 1/60 s give or take 4 ms; the cents and notes shown after <paramref name="from"/> s.</summary>
    private static (List<double> Cents, List<string> Notes) ThroughTheWindow(float[] x, double from)
    {
        using var looper = new Looper("en");
        var tuner = looper.Vm.Tuner;
        tuner.Open();
        var rnd = new Random(7);
        var cents = new List<double>();
        var notes = new List<string>();
        double frame = 0;
        int blocks = x.Length / 960;
        for (int b = 0; b < blocks; b++)
        {
            int at = b * 960;
            looper.Audio.Pump(1, f => f < x.Length ? x[f] : 0f);
            double pumped = (at + 960) / (double)Fs;
            while (frame + 1.0 / 60 <= pumped)
            {
                frame += 1.0 / 60 + (rnd.NextDouble() - 0.5) * 0.008;
                tuner.Tick(frame);
                if (frame >= from)
                {
                    cents.Add(tuner.Cents);
                    notes.Add(tuner.NoteText + tuner.OctaveText);
                }
            }
        }
        return (cents, notes);
    }

    [AvaloniaTheory]
    [InlineData(82.41, 40)]
    [InlineData(110.0, 45)]
    [InlineData(196.0, 55)]
    public void The_window_shows_a_string_as_steadily_as_the_tuner_reads_it(double f, int note)
    {
        var x = Ringing(f * Math.Pow(2, 1.5 / 1200), 4.0, 0, pickEvery: 0.9, seed: note);
        var direct = Direct(x, 1.0).Where(c => !double.IsNaN(c)).ToList();
        var (shown, names) = ThroughTheWindow(x, 1.0);
        var live = shown.Where(c => !double.IsNaN(c)).ToList();
        output.WriteLine($"{f} Hz, +1.5 cents, picked every 0.9 s: tuner alone {direct.Min():+0.00;-0.00}…{direct.Max():+0.00;-0.00} " +
                         $"({direct.Count} readings); window {live.Min():+0.00;-0.00}…{live.Max():+0.00;-0.00} ({live.Count} of {shown.Count} frames), " +
                         $"notes {string.Join(",", names.Distinct())}");
        Assert.Single(names.Distinct());
        Assert.True(live.Max() - live.Min() <= direct.Max() - direct.Min() + 0.5,
                    $"the window wanders over {live.Max() - live.Min():0.00} cents, the tuner alone {direct.Max() - direct.Min():0.00}");
    }
}
