using CodeLooper.Analysis;
using Xunit.Abstractions;

namespace CodeLooper.Tests;

/// <summary>
/// The tuner on synthetic strings: clean and distorted, with a weak fundamental, slightly inharmonic, with the amp's
/// hiss and hum; picked sharp, picked again, tuned with the peg turning. It must name the right note and octave and
/// measure it to a fraction of a cent, ignore noise, keep a note steady (through the hum, the attack of the pick and the
/// edge of the in-tune zone), follow the peg and tick off the strings brought in tune.
/// </summary>
public class TunerTests
{
    private const int Fs = 48000;
    private const float Gate = 0.01f; // the looper's sound threshold: 20 dB over the amp's noise
    private readonly ITestOutputHelper _out;
    public TunerTests(ITestOutputHelper output) => _out = output;

    /// <summary>A plucked string: harmonics falling off as 1/n (or as given), higher ones dying faster.</summary>
    private static float[] Pluck(double f0, double seconds = 2.5, double inharmonicity = 0, double fundamental = 1,
                                 double drive = 0, double hiss = 0.0005, int seed = 1, int fs = Fs, double amp = 0.4)
    {
        var rnd = new Random(seed);
        var x = new float[(int)(seconds * fs)];
        int harmonics = Math.Min(16, (int)(fs / 2 / f0) - 1);
        for (int n = 1; n <= harmonics; n++)
        {
            double fn = n * f0 * Math.Sqrt(1 + inharmonicity * n * n);
            double a = (n == 1 ? fundamental : 1.0 / n) * amp;
            double decay = 2.5 / Math.Sqrt(n);
            double phase = rnd.NextDouble() * 2 * Math.PI;
            for (int i = 0; i < x.Length; i++)
            {
                double t = i / (double)fs;
                x[i] += (float)(a * Math.Exp(-t / decay) * Math.Sin(2 * Math.PI * fn * t + phase) * Math.Min(1, t / 0.003));
            }
        }
        // the pick: a short burst of noise
        for (int i = 0; i < fs / 100 && i < x.Length; i++) x[i] += (float)((rnd.NextDouble() - 0.5) * 0.6 * (1 - i / (fs / 100.0)));
        if (drive > 0)
            for (int i = 0; i < x.Length; i++) x[i] = (float)(Math.Tanh(drive * x[i]) / Math.Tanh(drive) * 0.5);
        for (int i = 0; i < x.Length; i++) x[i] += (float)(Gauss(rnd) * hiss);
        return x;
    }

    /// <summary>
    /// A string ringing through a driven amp, its pitch <paramref name="cents"/> off <paramref name="f0"/> over time and
    /// thrown sharp by the pick (12 cents, settling in a tenth of a second), with the mains hum (50 Hz and overtones,
    /// <paramref name="hum"/> at its peak: −48 dBFS by default, far louder than through the CODE's USB) beating against
    /// it; picked again every <paramref name="pickEvery"/> seconds (the pick stops the string and sets it going anew).
    /// </summary>
    private static float[] Ringing(double f0, double seconds, Func<double, double> cents, double pickEvery = 0, int seed = 1,
                                   double hum = 0.004)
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
            double f = f0 * Math.Pow(2, (cents(t) + 12 * Math.Exp(-since / 0.07)) / 1200);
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

    /// <summary>All the readings at 30 a second, with their times.</summary>
    private static List<(double At, TunerReading Reading)> Readings(Tuner tuner, float[] x, float gate = Gate)
    {
        var list = new List<(double, TunerReading)>();
        int hop = tuner.SampleRate / 30;
        for (int end = tuner.FrameLength; end <= x.Length; end += hop)
        {
            double at = end / (double)tuner.SampleRate;
            list.Add((at, tuner.Update(x.AsSpan(0, end), at, gate)));
        }
        return list;
    }

    private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    /// <summary>Runs the tuner over the sound as the looper does (30 readings a second) and returns the reading at <paramref name="at"/> s.</summary>
    private static TunerReading Run(Tuner tuner, float[] x, double at, float gate = Gate)
    {
        var reading = TunerReading.None;
        int hop = tuner.SampleRate / 30;
        for (int end = tuner.FrameLength; end <= Math.Min(x.Length, (int)(at * tuner.SampleRate)); end += hop)
            reading = tuner.Update(x.AsSpan(0, end), end / (double)tuner.SampleRate, gate);
        return reading;
    }

    private static double CentsOff(TunerReading r, double f) => Tuner.CentsBetween(r.Frequency, f);

    [Theory]
    [InlineData(55.0)]
    [InlineData(61.74)]
    [InlineData(82.41)]
    [InlineData(110.0)]
    [InlineData(146.83)]
    [InlineData(196.0)]
    [InlineData(246.94)]
    [InlineData(329.63)]
    [InlineData(440.0)]
    [InlineData(659.26)]
    [InlineData(987.77)]
    [InlineData(1318.5)]
    public void Clean_strings_are_measured_to_a_fraction_of_a_cent(double f)
    {
        var x = Pluck(f);
        var detector = new PitchDetector(Fs);
        double worst = 0;
        for (int end = detector.FrameLength; end < Fs * 2; end += Fs / 7)
        {
            var r = detector.Detect(x.AsSpan(0, end));
            Assert.True(r.HasPitch, $"{f} Hz at {end / (double)Fs:0.00} s: no pitch");
            worst = Math.Max(worst, Math.Abs(Tuner.CentsBetween(r.Frequency, f)));
        }
        _out.WriteLine($"{f} Hz: worst single reading {worst:0.000} cents");
        Assert.True(worst < 0.35, $"{f} Hz: off by {worst:0.00} cents");
    }

    [Theory]
    [InlineData(40, 0.0)]
    [InlineData(45, 7.3)]
    [InlineData(50, -12.4)]
    [InlineData(55, 3.1)]
    [InlineData(59, -1.6)]
    [InlineData(64, 24.0)]
    public void Standard_tuning_names_the_string_and_how_far_off_it_is(int note, double detune)
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Standard };
        double f = Tuner.NoteFrequency(note) * Math.Pow(2, detune / 1200);
        var r = Run(tuner, Pluck(f, seed: note), 1.2);
        Assert.True(r.HasNote && r.Live);
        Assert.Equal(note, r.Note);
        Assert.Equal(Array.IndexOf(GuitarTuning.Standard.Strings, note), r.String);
        Assert.InRange(r.Cents, detune - 0.3, detune + 0.3);
        Assert.Equal(Math.Abs(detune) <= Tuner.InTuneCents, r.InTune);
    }

    [Theory]
    [InlineData(82.41)]
    [InlineData(110.0)]
    [InlineData(146.83)]
    [InlineData(196.0)]
    [InlineData(246.94)]
    [InlineData(329.63)]
    public void Distorted_strings_keep_their_note_and_octave(double f)
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Chromatic };
        var x = Pluck(f, drive: 12, hiss: 0.002, seed: (int)f);
        foreach (double at in new[] { 0.25, 0.8, 1.6 })
        {
            var r = Run(tuner, x, at);
            Assert.True(r.HasNote && r.Live, $"{f} Hz at {at} s: nothing");
            Assert.True(Math.Abs(CentsOff(r, f)) < 1, $"{f} Hz at {at} s: {r.Frequency:0.00} Hz, {CentsOff(r, f):0.0} cents");
        }
    }

    [Fact]
    public void A_low_E_with_a_weak_fundamental_is_not_taken_an_octave_up()
    {
        // through a small speaker or a thin preset the 82 Hz fundamental is a tenth of the octave above it
        var tuner = new Tuner(Fs);
        var r = Run(tuner, Pluck(82.41, fundamental: 0.05, seed: 7), 1.0);
        Assert.Equal(40, r.Note);
        Assert.True(Math.Abs(CentsOff(r, 82.41)) < 1, $"{r.Frequency:0.00} Hz");

        var distorted = Run(new Tuner(Fs), Pluck(82.41, fundamental: 0.05, drive: 15, seed: 8), 1.0);
        Assert.Equal(40, distorted.Note);
    }

    [Fact]
    public void Slightly_inharmonic_strings_read_close_to_their_fundamental()
    {
        // real strings: the overtones run a little sharp (wound strings more)
        foreach (double f in new[] { 82.41, 110.0, 146.83 })
        {
            var r = Run(new Tuner(Fs) { Tuning = GuitarTuning.Chromatic }, Pluck(f, inharmonicity: 1e-4, seed: 3), 1.0);
            _out.WriteLine($"{f} Hz inharmonic: {CentsOff(r, f):+0.00;-0.00} cents");
            Assert.True(Math.Abs(CentsOff(r, f)) < 0.5, $"{f} Hz: {CentsOff(r, f):0.0} cents");
        }
    }

    [Fact]
    public void Hiss_hum_and_loud_noise_show_no_note()
    {
        var rnd = new Random(5);
        var hum = new float[Fs * 2];
        for (int i = 0; i < hum.Length; i++)
        {
            double t = i / (double)Fs;
            hum[i] = (float)(0.003 * Math.Sin(2 * Math.PI * 50 * t) + 0.002 * Math.Sin(2 * Math.PI * 100 * t) + 0.0005 * Gauss(rnd));
        }
        Assert.False(Run(new Tuner(Fs), hum, 2).HasNote);

        var noise = new float[Fs * 2];
        for (int i = 0; i < noise.Length; i++) noise[i] = (float)(0.2 * Gauss(rnd));
        Assert.False(Run(new Tuner(Fs), noise, 2).HasNote);
        Assert.False(Run(new Tuner(Fs), new float[Fs], 1).HasNote);
    }

    [Fact]
    public void The_last_note_is_held_for_a_moment_then_cleared()
    {
        var x = Pluck(110, seconds: 1.0).Concat(new float[Fs * 3]).ToArray();
        for (int i = 0; i < x.Length; i++) x[i] *= i < Fs ? 1 : 0; // the string is muted at 1 s
        var tuner = new Tuner(Fs);
        var ringing = Run(tuner, x, 0.9);
        Assert.True(ringing.Live);

        var held = Run(new Tuner(Fs), x, 1.0 + Tuner.HoldSeconds * 0.5);
        Assert.True(held.HasNote);
        Assert.False(held.Live);
        Assert.Equal(45, held.Note);

        Assert.False(Run(new Tuner(Fs), x, 1.0 + Tuner.HoldSeconds + 0.4).HasNote);
    }

    [Fact]
    public void A_stray_reading_does_not_change_the_note_but_a_new_string_does()
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Chromatic };
        var a = Pluck(110, seconds: 1.0, seed: 1);
        var d = Pluck(146.83, seconds: 1.0, seed: 2);
        int hop = Fs / 30;
        double now = 0;
        TunerReading Feed(float[] x, int end) => tuner.Update(x.AsSpan(0, end), now += 1.0 / 30, Gate);

        TunerReading r = default;
        for (int end = tuner.FrameLength; end < Fs * 0.8; end += hop) r = Feed(a, end);
        Assert.Equal(45, r.Note);

        // one or two readings of another note (a harmonic flashing up) while a string rings are ignored…
        r = Feed(d, Fs / 2);
        Assert.Equal(45, r.Note);
        r = Feed(d, Fs / 2 + hop);
        Assert.Equal(45, r.Note);
        // …three in a row are a new note
        r = Feed(d, Fs / 2 + 2 * hop);
        Assert.Equal(50, r.Note);
    }

    [Theory]
    [InlineData(82.41)]
    [InlineData(110.0)]
    [InlineData(146.83)]
    [InlineData(196.0)]
    [InlineData(329.63)]
    public void A_ringing_string_reads_steadily_through_the_hum(double f)
    {
        // the hum of the mains beats against the low strings and pulls single readings by several cents as the
        // string dies away; what is shown must stay put
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Chromatic };
        var shown = Readings(tuner, Ringing(f, 2.8, _ => 1.5, seed: (int)f)).Where(p => p.At >= 0.5).Select(p => p.Reading).ToList();
        Assert.All(shown, r => Assert.True(r.HasNote && r.Live));
        double low = shown.Min(r => CentsOff(r, f)), high = shown.Max(r => CentsOff(r, f));
        _out.WriteLine($"{f} Hz at +1.5 cents: shown {low:+0.00;-0.00}…{high:+0.00;-0.00}");
        Assert.InRange(low, 0.5, 2.5);
        Assert.InRange(high, 0.5, 2.5);
        Assert.True(high - low < 1.2, $"{f} Hz: wanders over {high - low:0.0} cents");
        // called in tune once the sharpness of the pick has passed and the pitch holds, then without flickering
        var steady = shown.Skip(9).ToList(); // from 0.8 s
        Assert.All(steady, r => Assert.True(r.InTune, "not in tune"));
    }

    [Theory]
    [InlineData(82.41)]
    [InlineData(196.0)]
    public void Picking_a_ringing_string_again_does_not_throw_the_needle(double f)
    {
        // every pick throws the string sharp for a moment; picked again while it rings, the needle stays where it was
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Chromatic };
        var shown = Readings(tuner, Ringing(f, 3.0, _ => 0.5, pickEvery: 0.6, seed: 4)).Where(p => p.At >= 0.75).Select(p => p.Reading).ToList();
        Assert.All(shown, r => Assert.True(r.HasNote && r.Live));
        double low = shown.Min(r => CentsOff(r, f)), high = shown.Max(r => CentsOff(r, f));
        _out.WriteLine($"{f} Hz picked every 0.6 s: shown {low:+0.00;-0.00}…{high:+0.00;-0.00}");
        Assert.True(low > -0.5 && high < 1.5, $"{f} Hz: {low:0.0}…{high:0.0} cents");
    }

    [Theory]
    [InlineData(40)]
    [InlineData(50)]
    [InlineData(59)]
    public void A_turning_peg_is_followed_and_a_string_brought_in_tune_stays_in_tune(int note)
    {
        // the peg brings the string up from 25 cents flat to 1.2 cents sharp in a second and a half: the needle keeps
        // up, and the string is not called in tune as it sweeps through the green zone, only once it stays there; then
        // it creeps up to 2.4 cents sharp and stays in tune a little past the zone's edge (the hum is quieter here,
        // −60 dBFS: still far over the CODE's, but the low E dying in the loud hum wanders by a cent)
        double f = Tuner.NoteFrequency(note);
        static double Peg(double t) => t < 0.4 ? -25 : t < 1.9 ? -25 + 26.2 * (t - 0.4) / 1.5 : t < 2.5 ? 1.2 : t < 2.9 ? 1.2 + 1.2 * (t - 2.5) / 0.4 : 2.4;
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Standard };
        var readings = Readings(tuner, Ringing(f, 3.3, Peg, seed: note, hum: 0.001));
        double behind = readings.Where(p => p.At is > 0.6 and < 1.9).Max(p => Peg(p.At) - CentsOff(p.Reading, f));
        _out.WriteLine($"note {note}: up to {behind:0.0} cents behind the peg");
        Assert.True(behind < 6, $"{behind:0.0} cents behind the peg");
        Assert.All(readings.Where(p => p.At is > 0.6 and < 1.9), p => Assert.False(p.Reading.InTune));
        Assert.All(readings.Where(p => p.At is >= 2.3 and < 2.5), p => Assert.True(p.Reading.InTune, $"{p.At:0.00} s: not in tune"));
        var past = readings.Where(p => p.At >= 3.0).Select(p => p.Reading).ToList();
        Assert.All(past, r => Assert.InRange(r.Cents, 1.4, 3.0));
        Assert.All(past, r => Assert.True(r.InTune));
        Assert.Contains(true, tuner.Ticked);

        // picked fresh at 2.6 cents sharp, the same string is not in tune
        var fresh = Readings(new Tuner(Fs), Ringing(f, 1.5, _ => 2.6, seed: note, hum: 0.001)).Last().Reading;
        Assert.InRange(fresh.Cents, 2.1, 3.1);
        Assert.False(fresh.InTune);
    }

    [Fact]
    public void The_chromatic_tuner_keeps_its_note_past_the_half_way_point()
    {
        // a string bent from 40 to 58 cents over A keeps reading A (sharp), rather than flicking to B♭ and back
        double f = Tuner.NoteFrequency(57);
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Chromatic };
        var readings = Readings(tuner, Ringing(f, 2.0, t => t < 0.5 ? 40 : t < 1.2 ? 40 + 18 * (t - 0.5) / 0.7 : 58, seed: 9));
        Assert.All(readings.Where(p => p.At >= 0.4), p => Assert.Equal(57, p.Reading.Note));
        Assert.True(readings.Last().Reading.Cents > 55);

        // the same pitch picked afresh is B♭, 42 cents flat
        var fresh = Readings(new Tuner(Fs) { Tuning = GuitarTuning.Chromatic }, Ringing(f, 1.2, _ => 58, seed: 9)).Last().Reading;
        Assert.Equal(58, fresh.Note);
        Assert.InRange(fresh.Cents, -43, -41);
    }

    [Fact]
    public void Strings_kept_in_tune_for_a_moment_are_ticked_off()
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Standard };
        Run(tuner, Pluck(Tuner.NoteFrequency(45) * Math.Pow(2, 0.5 / 1200)), 0.3);
        Assert.DoesNotContain(true, tuner.Ticked);
        Run(tuner, Pluck(Tuner.NoteFrequency(45) * Math.Pow(2, 0.5 / 1200)), 1.5);
        Assert.Equal(new[] { false, true, false, false, false, false }, tuner.Ticked);

        // well out of tune: not ticked
        Run(tuner, Pluck(Tuner.NoteFrequency(40) * Math.Pow(2, -15 / 1200.0)), 1.5);
        Assert.False(tuner.Ticked[0]);

        tuner.Reset();
        Assert.DoesNotContain(true, tuner.Ticked);
    }

    [Fact]
    public void Drop_D_and_other_tunings_pick_their_own_strings()
    {
        var dropD = new Tuner(Fs) { Tuning = GuitarTuning.Find("dropD") };
        var r = dropD.Describe(Tuner.NoteFrequency(38) * Math.Pow(2, -4 / 1200.0));
        Assert.Equal((38, 0), (r.Note, r.String));
        Assert.InRange(r.Cents, -4.01, -3.99);

        // in standard tuning the same D is the low E string, two semitones flat
        var standard = new Tuner(Fs).Describe(Tuner.NoteFrequency(38));
        Assert.Equal((40, 0), (standard.Note, standard.String));
        Assert.InRange(standard.Cents, -200.01, -199.99);

        var seven = new Tuner(Fs) { Tuning = GuitarTuning.Find("sevenString") };
        Assert.Equal(0, seven.Describe(61.74).String);
        Assert.Equal(GuitarTuning.Standard, GuitarTuning.Find("no such tuning"));
        Assert.All(GuitarTuning.All.Where(t => !t.IsChromatic), t => Assert.True(t.Strings.SequenceEqual(t.Strings.Order()) && t.Strings[0] >= 35));
    }

    [Fact]
    public void Concert_pitch_moves_every_note()
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Chromatic, ReferenceHz = 432 };
        var r = tuner.Describe(432);
        Assert.Equal(69, r.Note);
        Assert.True(r.InTune);
        Assert.InRange(new Tuner(Fs) { Tuning = GuitarTuning.Chromatic }.Describe(432).Cents, -31.8, -31.6);
        Assert.Equal(400, new Tuner(Fs) { ReferenceHz = 10 }.ReferenceHz);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(96000)]
    public void Other_sample_rates_work_too(int fs)
    {
        foreach (double f in new[] { 82.41, 196.0, 659.26 })
        {
            var r = Run(new Tuner(fs) { Tuning = GuitarTuning.Chromatic }, Pluck(f, fs: fs, seed: 9), 1.0);
            Assert.True(Math.Abs(CentsOff(r, f)) < 0.5, $"{fs} Hz, {f} Hz: {CentsOff(r, f):0.00} cents");
        }
    }

    [Fact]
    public void Reads_the_looper_input_the_way_the_window_does()
    {
        // the string goes through the engine block by block; the tuner reads the newest input from its history and
        // uses the engine's own noise threshold, 30 times a second
        using var engine = new Looper.LooperEngine(Fs, trackCount: 1, maxLoopSeconds: 5, historySeconds: 4);
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Standard };
        var x = new float[Fs / 2].Concat(Pluck(Tuner.NoteFrequency(50) * Math.Pow(2, 4.0 / 1200), seconds: 2, seed: 4)).ToArray();
        var buffer = new float[tuner.FrameLength];
        var output = new float[2 * 480];
        var readings = new List<TunerReading>();
        for (int at = 0, next = 0; at + 480 <= x.Length; at += 480)
        {
            engine.Process(x.AsSpan(at, 480), output);
            if (at < next) continue;
            next = at + Fs / 30;
            if (engine.ReadHistory(engine.HistoryEnd - buffer.Length, buffer))
                readings.Add(tuner.Update(buffer, at / (double)Fs, engine.SoundThreshold * 0.5f));
        }
        Assert.False(readings[5].HasNote); // the hiss before the string
        var last = readings[^1];
        Assert.True(last.Live);
        Assert.Equal((50, 2), (last.Note, last.String));
        Assert.InRange(last.Cents, 3.7, 4.3);
    }

    [Fact]
    public void Note_names_follow_the_tuning_and_the_naming()
    {
        Assert.Equal("E2", NoteNames.WithOctave(40));
        Assert.Equal("F♯3", NoteNames.WithOctave(54));
        Assert.Equal("G♭3", NoteNames.WithOctave(54, flats: true));
        Assert.Equal("Mi2", NoteNames.WithOctave(40, solfege: true));
        Assert.Equal("Si♭3", NoteNames.WithOctave(58, flats: true, solfege: true));
        Assert.Equal("B1", NoteNames.WithOctave(35));
        Assert.Equal("C4", NoteNames.WithOctave(60));
        Assert.True(GuitarTuning.Find("halfDown").Flats);
    }
}
