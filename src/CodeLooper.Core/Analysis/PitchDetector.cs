using System.Numerics;

namespace CodeLooper.Analysis;

/// <summary>The pitch of a stretch of sound.</summary>
/// <param name="Frequency">The fundamental in Hz, 0 when nothing in the stretch repeats clearly enough.</param>
/// <param name="Clarity">How exactly the sound repeats, 0…1: close to 1 for a ringing string, low for noise and chords.</param>
/// <param name="Peak">The largest sample of the newest stretch (its average taken out).</param>
/// <param name="Noise">
/// How much of the fundamental does not repeat over the exact measurement (its share of the power, 0…1): hum, hiss and
/// a dying string raise it, and so does the error of the reading; about 0.0001 for a loud string, 0.01 near the noise.
/// </param>
/// <param name="Below">
/// The pitch an octave lower, measured the same way, when the sound repeats far more exactly at twice the period found:
/// <paramref name="Frequency"/> may then be the octave of a string whose fundamental is weak (a low E through a
/// cabinet, whose fundamental also dies before its octave). 0 when there is no such octave below.
/// </param>
/// <param name="BelowNoise">The <paramref name="Noise"/> of <paramref name="Below"/>.</param>
public readonly record struct PitchReading(double Frequency, double Clarity, float Peak, double Noise = 0, double Below = 0, double BelowNoise = 1)
{
    public bool HasPitch => Frequency > 0;
}

/// <summary>
/// Finds the fundamental of one ringing string with the YIN method: for each candidate period, how much the sound
/// differs from itself shifted by that period, normalised by the average difference of the shorter shifts; the first
/// deep dip is the period, and a parabola through it and its neighbours gives the fraction of a sample. Taking the
/// first dip rather than the deepest one keeps a low string whose fundamental is weak (a low E through a speaker or a
/// distorted preset) an octave where it belongs; distortion changes the harmonics, not the period.
/// A second pass then measures that period exactly: the overtones of a real string run a little sharp and pull a
/// plain measurement up, so the sound is first filtered down to its fundamental, and the period is read over as many
/// periods as the stretch holds (the error of one reading is shared out among them). That measurement compares a
/// longer stretch (a tenth of a second) than the search for the period does: the hum of the mains (50 or 60 Hz and its
/// overtones) beats with the low strings and pulls a short measurement back and forth by a few cents, more and more
/// as the string dies away; over the longer stretch those beats cancel out.
/// <para>
/// Through a cabinet the low E's fundamental can be so weak that the first dip is its octave: the sound then repeats
/// far more exactly at twice that period, and the pitch an octave lower is measured as well
/// (<see cref="PitchReading.Below"/>), for the tuner to choose between them.
/// </para>
/// </summary>
public sealed class PitchDetector
{
    /// <summary>Lowest pitch looked for: below a 7-string's low B (61.7 Hz) and drop A (55 Hz).</summary>
    public const double MinHz = 50;

    /// <summary>Highest pitch looked for: above the 24th fret of the high E (1319 Hz).</summary>
    public const double MaxHz = 1400;

    /// <summary>The first dip under this (normalised difference) is taken as the period.</summary>
    private const double DipThreshold = 0.15;

    /// <summary>No dip under this: the sound does not repeat (noise, a chord, the attack of a pick).</summary>
    private const double NoPitchAbove = 0.35;

    /// <summary>
    /// The sound repeating this much more exactly at twice the period found offers the octave below (see
    /// <see cref="PitchReading.Below"/>). Measured on a low E through a 4×12 cabinet: 0.02 at most for its octave; 1.7 and
    /// more for the other strings, whose sound repeats less exactly a period later; down to 0.12 for a high E while the low
    /// E rings along (the tuner keeps it: the high E is a string of its own).
    /// </summary>
    private const double OctaveBelowRatio = 0.1;

    /// <summary>How long a stretch the exact measurement compares with itself.</summary>
    private const double ExactSeconds = 0.1;

    private readonly int _sampleRate;
    private readonly int _shortest;
    private readonly int _longest;
    private readonly int _window;
    private readonly int _core;
    private readonly int _warmup;
    private readonly int _exactWindow;
    private readonly int _span;
    private readonly float[] _x;
    private readonly float[] _y;
    private readonly double[] _diff;
    private readonly double[] _norm;

    public PitchDetector(int sampleRate, double minHz = MinHz, double maxHz = MaxHz)
    {
        if (sampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        _sampleRate = sampleRate;
        _shortest = Math.Max(2, (int)Math.Floor(sampleRate / maxHz));
        _longest = (int)Math.Ceiling(sampleRate / minHz);
        _window = _longest;
        _core = _window + _longest + 1;
        _warmup = sampleRate * 3 / 100; // the filter of the second pass settles on these
        _exactWindow = (int)(sampleRate * ExactSeconds);
        _span = _exactWindow + _longest + 3;
        FrameLength = _warmup + Math.Max(_core, _span);
        _x = new float[_core];
        _y = new float[FrameLength];
        _diff = new double[_longest + 2];
        _norm = new double[_longest + 2];
    }

    public int SampleRate => _sampleRate;

    /// <summary>Samples one reading looks at (the newest ones of what it is given): about 150 ms.</summary>
    public int FrameLength { get; }

    /// <summary>The pitch of the last <see cref="FrameLength"/> samples of <paramref name="samples"/>.</summary>
    public PitchReading Detect(ReadOnlySpan<float> samples)
    {
        if (samples.Length < FrameLength)
            throw new ArgumentException($"At least {FrameLength} samples are needed.", nameof(samples));
        var all = samples[^FrameLength..];
        var src = all[^_core..]; // the period is looked for in the newest stretch, so a new note shows at once

        double mean = 0;
        foreach (float v in src) mean += v;
        mean /= src.Length;
        float peak = 0;
        for (int i = 0; i < src.Length; i++)
        {
            float v = (float)(src[i] - mean);
            _x[i] = v;
            peak = Math.Max(peak, Math.Abs(v));
        }
        if (peak < 1e-6f) return new PitchReading(0, 0, peak);

        // difference d(τ) = Σ (x[j] − x[j+τ])² over the window = energy of both parts − 2 × their correlation
        var x = _x.AsSpan();
        int w = _window;
        double head = Energy(x[..w]);
        double tail = head;
        double sum = 0;
        _norm[0] = 1;
        for (int tau = 1; tau <= _longest + 1; tau++)
        {
            float gone = x[tau - 1], came = x[tau + w - 1];
            tail += came * (double)came - gone * (double)gone;
            double d = Math.Max(0, head + tail - 2 * Dot(x[..w], x.Slice(tau, w)));
            _diff[tau] = d;
            sum += d;
            _norm[tau] = sum > 0 ? d * tau / sum : 1;
        }

        int period = -1;
        for (int tau = _shortest; tau <= _longest; tau++)
        {
            if (_norm[tau] >= DipThreshold) continue;
            while (tau < _longest && _norm[tau + 1] < _norm[tau]) tau++;
            period = tau;
            break;
        }
        if (period < 0)
        {
            period = _shortest;
            for (int tau = _shortest + 1; tau <= _longest; tau++)
                if (_norm[tau] < _norm[period]) period = tau;
            if (_norm[period] > NoPitchAbove) return new PitchReading(0, 1 - _norm[period], peak);
        }

        // the bottom of the dip between samples: a parabola through the raw differences, which are nearly one there
        double rough = period + Vertex(_diff[period - 1], _diff[period], _diff[period + 1]);
        double clarity = Math.Clamp(1 - _norm[period], 0, 1);
        double exact = Exact(all, rough, mean, out double noise);

        // the first dip may be the octave of a weak fundamental: the sound then repeats far more exactly a period later
        // (the first dip of such a sound is broad and shallow, so its bottom may be a few percent off half that period)
        double below = 0, belowNoise = 1;
        int reach = Math.Max(2, period / 10);
        if (2 * period + reach + 1 <= _longest)
        {
            int twice = 2 * period - reach;
            for (int tau = twice + 1; tau <= 2 * period + reach; tau++)
                if (_norm[tau] < _norm[twice]) twice = tau;
            bool dip = twice > 2 * period - reach && twice < 2 * period + reach;
            if (dip && _norm[twice] < DipThreshold && _norm[twice] < OctaveBelowRatio * _norm[period])
            {
                double lower = twice + Vertex(_diff[twice - 1], _diff[twice], _diff[twice + 1]);
                below = _sampleRate / Exact(all, lower, mean, out belowNoise);
            }
        }
        return new PitchReading(_sampleRate / exact, clarity, peak, noise, below, belowNoise);
    }

    /// <summary>
    /// The period measured on the fundamental alone (a low-pass at one and a half times it), first over one period,
    /// then over 2, 4, 8… as the stretch allows, each time looking near the last estimate.
    /// </summary>
    private double Exact(ReadOnlySpan<float> all, double rough, double mean, out double noise)
    {
        double cutoff = Math.Min(1.5 * _sampleRate / rough, 0.4 * _sampleRate);
        var (b0, b1, b2, a1, a2) = LowPass(cutoff);
        double s1 = 0, s2 = 0, t1 = 0, t2 = 0;          // two biquads in a row (direct form II transposed)
        for (int i = 0; i < all.Length; i++)
        {
            double v = all[i] - mean;
            double u = b0 * v + s1;
            s1 = b1 * v - a1 * u + s2;
            s2 = b2 * v - a2 * u;
            double y = b0 * u + t1;
            t1 = b1 * u - a1 * y + t2;
            t2 = b2 * u - a2 * y;
            _y[i] = (float)y;
        }
        var y0 = _y.AsSpan(FrameLength - _span, _span);

        double period = rough;
        noise = 1;
        Span<double> d = stackalloc double[7]; // the differences at m − 3 … m + 3
        for (int k = 1; k * period + 3 <= _longest; k *= 2)
        {
            int m = (int)Math.Round(k * period);
            if (m - 3 < 1) break;
            for (int j = 1; j <= 5; j++) d[j] = Difference(y0, m - 3 + j, _exactWindow);
            int at = 1;
            for (int j = 2; j <= 5; j++) if (d[j] < d[at]) at = j;
            if (at == 1) d[0] = Difference(y0, m - 3, _exactWindow);
            if (at == 5) d[6] = Difference(y0, m + 3, _exactWindow);
            int best = m - 3 + at;
            double found = (best + Vertex(d[at - 1], d[at], d[at + 1])) / k;
            if (Math.Abs(found - rough) > 0.02 * rough) break; // lost the dip (a gliding or dying note): keep what we had
            period = found;
            if (k == 1)
            {
                // the part of the fundamental that does not come back a period later: the noise the reading rides on
                var head = y0[.._exactWindow];
                double power = Energy(head) + Energy(y0.Slice(best, _exactWindow));
                noise = power > 0 ? Math.Clamp(d[at] / power, 0, 1) : 1;
            }
        }
        return period;
    }

    /// <summary>Σ (y[j] − y[j+τ])² over a window of <paramref name="window"/> samples.</summary>
    private static double Difference(ReadOnlySpan<float> y, int tau, int window)
    {
        var head = y[..window];
        var tail = y.Slice(tau, window);
        return Math.Max(0, Energy(head) + Energy(tail) - 2 * Dot(head, tail));
    }

    /// <summary>Where between −1 and +1 a parabola through three equally spaced values bottoms out.</summary>
    private static double Vertex(double a, double b, double c)
    {
        double bend = a - 2 * b + c;
        return bend > 0 ? Math.Clamp(0.5 * (a - c) / bend, -1, 1) : 0;
    }

    /// <summary>Butterworth low-pass coefficients (normalised by a0).</summary>
    private (double B0, double B1, double B2, double A1, double A2) LowPass(double cutoff)
    {
        double w0 = 2 * Math.PI * cutoff / _sampleRate;
        double cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * Math.Sqrt(0.5));
        double a0 = 1 + alpha;
        return ((1 - cos) / 2 / a0, (1 - cos) / a0, (1 - cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0);
    }

    private static double Energy(ReadOnlySpan<float> x) => Dot(x, x);

    private static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        int i = 0;
        double sum = 0;
        if (Vector.IsHardwareAccelerated && a.Length >= Vector<float>.Count)
        {
            var acc = Vector<float>.Zero;
            int n = a.Length - Vector<float>.Count;
            for (; i <= n; i += Vector<float>.Count)
                acc += new Vector<float>(a[i..]) * new Vector<float>(b[i..]);
            sum = Vector.Sum(acc);
        }
        for (; i < a.Length; i++) sum += a[i] * (double)b[i];
        return sum;
    }
}
