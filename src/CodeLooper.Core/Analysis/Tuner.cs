namespace CodeLooper.Analysis;

/// <summary>A guitar tuning: the notes of the open strings, lowest first (MIDI numbers).</summary>
/// <param name="Id">Saved in the settings and part of the text key of its name (<c>tuner.t.&lt;id&gt;</c>).</param>
/// <param name="Strings">Open-string notes, low string first; empty for the chromatic tuner (any note).</param>
/// <param name="Flats">Its notes are written with flats (E♭ A♭ D♭ …) rather than sharps.</param>
public sealed record GuitarTuning(string Id, int[] Strings, bool Flats = false)
{
    public bool IsChromatic => Strings.Length == 0;

    public static readonly GuitarTuning Chromatic = new("chromatic", []);
    public static readonly GuitarTuning Standard = new("standard", [40, 45, 50, 55, 59, 64]);

    public static readonly IReadOnlyList<GuitarTuning> All =
    [
        Chromatic,
        Standard,
        new("dropD", [38, 45, 50, 55, 59, 64]),
        new("halfDown", [39, 44, 49, 54, 58, 63], Flats: true),
        new("fullDown", [38, 43, 48, 53, 57, 62]),
        new("dropC", [36, 43, 48, 53, 57, 62]),
        new("dadgad", [38, 45, 50, 55, 57, 62]),
        new("openG", [38, 43, 50, 55, 59, 62]),
        new("openD", [38, 45, 50, 54, 57, 62]),
        new("sevenString", [35, 40, 45, 50, 55, 59, 64]),
    ];

    /// <summary>The tuning saved as <paramref name="id"/>; standard tuning for anything unknown.</summary>
    public static GuitarTuning Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? Standard;
}

/// <summary>Note names: letters (C D E) or solfège (Do Re Mi), with sharps or flats.</summary>
public static class NoteNames
{
    private static readonly string[] Sharps = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];
    private static readonly string[] Flats = ["C", "D♭", "D", "E♭", "E", "F", "G♭", "G", "A♭", "A", "B♭", "B"];
    private static readonly string[] SolfegeSharps = ["Do", "Do♯", "Re", "Re♯", "Mi", "Fa", "Fa♯", "Sol", "Sol♯", "La", "La♯", "Si"];
    private static readonly string[] SolfegeFlats = ["Do", "Re♭", "Re", "Mi♭", "Mi", "Fa", "Sol♭", "Sol", "La♭", "La", "Si♭", "Si"];

    /// <summary>The name of MIDI note <paramref name="note"/> without its octave (E, F♯, Sol…).</summary>
    public static string Name(int note, bool flats = false, bool solfege = false)
    {
        var names = solfege ? flats ? SolfegeFlats : SolfegeSharps : flats ? Flats : Sharps;
        return names[((note % 12) + 12) % 12];
    }

    /// <summary>Scientific octave number: middle C is C4, the low E string E2.</summary>
    public static int Octave(int note) => (int)Math.Floor(note / 12.0) - 1;

    /// <summary>Name with octave: E2, B♭3, Sol4.</summary>
    public static string WithOctave(int note, bool flats = false, bool solfege = false) =>
        Name(note, flats, solfege) + Octave(note);
}

/// <summary>What the tuner shows.</summary>
/// <param name="HasNote">There is a note to show (now or held for a moment after it stopped).</param>
/// <param name="Live">The string is sounding now; false while the last note is held after it died away.</param>
/// <param name="Note">The note to tune to (MIDI number): the nearest string of the tuning, or the nearest note.</param>
/// <param name="Cents">How far the string is from <paramref name="Note"/>, in cents (+ sharp, − flat).</param>
/// <param name="Frequency">The pitch played, in Hz.</param>
/// <param name="String">The string tuned (0 = the lowest), −1 for the chromatic tuner.</param>
/// <param name="InTune">Within <see cref="Tuner.InTuneCents"/> of the note.</param>
public readonly record struct TunerReading(bool HasNote, bool Live, int Note, double Cents, double Frequency, int String, bool InTune)
{
    public static readonly TunerReading None = new(false, false, 0, 0, 0, -1, false);
}

/// <summary>
/// The guitar tuner: reads the pitch of what is played (see <see cref="PitchDetector"/>), steadies it, names the note
/// or the string to tune and remembers which strings have been brought in tune. It only listens: nothing is sent to
/// the amp.
/// <para>
/// Steadying: each reading is weighed by how cleanly the string rings (see <see cref="PitchReading.Noise"/>) and blended
/// into a running estimate (a Kalman filter): while the string rings unchanged the estimate settles to a fraction of a
/// cent and stays put; when the readings keep running ahead of it on one side (a peg turning) it follows them quickly.
/// The pick throws a string sharp for a moment (10…30 cents for a quarter of a second): that attack is left out when the
/// same string is picked again while it rings, so the needle does not jump with every pick. A new note counts once two
/// readings agree (three while another note rings), so a harmonic flashing up does not change the note; the note in
/// tune, the note named and the string tuned each keep to their choice until the pitch moves clearly away.
/// </para>
/// </summary>
public sealed class Tuner
{
    /// <summary>Close enough to call a string in tune.</summary>
    public const double InTuneCents = 2;

    /// <summary>How long a string must stay in tune to be ticked off.</summary>
    public const double TickSeconds = 0.5;

    /// <summary>How long the last note stays on screen after the string has died away.</summary>
    public const double HoldSeconds = 1.5;

    /// <summary>A string in tune stays in tune until it is this far off (so the colour does not flicker at the edge).</summary>
    private const double OutOfTuneCents = 3;

    /// <summary>A reading this far from the estimate is another note (or a stray one).</summary>
    private const double JumpCents = 50;

    /// <summary>The note named (chromatic tuner) changes once the pitch is this far from it, not at the half-way point.</summary>
    private const double KeepNoteCents = 65;

    /// <summary>The string tuned changes once another string is closer by this much.</summary>
    private const double KeepStringCents = 30;

    /// <summary>A pause longer than this starts the next note afresh.</summary>
    private const double GapSeconds = 0.3;

    /// <summary>A gap in the readings shorter than this (one unclear reading) still counts as the string ringing.</summary>
    private const double DropoutSeconds = 0.15;

    /// <summary>Less clear than this, the sound is not one string ringing.</summary>
    private const double MinClarity = 0.7;

    /// <summary>The peak rising this many times over from one reading to the next is the string picked again.</summary>
    private const float PickRise = 1.5f;

    /// <summary>
    /// So is the noise of the fundamental leaping past this (the scrape of the pick), many times over: through a
    /// distorted preset the peak hardly rises when a ringing string is picked again.
    /// </summary>
    private const double PickNoise = 0.005;

    /// <summary>After the string is picked again, its readings are left out this long.</summary>
    private const double AttackSeconds = 0.25;

    /// <summary>How far the pitch of a ringing string wanders by itself: cents per √second.</summary>
    private const double DriftCents = 1;

    /// <summary>How quickly the readings running ahead of the estimate on one side are noticed (a peg turning).</summary>
    private const double TrendSeconds = 0.15;

    /// <summary>Readings running ahead of the estimate by more than this share of their error are a peg turning…</summary>
    private const double TrendFrom = 0.7;

    /// <summary>…and the pitch is then let move this fast (cents per √second for each error ahead).</summary>
    private const double TurnCents = 39;

    private readonly PitchDetector _detector;
    private bool _running;               // a note is being followed
    private double _estimate;            // the steadied pitch, in cents above 1 Hz
    private double _variance;            // how unsure the estimate is, cents²
    private double _trend;               // the readings ahead (+) or behind (−) the estimate lately, in their own errors
    private (double Estimate, double Variance, double Trend) _before1, _before2; // as it was one and two readings ago
    private double _pending;             // a new note waiting for agreement, in cents above 1 Hz
    private double _pendingSigma;
    private int _pendingCount;
    private float _lastPeak;
    private double _lastNoise = 1;
    private double _attackUntil = double.NegativeInfinity;
    private double _lastLiveAt = double.NegativeInfinity;
    private double _inTuneSince = double.NaN;
    private TunerReading _last = TunerReading.None;
    private GuitarTuning _tuning = GuitarTuning.Standard;
    private bool[] _ticked = new bool[GuitarTuning.Standard.Strings.Length];
    private double _reference = 440;

    public Tuner(int sampleRate) => _detector = new PitchDetector(sampleRate);

    public int SampleRate => _detector.SampleRate;

    /// <summary>Samples each <see cref="Update"/> needs: the newest stretch of the input.</summary>
    public int FrameLength => _detector.FrameLength;

    /// <summary>Concert pitch: the frequency of A4 (440 Hz unless the band tunes elsewhere), 400…480 Hz.</summary>
    public double ReferenceHz
    {
        get => _reference;
        set => _reference = Math.Clamp(value, 400, 480);
    }

    public GuitarTuning Tuning
    {
        get => _tuning;
        set
        {
            if (ReferenceEquals(value, _tuning)) return;
            _tuning = value;
            _ticked = new bool[value.Strings.Length];
            _inTuneSince = double.NaN;
        }
    }

    /// <summary>Strings that have been in tune since the tuner was opened (or the tuning chosen), lowest first.</summary>
    public IReadOnlyList<bool> Ticked => _ticked;

    /// <summary>Forgets the note and the ticked strings (the tuner was opened again).</summary>
    public void Reset()
    {
        _running = false;
        _pendingCount = 0;
        _lastPeak = 0;
        _lastNoise = 1;
        _attackUntil = double.NegativeInfinity;
        _lastLiveAt = double.NegativeInfinity;
        _inTuneSince = double.NaN;
        _last = TunerReading.None;
        Array.Clear(_ticked);
    }

    /// <summary>Takes the newest input and says what to show.</summary>
    /// <param name="input">At least <see cref="FrameLength"/> samples, the newest last.</param>
    /// <param name="now">Time in seconds (any steady clock).</param>
    /// <param name="noiseGate">Peak level under which the input is the amp's hiss and hum, not a string.</param>
    public TunerReading Update(ReadOnlySpan<float> input, double now, float noiseGate)
    {
        var r = _detector.Detect(input);
        bool picked = r.Peak > PickRise * _lastPeak && r.Peak > 2 * noiseGate ||
                      r.HasPitch && r.Noise > PickNoise && r.Noise > 8 * _lastNoise;
        _lastPeak = r.Peak;
        if (r.HasPitch) _lastNoise = r.Noise;
        if (picked && _running)
        {
            // the string picked again: forget the reading or two the pick already got into, and wait for it to settle
            if (now >= _attackUntil) (_estimate, _variance, _trend) = _before1 = _before2;
            _attackUntil = now + AttackSeconds;
        }
        if (!r.HasPitch || r.Peak < noiseGate || r.Clarity < MinClarity) return Silence(now);

        double cents = 1200 * Math.Log2(r.Frequency);
        double sigma = Sigma(r.Noise);
        if (_running && now - _lastLiveAt > GapSeconds) _running = false;
        bool fresh = false;
        if (!_running || Math.Abs(cents - _estimate) > JumpCents)
        {
            // another note (or the first one): believe it once the readings agree
            if (_pendingCount == 0 || Math.Abs(cents - _pending) > JumpCents) _pendingCount = 0;
            _pending = cents;
            _pendingSigma = sigma;
            if (++_pendingCount < (_running ? 3 : 2)) return _running ? _last : Silence(now, keepPending: true);
            _running = true;
            _estimate = _pending;
            _variance = _pendingSigma * _pendingSigma;
            _trend = 0;
            _before1 = _before2 = (_estimate, _variance, _trend);
            fresh = true;
        }
        else if (now >= _attackUntil)
        {
            _before2 = _before1;
            _before1 = (_estimate, _variance, _trend);
            Steady(cents, sigma, Math.Clamp(now - _lastLiveAt, 0.005, GapSeconds));
        }
        _pendingCount = 0;
        _lastLiveAt = now;
        _last = Describe(Math.Pow(2, _estimate / 1200), now, fresh);
        return _last;
    }

    /// <summary>What the tuner would show for a steady pitch.</summary>
    public TunerReading Describe(double frequency) => Describe(frequency, double.NaN, fresh: true);

    private TunerReading Describe(double frequency, double now, bool fresh)
    {
        double played = 69 + 12 * Math.Log2(frequency / _reference);
        bool keep = !fresh && _last.HasNote;
        int note, str = -1;
        if (_tuning.IsChromatic)
        {
            note = (int)Math.Round(played);
            if (keep && _last.String < 0 && Math.Abs(played - _last.Note) * 100 <= KeepNoteCents) note = _last.Note;
        }
        else
        {
            str = 0;
            for (int i = 1; i < _tuning.Strings.Length; i++)
                if (Math.Abs(played - _tuning.Strings[i]) < Math.Abs(played - _tuning.Strings[str])) str = i;
            int was = _last.String;
            if (keep && was >= 0 && was < _tuning.Strings.Length && _tuning.Strings[was] == _last.Note &&
                Math.Abs(played - _tuning.Strings[was]) * 100 <= Math.Abs(played - _tuning.Strings[str]) * 100 + KeepStringCents)
                str = was;
            note = _tuning.Strings[str];
        }
        double cents = (played - note) * 100;
        bool stays = keep && _last.InTune && _last.Note == note;
        bool inTune = Math.Abs(cents) <= (stays ? OutOfTuneCents : InTuneCents);
        if (!double.IsNaN(now) && str >= 0)
        {
            if (!inTune) _inTuneSince = double.NaN;
            else if (double.IsNaN(_inTuneSince) || _last.String != str) _inTuneSince = now;
            else if (now - _inTuneSince >= TickSeconds) _ticked[str] = true;
        }
        return new TunerReading(true, true, note, cents, frequency, str, inTune);
    }

    /// <summary>Hz of MIDI note <paramref name="note"/> at concert pitch <paramref name="a4"/>.</summary>
    public static double NoteFrequency(int note, double a4 = 440) => a4 * Math.Pow(2, (note - 69) / 12.0);

    /// <summary>Cents from <paramref name="reference"/> up to <paramref name="frequency"/>.</summary>
    public static double CentsBetween(double frequency, double reference) => 1200 * Math.Log2(frequency / reference);

    /// <summary>
    /// How far off one reading may be, in cents, from how much of the fundamental does not repeat: a fraction of a
    /// cent for a string ringing loud and clear, several cents for the attack of the pick or a string dying in the hum.
    /// </summary>
    private static double Sigma(double noise) => 0.3 + 30 * Math.Sqrt(noise) + 100 * noise;

    /// <summary>Blends a reading into the estimate, as much as it is trusted against what the estimate already knows.</summary>
    private void Steady(double cents, double sigma, double dt)
    {
        double r = sigma * sigma;
        // the pitch may have moved since the last reading: a little by itself, a lot while the readings keep
        // running ahead of the estimate on one side (a peg turning)
        double run = Math.Max(0, Math.Abs(_trend) - TrendFrom);
        _variance += (DriftCents * DriftCents + TurnCents * TurnCents * run * run) * dt;
        double spread = Math.Sqrt(_variance + r);
        double error = Math.Clamp(cents - _estimate, -3 * spread, 3 * spread); // one wild reading moves it little
        double gain = _variance / (_variance + r);
        _estimate += gain * error;
        _variance *= 1 - gain;
        _trend += (1 - Math.Exp(-dt / TrendSeconds)) * (error / spread - _trend);
    }

    private TunerReading Silence(double now, bool keepPending = false)
    {
        if (!keepPending) _pendingCount = 0;
        if (_running && now - _lastLiveAt <= DropoutSeconds) return _last; // one unclear reading: still ringing
        _inTuneSince = double.NaN;
        if (_last.HasNote && now - _lastLiveAt <= HoldSeconds) return _last with { Live = false };
        _last = TunerReading.None;
        return _last;
    }
}
