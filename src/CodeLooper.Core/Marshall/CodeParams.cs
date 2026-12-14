using CodeLooper.Localization;

namespace CodeLooper.Marshall;

/// <summary>
/// One effect parameter as the CODE shows it: a knob (raw 0..100, shown with an offset and unit) or a choice
/// between modes (raw = index).
/// </summary>
public sealed record ParamSpec(string Name, int Max = 100, int Offset = 0, string Unit = "", string[]? Choices = null,
                               string? Hint = null)
{
    /// <summary>The hint in the chosen language (<see cref="Hint"/> is its text key).</summary>
    public string? HintText => Hint is null ? null : L.T(Hint);

    public bool IsChoice => Choices is not null;

    public string Format(int raw)
    {
        if (Choices is not null) return raw >= 0 && raw < Choices.Length ? Choices[raw] : $"#{raw}";
        int v = raw + Offset;
        string sign = Offset != 0 && v > 0 ? "+" : "";
        return $"{sign}{v}{Unit}";
    }
}

/// <summary>Parameter names of every CODE effect type (P1..P4), as on the amp and in the CODE editors.</summary>
public static class CodeParams
{
    /// <summary>Delay time is P1 of every delay type; it is in milliseconds (two bytes), not a 0..100 knob.</summary>
    public static readonly ParamSpec DelayTime = new("Time", CodeCC.MaxDelayMs, Unit: " ms", Hint: "hint.delayTime");

    private static readonly ParamSpec Level = new("Level", Hint: "hint.level");

    private static readonly ParamSpec[][] Pedal =
    [
        [new("Mode", 2, Choices: ["GUV", "ODR", "DIS"], Hint: "hint.distMode"),
         new("Drive", Hint: "hint.drive"), new("Tone", Hint: "hint.tone"), Level],
        [new("Mode", 1, Choices: ["ENV", "LFO"], Hint: "hint.wahMode"),
         new("Frequency", Hint: "hint.filterFreq"), new("Sensitivity", Hint: "hint.sensitivity"), new("Resonance", Hint: "hint.filterRes")],
        [new("Semitone", 24, -12, " st", Hint: "hint.semitone"), new("Fine", 100, -50, " c", Hint: "hint.fine"),
         new("Regeneration", Hint: "hint.pitchRegen"), new("Mix", Hint: "hint.pitchMix")],
        [new("Tone", Hint: "hint.tone"), new("Ratio", Hint: "hint.ratio"), new("Compression", Hint: "hint.compression"), Level],
    ];

    private static readonly ParamSpec Speed = new("Speed", Hint: "hint.speed");
    private static readonly ParamSpec Depth = new("Depth", Hint: "hint.depth");
    private static readonly ParamSpec Regen = new("Regeneration", Hint: "hint.modFeedback");

    private static readonly ParamSpec[][] Modulation =
    [
        [new("Mode", 1, Choices: ["CLS", "VIB"], Hint: "hint.chorusMode"), Speed, Depth, new("Tone", Hint: "hint.tone")],
        [new("Mode", 1, Choices: ["JET", "MET"], Hint: "hint.flangerMode"), Speed, Depth, Regen],
        [new("Mode", 1, Choices: ["CLS", "VBE"], Hint: "hint.phaserMode"), Speed, Depth, Regen],
        [new("Mode", 1, Choices: ["VLV", "SQR"], Hint: "hint.tremoloMode"), Speed, Depth,
         new("Skew", 100, -50, Hint: "hint.skew")],
    ];

    private static readonly ParamSpec Feedback = new("Feedback", Hint: "hint.feedback");

    private static readonly ParamSpec[][] Delay =
    [
        [DelayTime, Feedback, new("Frequency", Hint: "hint.repeatsTone"), Level],
        [DelayTime, Feedback, new("Age", Hint: "hint.age"), Level],
        [DelayTime, Feedback, new("Tap Pattern", 3, Choices: ["1", "2", "3", "4"], Hint: "hint.tapPattern"), Level],
        [DelayTime, Feedback, new("Frequency", Hint: "hint.repeatsTone"), new("Mix", Hint: "hint.delayMix")],
    ];

    private static readonly ParamSpec[] Reverb =
        [new("Decay", Hint: "hint.decay"), new("Pre-delay", Hint: "hint.predelay"), new("Tone", Hint: "hint.tone"), Level];

    /// <summary>P1..P4 of the given block and type (empty for blocks without parameters).</summary>
    public static IReadOnlyList<ParamSpec> Of(FxBlock block, int type) => block switch
    {
        FxBlock.Pedal => Pedal[Math.Clamp(type, 0, Pedal.Length - 1)],
        FxBlock.Modulation => Modulation[Math.Clamp(type, 0, Modulation.Length - 1)],
        FxBlock.Delay => Delay[Math.Clamp(type, 0, Delay.Length - 1)],
        FxBlock.Reverb => Reverb,
        _ => [],
    };

    /// <summary>The CC that sets P1..P4 of a block (delay P1 is the time: see <see cref="CodeAmp.SetDelayTimeMs"/>).</summary>
    public static int ParamCc(FxBlock block, int number) => (block, number) switch
    {
        (FxBlock.Pedal, 1) => CodeCC.PedalP1,
        (FxBlock.Pedal, 2) => CodeCC.PedalP2,
        (FxBlock.Pedal, 3) => CodeCC.PedalP3,
        (FxBlock.Pedal, 4) => CodeCC.PedalP4,
        (FxBlock.Modulation, 1) => CodeCC.ModP1,
        (FxBlock.Modulation, 2) => CodeCC.ModP2,
        (FxBlock.Modulation, 3) => CodeCC.ModP3,
        (FxBlock.Modulation, 4) => CodeCC.ModP4,
        (FxBlock.Delay, 2) => CodeCC.DelayP2,
        (FxBlock.Delay, 3) => CodeCC.DelayP3,
        (FxBlock.Delay, 4) => CodeCC.DelayP4,
        (FxBlock.Reverb, 1) => CodeCC.ReverbP1,
        (FxBlock.Reverb, 2) => CodeCC.ReverbP2,
        (FxBlock.Reverb, 3) => CodeCC.ReverbP3,
        (FxBlock.Reverb, 4) => CodeCC.ReverbP4,
        _ => -1,
    };

    /// <summary>Description of a block in the chosen language, for tooltips.</summary>
    public static string Describe(FxBlock block) => block switch
    {
        FxBlock.Pedal => L.T("block.pedal"),
        FxBlock.Amp => L.T("block.amp"),
        FxBlock.Modulation => L.T("block.mod"),
        FxBlock.Delay => L.T("block.delay"),
        FxBlock.Reverb => L.T("block.reverb"),
        FxBlock.PowerAmp => L.T("block.power"),
        FxBlock.Cabinet => L.T("block.cab"),
        _ => "",
    };
}
