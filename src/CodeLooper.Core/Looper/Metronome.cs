namespace CodeLooper.Looper;

/// <summary>What the metronome plays: clicks, or a simple drum groove on the same grid.</summary>
public enum MetronomeSound { Click, Rock, Pop, Shuffle, Ballad }

/// <summary>Sample-accurate click / drum generator driven by the looper's musical timeline.</summary>
public sealed class Metronome
{
    private readonly float[] _accent;
    private readonly float[] _beat;
    private readonly float[][] _kit;
    private volatile bool _enabled;
    private volatile float _volume = 0.5f;
    private volatile int _beatsPerBar = 4;
    private volatile int _sound;

    /// <summary>Level of each drum, in the kit's order: kick, snare, closed hat, open hat (as in <see cref="Groove.Hits"/>).</summary>
    private static readonly float[] KitLevel = { 0.85f, 0.6f, 0.22f, 0.2f };

    /// <summary>
    /// A groove over four beats: <see cref="StepsPerBeat"/> steps per beat; per drum one character per step,
    /// 'X' a full hit, 'x' a softer one, anything else nothing.
    /// </summary>
    internal sealed record Groove(int StepsPerBeat, string Kick, string Snare, string Hat, string OpenHat = "")
    {
        public readonly float[][] Hits = new[] { Parse(Kick), Parse(Snare), Parse(Hat), Parse(OpenHat) };

        private static float[] Parse(string s) => s.Select(c => c switch { 'X' => 1f, 'x' => 0.55f, _ => 0f }).ToArray();
    }

    internal static readonly Groove[] Grooves =
    {
        null!, // clicks
        //                      | 1 & 2 & 3 & 4 & |
        new(2, Kick:  "X...X.x.", Snare: "..X...X.", Hat: "XxXxXxXx"),                        // rock
        new(2, Kick:  "X.X.X.X.", Snare: "..X...X.", Hat: "x.x.x.x.", OpenHat: ".x.x.x.x"),   // pop: four on the floor
        //                      | 1 . a 2 . a 3 . a 4 . a |
        new(3, Kick:  "X.....X...x.", Snare: "...X.....X..", Hat: "X.xX.xX.xX.x"),             // shuffle (triplets)
        new(2, Kick:  "X.....x.", Snare: "....X...", Hat: "x.x.x.x."),                          // ballad: half time
    };

    public Metronome(int sampleRate)
    {
        _accent = MakeClick(sampleRate, 1760, 0.030);
        _beat = MakeClick(sampleRate, 1175, 0.025);
        _kit = new[] { MakeKick(sampleRate), MakeSnare(sampleRate), MakeHat(sampleRate, 0.045, 0.011), MakeHat(sampleRate, 0.3, 0.075) };
        for (int d = 0; d < _kit.Length; d++)
        {
            float peak = _kit[d].Max(Math.Abs);
            for (int i = 0; i < _kit[d].Length; i++) _kit[d][i] = _kit[d][i] / peak * KitLevel[d];
        }
    }

    public bool Enabled { get => _enabled; set => _enabled = value; }
    public float Volume { get => _volume; set => _volume = Math.Clamp(value, 0f, 1f); }
    public int BeatsPerBar { get => _beatsPerBar; set => _beatsPerBar = Math.Clamp(value, 1, 16); }

    /// <summary>Clicks (the default) or a drum groove. The count-in is always clicks.</summary>
    public MetronomeSound Sound
    {
        get => (MetronomeSound)_sound;
        set => _sound = Enum.IsDefined(value) ? (int)value : 0;
    }

    /// <summary>Click sample for musical time <paramref name="t"/> on a grid starting at <paramref name="anchor"/>.</summary>
    internal float Render(long t, double anchor, double beatLength, bool accentBars = true)
    {
        if (beatLength < 1) return 0f;
        double rel = t - anchor;
        if (rel < 0) return 0f;
        double beat = Math.Floor(rel / beatLength);
        int phase = (int)(rel - beat * beatLength);
        bool accent = accentBars && ((long)beat % _beatsPerBar) == 0;
        var click = accent ? _accent : _beat;
        return phase < click.Length ? click[phase] * _volume : 0f;
    }

    /// <summary>
    /// Drum sample for musical time <paramref name="t"/>: the groove of <paramref name="sound"/> on the beat grid
    /// starting at <paramref name="anchor"/> (a bar starts there). A drum that is hit again rings on under the new hit.
    /// </summary>
    internal float RenderDrums(MetronomeSound sound, long t, double anchor, double beatLength)
    {
        int g = (int)sound;
        if (g <= 0 || g >= Grooves.Length || beatLength < 8) return 0f;
        double rel = t - anchor;
        if (rel < 0) return 0f;
        var groove = Grooves[g];
        int spb = groove.StepsPerBeat;
        double step = beatLength / spb;
        long current = (long)Math.Floor(rel / step);
        int bpb = _beatsPerBar;
        float sum = 0f;
        for (int d = 0; d < _kit.Length; d++)
        {
            var hits = groove.Hits[d];
            if (hits.Length == 0) continue;
            var sample = _kit[d];
            for (long k = current; k >= 0; k--)
            {
                int offset = (int)(rel - k * step);
                if (offset >= sample.Length) break;
                float v = hits[PatternStep(k, spb, bpb)];
                if (v > 0f) sum += sample[offset] * v;
            }
        }
        return sum * _volume;
    }

    /// <summary>
    /// The step of the four-beat groove played at global step <paramref name="k"/>. Bars of an even number of
    /// beats run through the groove (two bars of 2/4 make one groove); in odd bars the first beat is the "one" and
    /// the last one the backbeat, so 3/4 becomes a waltz.
    /// </summary>
    internal static int PatternStep(long k, int stepsPerBeat, int beatsPerBar)
    {
        long beat = k / stepsPerBeat;
        int sub = (int)(k % stepsPerBeat);
        int p;
        if (beatsPerBar % 2 == 0 || beatsPerBar == 1)
        {
            p = (int)(beat % 4);
        }
        else
        {
            int b = (int)(beat % beatsPerBar);
            p = b == 0 ? 0 : b == beatsPerBar - 1 ? 3 : beatsPerBar == 3 ? 1 : b % 4;
        }
        return p * stepsPerBeat + sub;
    }

    internal static float[] MakeClick(int sampleRate, double freq, double seconds)
    {
        int n = (int)(sampleRate * seconds);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            double tt = i / (double)sampleRate;
            double env = Math.Exp(-tt * 9 / seconds) * Math.Min(1.0, i / (sampleRate * 0.0005));
            data[i] = (float)(Math.Sin(2 * Math.PI * freq * tt) * env * 0.8);
        }
        return data;
    }

    // ------------------------------------------------------------------ drum kit (synthesised, no samples)

    private static float[] MakeKick(int sr)
    {
        int n = (int)(sr * 0.38);
        var data = new float[n];
        double phase = 0;
        var rng = new Random(11);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)sr;
            double f = 48 + 95 * Math.Exp(-t / 0.035);       // the pitch drops: the "thump"
            phase += 2 * Math.PI * f / sr;
            double body = Math.Sin(phase) * Math.Exp(-t / 0.11);
            double beater = (rng.NextDouble() - 0.5) * Math.Exp(-t / 0.002) * 0.6;
            data[i] = (float)((body + beater) * Math.Min(1.0, i / (sr * 0.001)));
        }
        return data;
    }

    private static float[] MakeSnare(int sr)
    {
        int n = (int)(sr * 0.22);
        var data = new float[n];
        var rng = new Random(23);
        double prev = 0, p1 = 0, p2 = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)sr;
            p1 += 2 * Math.PI * 185 / sr;
            p2 += 2 * Math.PI * 330 / sr;
            double tone = (Math.Sin(p1) * 0.6 + Math.Sin(p2) * 0.4) * Math.Exp(-t / 0.045);
            double white = rng.NextDouble() * 2 - 1;
            double noise = (white - prev * 0.6) * Math.Exp(-t / 0.055); // a little brighter than white: the wires
            prev = white;
            data[i] = (float)((tone * 0.55 + noise * 0.7) * Math.Min(1.0, i / (sr * 0.0005)));
        }
        return data;
    }

    private static float[] MakeHat(int sr, double seconds, double decay)
    {
        int n = (int)(sr * seconds);
        var data = new float[n];
        var rng = new Random(37 + (int)(seconds * 100));
        double x1 = 0, x2 = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)sr;
            double white = rng.NextDouble() * 2 - 1;
            double hp = white - 2 * x1 + x2; // second difference: only the hiss of the cymbal is left
            x2 = x1;
            x1 = white;
            data[i] = (float)(hp * Math.Exp(-t / decay) * Math.Min(1.0, i / (sr * 0.0003)));
        }
        return data;
    }
}
