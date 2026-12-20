using CodeLooper.Analysis;
using Xunit.Abstractions;
using static CodeLooper.Tests.GuitarThroughTheCode;

namespace CodeLooper.Tests;

/// <summary>
/// The tuner on a synthetic guitar played through the CODE (<see cref="GuitarThroughTheCode"/>), read the way the tuner
/// window reads it, 60 (or on a busy computer 30) times a second. On a real one the needle was hard to settle: the low E
/// read as a D an octave up, a hard pick's glide was called in tune on its way through, the first reading of a note was
/// thrown by the pick, and a finger stopping the string before the next pick sent the needle sharp.
/// </summary>
public class TunerThroughTheCodeTests
{
    private readonly ITestOutputHelper _out;
    public TunerThroughTheCodeTests(ITestOutputHelper output) => _out = output;

    private sealed record Shown(double At, int Playing, double Truth, TunerReading Reading);

    private static List<Shown> Read(float[] x, int[] playing, double[] truth, int perSecond)
    {
        var tuner = new Tuner(Fs) { Tuning = GuitarTuning.Standard };
        var shown = new List<Shown>();
        for (int end = tuner.FrameLength; end <= x.Length; end += Fs / perSecond)
        {
            double at = end / (double)Fs;
            shown.Add(new(at, playing[end - 1], truth[end - 1], tuner.Update(x.AsSpan(end - tuner.FrameLength, tuner.FrameLength), at, Gate)));
        }
        return shown;
    }

    private static int NoteOf(Pick p) => GuitarTuning.Standard.Strings[p.String];

    /// <summary>The readings while <paramref name="picks"/>[k] sounds (not yet stopped), with its end and when it is stopped.</summary>
    private static (double End, double Stop, List<Shown> Sounding) During(List<Pick> picks, int k, List<Shown> shown, double seconds)
    {
        var p = picks[k];
        double end = k + 1 < picks.Count ? picks[k + 1].At : seconds;
        double stop = double.IsNaN(p.StopAfter) ? end : p.At + p.StopAfter;
        return (end, stop, shown.Where(s => s.At >= p.At && s.At < stop && s.Playing == p.String).ToList());
    }

    /// <summary>One string tuned up: picked again every 1.3…1.9 s, stopped by a finger just before, the peg turned in between.</summary>
    private static List<Pick> Tuning(int str, double stopTau)
    {
        double[] at = [0.5, 2.3, 3.6, 5.5, 6.8, 8.4];
        double[] cents = [-14, -7, -3, 1.5, 0.4, 0];
        var glide = HardGlides[str];
        var picks = new List<Pick>();
        for (int k = 0; k < at.Length; k++)
        {
            double next = k + 1 < at.Length ? at[k + 1] : 10.5;
            picks.Add(new Pick(str, at[k], cents[k], glide.Glide * (0.6 + 0.2 * (k % 3)), glide.Tau,
                               StopAfter: next - at[k] - (stopTau > 0.02 ? 0.15 : 0.06), Seed: 10 * str + k, StopTau: stopTau));
        }
        return picks;
    }

    /// <summary>Strings picked one after another, every 0.6…1.1 s, half of them stopped by a finger first.</summary>
    private static (List<Pick> Picks, double Seconds) AcrossTheStrings(int seed)
    {
        var rnd = new Random(seed);
        var picks = new List<Pick>();
        double t = 0.5;
        for (int k = 0; k < 24; k++)
        {
            int s = rnd.Next(6);
            double gap = 0.6 + 0.5 * rnd.NextDouble();
            var glide = HardGlides[s];
            picks.Add(new Pick(s, t, glide.Cents + rnd.Next(-4, 5), glide.Glide * (0.5 + rnd.NextDouble()), glide.Tau,
                               StopAfter: rnd.Next(2) == 0 ? gap - 0.06 : double.NaN, Seed: 100 * seed + k));
            t += gap;
        }
        return (picks, t + 2);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    public void A_low_E_through_the_cabinet_reads_E_and_not_its_octave(int perSecond)
    {
        // the cabinet leaves the low E's fundamental under its octave, and it dies first: the detector by itself soon
        // hears E3, which the tuner used to show as "D3 +200" for the whole ring
        var e = HardGlides[0];
        List<Pick> picks = [new(0, 0.3, e.Cents, e.Glide, e.Tau, Seed: 1), new(0, 5.3, e.Cents, e.Glide * 0.15, e.Tau, Level: 0.3, Jitter: 2, Seed: 2)];
        var (x, playing, truth) = Play(10.3, picks);
        var detector = new PitchDetector(Fs);
        int octave = 0, all = 0;
        for (int end = detector.FrameLength; end <= x.Length; end += Fs / 30)
        {
            var raw = detector.Detect(x.AsSpan(end - detector.FrameLength, detector.FrameLength));
            if (!raw.HasPitch || raw.Peak < Gate) continue;
            all++;
            if (raw.Frequency > 150) octave++;
        }
        _out.WriteLine($"the detector by itself: {octave} of {all} readings an octave up");
        Assert.True(octave > all / 4, "the model guitar no longer fools the detector: the test proves nothing");

        var shown = Read(x, playing, truth, perSecond);
        var live = shown.Where(s => s.Reading.HasNote && s.Reading.Live).ToList();
        Assert.All(live, s => Assert.True(s.Reading.Note == 40, $"{s.At:0.00} s: {NoteNames.WithOctave(s.Reading.Note)} {s.Reading.Cents:+0;-0}"));
        foreach (var p in picks)
        {
            // and it keeps reading while the string sounds
            var ring = shown.Where(s => s.At >= p.At + 0.3 && s.At < p.At + 3).ToList();
            double reading = ring.Count(s => s.Reading.HasNote && s.Reading.Live) / (double)ring.Count;
            _out.WriteLine($"picked at {p.At} s: reading {reading:P0} of its first 3 s");
            Assert.True(reading > 0.9, $"picked at {p.At} s: reads only {reading:P0} of the time");
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    public void A_hard_pick_glides_down_and_the_needle_follows_without_calling_it_in_tune(int perSecond)
    {
        // every string in tune once settled, picked hard: up to 30 cents sharp at first, gliding down over a second
        // or two (the G rises instead)
        var picks = Enumerable.Range(0, 6).Select(s => new Pick(s, 0.5 + 4 * s, 0, HardGlides[s].Glide, HardGlides[s].Tau, Seed: 70 + s)).ToList();
        var (x, playing, truth) = Play(24.5, picks);
        var shown = Read(x, playing, truth, perSecond);
        for (int k = 0; k < picks.Count; k++)
        {
            var p = picks[k];
            var (_, _, sounding) = During(picks, k, shown, 24.5);
            var own = sounding.Where(s => s.Reading.HasNote && s.Reading.Live && s.Reading.Note == NoteOf(p)).ToList();
            // the string before it may stay on, greyed, for a moment; from 0.4 s on this one is named, as long as it is heard
            Assert.All(sounding.Where(s => s.At >= p.At + 0.15 && s.Reading.HasNote && s.Reading.Live), s => Assert.True(s.Reading.Note == NoteOf(p),
                $"string {6 - p.String} at {s.At:0.00} s: {NoteNames.WithOctave(s.Reading.Note)}"));
            Assert.All(sounding.Where(s => s.At >= p.At + 0.4 && s.At < p.At + 1.5), s => Assert.True(s.Reading.HasNote && s.Reading.Live && s.Reading.Note == NoteOf(p),
                $"string {6 - p.String} at {s.At:0.00} s: {(s.Reading.HasNote ? NoteNames.WithOctave(s.Reading.Note) : "nothing")}"));
            double off = own.Where(s => s.At >= p.At + 0.35).Max(s => Math.Abs(s.Reading.Cents - s.Truth));
            _out.WriteLine($"string {6 - p.String}: off by up to {off:0.0} cents after 0.35 s");
            Assert.True(off < 4, $"string {6 - p.String}: off by {off:0.0} cents");
            Assert.All(own.Where(s => Math.Abs(s.Truth) > 4), s => Assert.False(s.Reading.InTune, $"string {6 - p.String} called in tune at {s.Truth:+0.0;-0.0} cents"));
            Assert.Contains(own, s => s.Reading.InTune);
        }
    }

    [Theory]
    [InlineData(0, 0.012, 30)]
    [InlineData(0, 0.012, 60)]
    [InlineData(1, 0.012, 60)]
    [InlineData(3, 0.012, 60)]
    [InlineData(0, 0.05, 60)]
    [InlineData(2, 0.05, 30)]
    [InlineData(4, 0.05, 60)]
    public void A_string_tuned_up_and_picked_again_is_followed_and_its_stops_do_not_throw_the_needle(int str, double stopTau, int perSecond)
    {
        var picks = Tuning(str, stopTau);
        var (x, playing, truth) = Play(10.5, picks);
        var shown = Read(x, playing, truth, perSecond);
        double worstLate = 0, worstOff = 0, worstJump = 0;
        for (int k = 0; k < picks.Count; k++)
        {
            var p = picks[k];
            var (end, stop, sounding) = During(picks, k, shown, 10.5);
            var own = sounding.Where(s => s.Reading.HasNote && s.Reading.Live && s.Reading.Note == NoteOf(p)).ToList();

            // the needle reaches the string's new pitch soon after the pick, and stays with it
            var near = own.FirstOrDefault(s => Math.Abs(s.Reading.Cents - s.Truth) <= 3);
            double late = near is null ? double.PositiveInfinity : near.At - p.At;
            double off = own.Where(s => s.At >= p.At + 0.5).Select(s => Math.Abs(s.Reading.Cents - s.Truth)).DefaultIfEmpty(0).Max();
            worstLate = Math.Max(worstLate, late);
            worstOff = Math.Max(worstOff, off);

            // stopped by a finger: the needle stays where the string was, until the next pick has settled
            if (k + 1 < picks.Count)
            {
                double before = truth[(int)(stop * Fs) - 1];
                double jump = shown.Where(s => s.At >= stop && s.At < end + 0.12 && s.Reading.HasNote && s.Reading.Note == NoteOf(p))
                                   .Select(s => Math.Abs(s.Reading.Cents - before)).DefaultIfEmpty(0).Max();
                worstJump = Math.Max(worstJump, jump);
            }
        }
        _out.WriteLine($"string {6 - str}, stops of {stopTau * 1000:0} ms: on pitch {worstLate:0.00} s after the pick, then off by up to {worstOff:0.0} cents; stops move it {worstJump:0.0} cents");
        Assert.True(worstLate <= 0.5, $"{worstLate:0.00} s to reach the pitch");
        Assert.True(worstOff < 4, $"off by {worstOff:0.0} cents");
        Assert.True(worstJump < 4, $"a stop moves the needle {worstJump:0.0} cents");
    }

    [Theory]
    [InlineData(5, 30)]
    [InlineData(5, 60)]
    [InlineData(6, 60)]
    [InlineData(7, 60)]
    public void Across_the_strings_each_note_is_named_right_and_starts_without_a_flick(int seed, int perSecond)
    {
        var (picks, seconds) = AcrossTheStrings(seed);
        var (x, playing, truth) = Play(seconds, picks);
        var shown = Read(x, playing, truth, perSecond);
        double worstFirst = 0, worstOff = 0;
        int wrong = 0, falseTicks = 0;
        for (int k = 0; k < picks.Count; k++)
        {
            var p = picks[k];
            var (_, _, sounding) = During(picks, k, shown, seconds);
            var live = sounding.Where(s => s.At >= p.At + 0.15 && s.Reading.HasNote && s.Reading.Live).ToList();
            wrong += live.Count(s => s.Reading.Note != NoteOf(p));
            var own = sounding.Where(s => s.Reading.HasNote && s.Reading.Live && s.Reading.Note == NoteOf(p)).ToList();
            falseTicks += own.Count(s => s.Reading.InTune && Math.Abs(s.Truth) > 4);
            worstOff = Math.Max(worstOff, own.Where(s => s.At >= p.At + 0.35).Select(s => Math.Abs(s.Reading.Cents - s.Truth)).DefaultIfEmpty(0).Max());

            // the first reading of a new note is already close: a pick wanders a few cents for a moment, the needle does not
            // jump there and back (picked again, the string keeps the pitch it had until the pick has passed)
            if (k > 0 && picks[k - 1].String != p.String && own.Count > 0)
            {
                double first = Math.Abs(own[0].Reading.Cents - own[0].Truth);
                if (first >= 8) _out.WriteLine($"  string {6 - p.String} picked at {p.At:0.00} s: first shown at {own[0].At:0.000} s {own[0].Reading.Cents:+0.0;-0.0} against {own[0].Truth:+0.0;-0.0}");
                worstFirst = Math.Max(worstFirst, first);
            }
        }
        _out.WriteLine($"seed {seed}: {wrong} wrong notes, the first reading of a note off by up to {worstFirst:0.0} cents, later {worstOff:0.0}; {falseTicks} false ticks");
        Assert.Equal(0, wrong);
        Assert.Equal(0, falseTicks);
        Assert.True(worstFirst < 8, $"the first reading of a note is off by {worstFirst:0.0} cents");
        Assert.True(worstOff < 5, $"off by {worstOff:0.0} cents");
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    public void The_high_E_is_not_taken_an_octave_down_when_its_pick_sets_the_low_E_ringing(int perSecond)
    {
        // a pick on the high E jolts the low E into sounding for a moment, mostly its octave, E3, an octave under the high E
        var picks = Enumerable.Range(0, 8).Select(k => new Pick(5, 0.4 + 1.2 * k, -1 + (k % 3), HardGlides[5].Glide * (0.5 + 0.25 * (k % 3)), HardGlides[5].Tau,
                                                                Level: k % 2 == 0 ? 1 : 0.4, StopAfter: k % 2 == 0 ? double.NaN : 1.1, Seed: 30 + k)).ToList();
        var (x, playing, truth) = Play(10.4, picks, sympathetic: 0.03);
        var shown = Read(x, playing, truth, perSecond);
        Assert.All(shown.Where(s => s.Reading.HasNote && s.Reading.Live), s => Assert.Equal(64, s.Reading.Note));
    }
}
