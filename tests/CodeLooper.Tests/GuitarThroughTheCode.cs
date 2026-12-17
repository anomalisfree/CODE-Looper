namespace CodeLooper.Tests;

/// <summary>An open string of the model guitar: its fundamental, the levels and decays of its harmonics, how sharp its overtones run.</summary>
public sealed record ModelString(double Hz, double[] Harmonics, double[] Decays, double Inharmonicity);

/// <summary>
/// One pick of a string: when, its pitch once settled (<paramref name="Cents"/> off the open string), how far sharp the pick
/// throws it (<paramref name="Glide"/> cents, dying away in <paramref name="GlideTau"/> seconds), how loud, when a finger
/// stops it (seconds after the pick; NaN: it rings until the next pick) and how fast (<paramref name="StopTau"/>: the
/// time it takes to die by two thirds; its pitch climbs 25 cents meanwhile), how much its pitch wanders during the attack.
/// </summary>
public sealed record Pick(int String, double At, double Cents, double Glide, double GlideTau, double Level = 1,
                          double StopAfter = double.NaN, double Jitter = 6, int Seed = 1, double StopTau = 0.012);

/// <summary>
/// A synthetic guitar played through the CODE into the looper, modelled on what a real one did there (a clean preset
/// through the 4×12 cabinet model, measured on a recording of open strings; the tests run on this model, never on the
/// recording itself):
/// <list type="bullet">
/// <item>the level is low: a hard pick peaks at about −35 dBFS;</item>
/// <item>the cabinet leaves the low E's fundamental 10 dB under its octave, and the fundamental dies faster, so the
/// octave is 30 dB over it three seconds later (the sound then all but repeats every half period); the B and high E
/// strings are mostly their 4th to 6th harmonics;</item>
/// <item>a hard pick throws the string sharp and its pitch glides down as it rings: a low E by 30 cents over a second
/// or two, the other strings by 3…10 cents;</item>
/// <item>for a quarter of a second after the pick the pitch wanders by several cents from one moment to the next;</item>
/// <item>a finger stopping the string presses it sharp as it dies, quickly or over a tenth of a second;</item>
/// <item>a pick on the high E jolts the low E into ringing for a moment.</item>
/// </list>
/// </summary>
public static class GuitarThroughTheCode
{
    public const int Fs = 48000;

    /// <summary>The looper's gate for the tuner on a quiet input: half its lowest sound threshold.</summary>
    public const float Gate = 0.0015f;

    /// <summary>Standard tuning, low E first.</summary>
    public static readonly ModelString[] Strings =
    [
        new(82.41, [1, 3.0, 0.45, 0.22, 0.1, 0.06, 0.075, 0.16, 0.075, 0.05], [0.7, 1.7, 1.0, 1.8, 1.4, 1.2, 1.0, 0.9, 0.8, 0.7], 1e-4),
        new(110.0, [1, 0.23, 0.28, 0.31, 0.26, 0.5, 0.34, 0.14, 0.17, 0.27], [2.2, 1.6, 1.4, 1.2, 1.1, 1.0, 0.9, 0.8, 0.7, 0.6], 8e-5),
        new(146.83, [1, 0.28, 0.23, 0.23, 0.5, 0.56, 0.51, 0.1, 0.25, 0.35], [1.6, 1.4, 1.2, 1.0, 0.9, 0.8, 0.7, 0.6, 0.6, 0.5], 6e-5),
        new(196.0, [1, 0.54, 0.88, 2.5, 3.8, 2.6, 0.72, 0.14, 0.3, 0.38], [1.4, 1.3, 1.1, 1.0, 0.9, 0.8, 0.7, 0.6, 0.5, 0.5], 2e-5),
        new(246.94, [1, 2, 4, 9.8, 15.8, 16.4, 4.8, 4.5, 1.7, 4.2], [1.3, 1.2, 1.1, 1.0, 0.9, 0.8, 0.7, 0.6, 0.5, 0.5], 2e-5),
        new(329.63, [1, 1.1, 2.4, 8, 8.9, 13.3, 3.8, 7.7, 2.7, 3], [1.2, 1.1, 1.0, 0.9, 0.8, 0.7, 0.6, 0.5, 0.5, 0.4], 1e-5),
    ];

    /// <summary>How each string glides after a hard pick: settled pitch, glide (cents), its time (s).</summary>
    public static readonly (double Cents, double Glide, double Tau)[] HardGlides =
        [(-10.5, 30, 0.78), (-14, 6, 2.0), (-8, 7, 0.45), (-6, -3, 0.8), (-6, 3, 0.6), (-1, 10, 0.08)];

    /// <summary>
    /// The sound of <paramref name="picks"/>, and for each sample the string sounding (−1 none, −2 being stopped) and its
    /// pitch then without the wandering of the attack (cents off the open string).
    /// </summary>
    public static (float[] X, int[] Playing, double[] Truth) Play(double seconds, IReadOnlyList<Pick> picks, double sympathetic = 0.012, int seed = 1)
    {
        int n = (int)(seconds * Fs);
        var x = new double[n];
        var playing = new int[n];
        var truth = new double[n];
        Array.Fill(playing, -1);
        var rnd = new Random(seed);
        for (int k = 0; k < picks.Count; k++)
        {
            var p = picks[k];
            var s = Strings[p.String];
            double end = k + 1 < picks.Count ? picks[k + 1].At : seconds;
            double stop = double.IsNaN(p.StopAfter) ? end : Math.Min(end, p.At + p.StopAfter);
            var r = new Random(p.Seed * 7919 + k);
            // the attack: the pitch wanders a few cents for the first few tenths of a second
            int jn = (int)(0.6 * Fs);
            var jitter = new double[jn];
            double v = 0, target = 0;
            for (int i = 0; i < jn; i++)
            {
                if (i % (Fs / 40) == 0) target = (r.NextDouble() * 2 - 1) * p.Jitter;
                v += (target - v) * 0.004;
                jitter[i] = v * Math.Exp(-i / (0.15 * Fs));
            }
            var phase = new double[s.Harmonics.Length];
            for (int h = 0; h < phase.Length; h++) phase[h] = r.NextDouble() * 2 * Math.PI;
            double amp = 0.054 * p.Level / s.Harmonics.Sum();
            int a = (int)(p.At * Fs), b = Math.Min(n, (int)(end * Fs)), stopAt = (int)(stop * Fs);
            for (int i = a; i < b; i++)
            {
                double t = (i - a) / (double)Fs;
                double c = p.Cents + p.Glide * Math.Exp(-t / p.GlideTau);
                double env = Math.Min(1, t / 0.002);
                double since = (i - stopAt) / (double)Fs;
                if (since > 0)
                {
                    // a finger stops the string: it dies in a few hundredths of a second and is pressed sharp
                    env *= Math.Exp(-since / p.StopTau);
                    c += 25 * Math.Min(1, since / (3.3 * p.StopTau));
                    if (env < 1e-4) break;
                }
                double f = s.Hz * Math.Pow(2, (c + (i - a < jn ? jitter[i - a] : 0)) / 1200);
                double y = 0;
                for (int h = 0; h < s.Harmonics.Length; h++)
                {
                    int m = h + 1;
                    if (m * f > Fs / 2.2) break;
                    phase[h] += 2 * Math.PI * m * f * Math.Sqrt(1 + s.Inharmonicity * m * m) / Fs;
                    y += s.Harmonics[h] * Math.Exp(-t / s.Decays[h]) * Math.Sin(phase[h]);
                }
                x[i] += amp * env * y;
                playing[i] = since <= 0 ? p.String : -2;
                truth[i] = since <= 0 ? p.Cents + p.Glide * Math.Exp(-t / p.GlideTau) : double.NaN;
            }
            // the pick itself: a short scrape
            for (int i = a; i < Math.Min(n, a + Fs / 150); i++) x[i] += 0.012 * p.Level * (rnd.NextDouble() - 0.5) * (1 - (i - a) / (Fs / 150.0));
            // the jolt of a pick on the high E sets the low E ringing for a moment
            if (sympathetic > 0 && p.String == 5)
            {
                double e = Strings[0].Hz, ph1 = 0, ph2 = 0;
                for (int i = a; i < b; i++)
                {
                    double t = (i - a) / (double)Fs;
                    double g = 0.018 * sympathetic * Math.Min(1, t / 0.01) * Math.Exp(-t / 0.1);
                    ph1 += 2 * Math.PI * e / Fs;
                    ph2 += 2 * Math.PI * 2 * e / Fs;
                    x[i] += g * (0.3 * Math.Sin(ph1) + Math.Sin(ph2));
                }
            }
        }
        var output = new float[n];
        for (int i = 0; i < n; i++)
        {
            double hiss = Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble()) * 2e-5;
            output[i] = (float)(x[i] + hiss);
        }
        return (output, playing, truth);
    }
}
