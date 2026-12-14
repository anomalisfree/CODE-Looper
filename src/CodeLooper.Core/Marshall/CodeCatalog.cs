namespace CodeLooper.Marshall;

/// <summary>
/// Model / effect names from the official "CODE MIDI PC &amp; CC Specification" (CATS-00238-v2).
/// </summary>
public static class CodeCatalog
{
    public const int PresetCount = 100;

    public static readonly string[] AmpTypes =
    [
        "JTM45", "CL DSL", "CL American", "CL JVM", "Acoustic", "Bluesbreaker", "Plexi",
        "CR American", "JCM800", "50's British", "OD JVM", "OD DSL", "OD American",
        "OD Silver Jubilee", "Natural",
    ];

    public static readonly string[] PowerAmpTypes =
        ["Classic Marshall", "Vintage Marshall", "British Class A", "American Class A/B"];

    public static readonly string[] CabinetTypes =
        ["1936", "1936A", "1912", "1974CX", "1960", "1960V", "1960X", "1960AHW"];

    public static readonly string[] PedalTypes = ["Distortion", "Auto Wah", "Pitch Shifter", "Compressor"];
    public static readonly string[] ModulationTypes = ["Chorus", "Flanger", "Phaser", "Tremolo"];
    public static readonly string[] DelayTypes = ["Studio", "Vintage", "Multi", "Reverse"];
    public static readonly string[] ReverbTypes = ["Room", "Hall", "Spring", "Stadium"];

    public static string Name(string[] table, int index) =>
        index >= 0 && index < table.Length ? table[index] : $"#{index}";

    public static string BlockName(FxBlock block) => block switch
    {
        FxBlock.Pedal => "Pedal",
        FxBlock.Amp => "Amp",
        FxBlock.Modulation => "Mod",
        FxBlock.Delay => "Delay",
        FxBlock.Reverb => "Reverb",
        FxBlock.PowerAmp => "Power Amp",
        FxBlock.Cabinet => "Cab",
        _ => block.ToString(),
    };

    public static string[] TypesOf(FxBlock block) => block switch
    {
        FxBlock.Pedal => PedalTypes,
        FxBlock.Amp => AmpTypes,
        FxBlock.Modulation => ModulationTypes,
        FxBlock.Delay => DelayTypes,
        FxBlock.Reverb => ReverbTypes,
        FxBlock.PowerAmp => PowerAmpTypes,
        FxBlock.Cabinet => CabinetTypes,
        _ => [],
    };
}

public enum FxBlock
{
    Pedal,
    Amp,
    Modulation,
    Delay,
    Reverb,
    PowerAmp,
    Cabinet,
}

/// <summary>
/// Control Change numbers of the CODE implementation chart, plus the four panel controls the chart leaves out
/// (Gain, Treble, Presence, Resonance), at the numbers the CODE editors use. Whether the amp follows those
/// four is checked by reading its settings back (<see cref="CodeAmp"/>).
/// </summary>
public static class CodeCC
{
    public const int Resonance = 66; // not in the chart
    public const int Presence = 67;  // not in the chart
    public const int Gain = 70;      // not in the chart
    public const int Bass = 71;
    public const int Middle = 72;
    public const int Treble = 73;    // not in the chart
    public const int Volume = 74;

    public const int PedalOn = 75;
    public const int PedalType = 76;
    public const int PedalP1 = 77;
    public const int PedalP2 = 78;
    public const int PedalP3 = 79;
    public const int PedalP4 = 80;

    public const int AmpOn = 81;
    public const int AmpType = 82;
    public const int GateThreshold = 83;

    public const int ModOn = 85;
    public const int ModType = 86;
    public const int ModP1 = 87;
    public const int ModP2 = 89;
    public const int ModP3 = 90;
    public const int ModP4 = 102;

    public const int DelayOn = 103;
    public const int DelayType = 104;
    public const int DelayTimeMsb = 31;
    public const int DelayTimeLsb = 63;
    public const int DelayP2 = 105;
    public const int DelayP3 = 106;
    public const int DelayP4 = 107;

    public const int ReverbOn = 108;
    public const int ReverbType = 109;
    public const int ReverbP1 = 110;
    public const int ReverbP2 = 111;
    public const int ReverbP3 = 112;
    public const int ReverbP4 = 113;

    public const int PowerAmpOn = 114;
    public const int PowerAmpType = 115;
    public const int CabinetOn = 116;
    public const int CabinetType = 117;

    public const int MaxDelayMs = 4000;

    public static int OnOffCc(FxBlock block) => block switch
    {
        FxBlock.Pedal => PedalOn,
        FxBlock.Amp => AmpOn,
        FxBlock.Modulation => ModOn,
        FxBlock.Delay => DelayOn,
        FxBlock.Reverb => ReverbOn,
        FxBlock.PowerAmp => PowerAmpOn,
        FxBlock.Cabinet => CabinetOn,
        _ => throw new ArgumentOutOfRangeException(nameof(block)),
    };

    public static int TypeCc(FxBlock block) => block switch
    {
        FxBlock.Pedal => PedalType,
        FxBlock.Amp => AmpType,
        FxBlock.Modulation => ModType,
        FxBlock.Delay => DelayType,
        FxBlock.Reverb => ReverbType,
        FxBlock.PowerAmp => PowerAmpType,
        FxBlock.Cabinet => CabinetType,
        _ => throw new ArgumentOutOfRangeException(nameof(block)),
    };

    /// <summary>Returns the FX block whose on/off switch is the given CC, or null.</summary>
    public static FxBlock? BlockForOnOffCc(int cc) => cc switch
    {
        PedalOn => FxBlock.Pedal,
        AmpOn => FxBlock.Amp,
        ModOn => FxBlock.Modulation,
        DelayOn => FxBlock.Delay,
        ReverbOn => FxBlock.Reverb,
        PowerAmpOn => FxBlock.PowerAmp,
        CabinetOn => FxBlock.Cabinet,
        _ => null,
    };

    public static string Describe(int cc) => cc switch
    {
        Resonance => "Resonance",
        Presence => "Presence",
        Gain => "Gain",
        Treble => "Treble",
        Bass => "Bass",
        Middle => "Middle",
        Volume => "Volume",
        PedalOn => "Pedal On/Off",
        PedalType => "Pedal Type",
        PedalP1 => "Pedal P1",
        PedalP2 => "Pedal P2",
        PedalP3 => "Pedal P3",
        PedalP4 => "Pedal P4",
        AmpOn => "Amp On/Off",
        AmpType => "Amp Type",
        GateThreshold => "Gate",
        ModOn => "Mod On/Off",
        ModType => "Mod Type",
        ModP1 => "Mod P1",
        ModP2 => "Mod P2",
        ModP3 => "Mod P3",
        ModP4 => "Mod P4",
        DelayOn => "Delay On/Off",
        DelayType => "Delay Type",
        DelayTimeMsb => "Delay Time MSB",
        DelayTimeLsb => "Delay Time LSB",
        DelayP2 => "Delay P2",
        DelayP3 => "Delay P3",
        DelayP4 => "Delay P4",
        ReverbOn => "Reverb On/Off",
        ReverbType => "Reverb Type",
        ReverbP1 => "Reverb P1",
        ReverbP2 => "Reverb P2",
        ReverbP3 => "Reverb P3",
        ReverbP4 => "Reverb P4",
        PowerAmpOn => "Power Amp On/Off",
        PowerAmpType => "Power Amp Type",
        CabinetOn => "Cab On/Off",
        CabinetType => "Cab Type",
        _ => $"CC {cc}",
    };
}
