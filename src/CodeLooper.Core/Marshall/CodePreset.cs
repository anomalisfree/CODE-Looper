using System.Text;

namespace CodeLooper.Marshall;

/// <summary>
/// The 62-byte preset block exchanged with CODE via SysEx (message bytes 10..71).
/// Raw bytes are kept so that undocumented values round-trip unchanged.
/// </summary>
public sealed class CodePreset
{
    /// <summary>Length documented in the spec.</summary>
    public const int MinDataLength = 62;
    /// <summary>Length actually sent by CODE firmware (two undocumented bytes before the 01 02 03 04 tail).</summary>
    public const int FirmwareDataLength = 64;
    public const int NameLength = 18;

    // Offsets inside the 62-byte block (= SysEx byte number - 10).
    internal const int OffName = 0;
    internal const int OffGain = 19;
    internal const int OffBass = 20;
    internal const int OffMiddle = 21;
    internal const int OffTreble = 22;
    internal const int OffVolume = 23;
    internal const int OffPedalState = 24;
    internal const int OffPedalType = 25;
    internal const int OffPedalP1 = 26;
    internal const int OffAmpState = 30;
    internal const int OffAmpType = 31;
    internal const int OffGate = 32;
    internal const int OffModState = 33;
    internal const int OffModType = 34;
    internal const int OffModP1 = 35;
    internal const int OffDelayState = 39;
    internal const int OffDelayType = 40;
    internal const int OffDelayMsb = 41;
    internal const int OffDelayLsb = 42;
    internal const int OffDelayP2 = 43;
    internal const int OffReverbState = 46;
    internal const int OffReverbType = 47;
    internal const int OffReverbP1 = 48;
    internal const int OffPowerAmpState = 52;
    internal const int OffPowerAmpType = 53;
    internal const int OffCabState = 54;
    internal const int OffCabType = 55;
    internal const int OffResonance = 56;
    internal const int OffPresence = 57;

    private readonly byte[] _data;

    public CodePreset() : this(CreateDefault()) { }

    public CodePreset(ReadOnlySpan<byte> data)
    {
        if (data.Length < MinDataLength)
            throw new ArgumentException($"Preset data must be at least {MinDataLength} bytes, got {data.Length}.", nameof(data));
        _data = data.ToArray();
    }

    public ReadOnlySpan<byte> Data => _data;

    public int Length => _data.Length;

    public byte[] ToArray() => (byte[])_data.Clone();

    public CodePreset Clone() => new(_data);

    public string Name
    {
        get
        {
            var sb = new StringBuilder(NameLength);
            for (int i = 0; i < NameLength; i++)
            {
                byte b = _data[OffName + i];
                if (b == 0) break;
                sb.Append(b is >= 0x20 and < 0x7F ? (char)b : ' ');
            }
            return sb.ToString().TrimEnd();
        }
        set
        {
            var s = value ?? string.Empty;
            for (int i = 0; i < NameLength; i++)
            {
                char c = i < s.Length ? s[i] : ' ';
                _data[OffName + i] = (byte)(c is >= ' ' and < (char)0x7F ? c : ' ');
            }
        }
    }

    public int Gain { get => _data[OffGain]; set => _data[OffGain] = Clamp(value, 100); }
    public int Bass { get => _data[OffBass]; set => _data[OffBass] = Clamp(value, 100); }
    public int Middle { get => _data[OffMiddle]; set => _data[OffMiddle] = Clamp(value, 100); }
    public int Treble { get => _data[OffTreble]; set => _data[OffTreble] = Clamp(value, 100); }
    public int Volume { get => _data[OffVolume]; set => _data[OffVolume] = Clamp(value, 100); }
    public int GateThreshold { get => _data[OffGate]; set => _data[OffGate] = Clamp(value, 100); }
    public int Resonance { get => _data[OffResonance]; set => _data[OffResonance] = Clamp(value, 100); }
    public int Presence { get => _data[OffPresence]; set => _data[OffPresence] = Clamp(value, 100); }

    public int DelayTimeMs
    {
        get => (_data[OffDelayMsb] << 7) + _data[OffDelayLsb];
        set
        {
            int v = Math.Clamp(value, 0, CodeCC.MaxDelayMs);
            _data[OffDelayMsb] = (byte)(v >> 7);
            _data[OffDelayLsb] = (byte)(v & 0x7F);
        }
    }

    public bool IsEnabled(FxBlock block) => _data[StateOffset(block)] != 0;
    public void SetEnabled(FxBlock block, bool on) => _data[StateOffset(block)] = (byte)(on ? 1 : 0);

    public int TypeOf(FxBlock block) => _data[TypeOffset(block)];
    public void SetType(FxBlock block, int type) => _data[TypeOffset(block)] = (byte)Math.Clamp(type, 0, 127);

    /// <summary>Effect parameter 1..4 for Pedal / Modulation / Delay (2..4) / Reverb.</summary>
    public int Param(FxBlock block, int number)
    {
        int off = ParamOffset(block, number);
        return off < 0 ? 0 : _data[off];
    }

    public void SetParam(FxBlock block, int number, int value)
    {
        int off = ParamOffset(block, number);
        if (off >= 0) _data[off] = (byte)Math.Clamp(value, 0, 127);
    }

    public string TypeName(FxBlock block) => CodeCatalog.Name(CodeCatalog.TypesOf(block), TypeOf(block));

    /// <summary>
    /// Mirrors a Control Change received from (or sent to) the amp into this preset.
    /// Returns true if the CC is a documented CODE parameter.
    /// </summary>
    public bool ApplyControlChange(int cc, int value)
    {
        switch (cc)
        {
            case CodeCC.Gain: Gain = value; return true;
            case CodeCC.Treble: Treble = value; return true;
            case CodeCC.Presence: Presence = value; return true;
            case CodeCC.Resonance: Resonance = value; return true;
            case CodeCC.Bass: Bass = value; return true;
            case CodeCC.Middle: Middle = value; return true;
            case CodeCC.Volume: Volume = value; return true;
            case CodeCC.GateThreshold: GateThreshold = value; return true;
            case CodeCC.DelayTimeMsb: _data[OffDelayMsb] = (byte)Math.Clamp(value, 0, 31); return true;
            case CodeCC.DelayTimeLsb: _data[OffDelayLsb] = (byte)Math.Clamp(value, 0, 127); return true;
            case CodeCC.PedalP1: SetParam(FxBlock.Pedal, 1, value); return true;
            case CodeCC.PedalP2: SetParam(FxBlock.Pedal, 2, value); return true;
            case CodeCC.PedalP3: SetParam(FxBlock.Pedal, 3, value); return true;
            case CodeCC.PedalP4: SetParam(FxBlock.Pedal, 4, value); return true;
            case CodeCC.ModP1: SetParam(FxBlock.Modulation, 1, value); return true;
            case CodeCC.ModP2: SetParam(FxBlock.Modulation, 2, value); return true;
            case CodeCC.ModP3: SetParam(FxBlock.Modulation, 3, value); return true;
            case CodeCC.ModP4: SetParam(FxBlock.Modulation, 4, value); return true;
            case CodeCC.DelayP2: SetParam(FxBlock.Delay, 2, value); return true;
            case CodeCC.DelayP3: SetParam(FxBlock.Delay, 3, value); return true;
            case CodeCC.DelayP4: SetParam(FxBlock.Delay, 4, value); return true;
            case CodeCC.ReverbP1: SetParam(FxBlock.Reverb, 1, value); return true;
            case CodeCC.ReverbP2: SetParam(FxBlock.Reverb, 2, value); return true;
            case CodeCC.ReverbP3: SetParam(FxBlock.Reverb, 3, value); return true;
            case CodeCC.ReverbP4: SetParam(FxBlock.Reverb, 4, value); return true;
        }

        foreach (FxBlock block in Enum.GetValues<FxBlock>())
        {
            if (CodeCC.OnOffCc(block) == cc) { SetEnabled(block, value != 0); return true; }
            if (CodeCC.TypeCc(block) == cc) { SetType(block, value); return true; }
        }
        return false;
    }

    public override string ToString() => $"{Name} [{TypeName(FxBlock.Amp)}]";

    /// <summary>Bytes that hold the sound and the name (everything before the firmware tail).</summary>
    public const int SettingsLength = 58;

    /// <summary>True if name and all settings are the same (the firmware tail is not compared).</summary>
    public bool SameSettings(CodePreset other)
    {
        for (int i = 0; i < SettingsLength; i++)
            if (_data[i] != other._data[i]) return false;
        return true;
    }

    /// <summary>The names of the controls that differ from <paramref name="other"/>.</summary>
    public IReadOnlyList<string> Differences(CodePreset other)
    {
        var list = new List<string>();
        if (Name != other.Name) list.Add("Name");
        foreach (var (name, off) in Fields)
            if (_data[off] != other._data[off]) list.Add(name);
        return list;
    }

    /// <summary>Copies the firmware tail (bytes after the settings) from a preset the amp sent.</summary>
    public void CopyTailFrom(CodePreset amp)
    {
        var d = amp._data;
        for (int i = SettingsLength; i < Math.Min(_data.Length, d.Length); i++) _data[i] = d[i];
    }

    /// <summary>
    /// The same preset as a 64-byte block, the way the firmware sends it. The tail after the settings is taken
    /// from <paramref name="tailFrom"/> (a preset the amp sent), else kept, else the documented default.
    /// </summary>
    public CodePreset Normalized(CodePreset? tailFrom = null)
    {
        var d = CreateDefault();
        Array.Copy(_data, d, Math.Min(SettingsLength, _data.Length));
        if (_data.Length == FirmwareDataLength)
            Array.Copy(_data, SettingsLength, d, SettingsLength, FirmwareDataLength - SettingsLength);
        var p = new CodePreset(d);
        if (tailFrom is not null && tailFrom.Length == FirmwareDataLength) p.CopyTailFrom(tailFrom);
        return p;
    }

    /// <summary>
    /// The six bytes after the settings in a store message. The amp sends them with its live settings, and the
    /// CODE editors whose stores work send them too (stored presets come back with 03 04 01 02 03 04 instead).
    /// </summary>
    public static readonly byte[] StoreTail = [0x0C, 0x0D, 0x1A, 0x1B, 0x1C, 0x1D];

    /// <summary>The 64-byte block to send in a store message.</summary>
    public CodePreset ForStore()
    {
        var p = Normalized();
        StoreTail.CopyTo(p._data, SettingsLength);
        return p;
    }

    private static readonly (string, int)[] Fields =
    [
        ("Gain", OffGain), ("Bass", OffBass), ("Middle", OffMiddle), ("Treble", OffTreble), ("Volume", OffVolume),
        ("Pedal", OffPedalState), ("Pedal Type", OffPedalType), ("Pedal P1", OffPedalP1), ("Pedal P2", OffPedalP1 + 1),
        ("Pedal P3", OffPedalP1 + 2), ("Pedal P4", OffPedalP1 + 3),
        ("Amp", OffAmpState), ("Amp Type", OffAmpType), ("Gate", OffGate),
        ("Mod", OffModState), ("Mod Type", OffModType), ("Mod P1", OffModP1), ("Mod P2", OffModP1 + 1),
        ("Mod P3", OffModP1 + 2), ("Mod P4", OffModP1 + 3),
        ("Delay", OffDelayState), ("Delay Type", OffDelayType), ("Delay Time", OffDelayMsb), ("Delay Time", OffDelayLsb),
        ("Delay P2", OffDelayP2), ("Delay P3", OffDelayP2 + 1), ("Delay P4", OffDelayP2 + 2),
        ("Reverb", OffReverbState), ("Reverb Type", OffReverbType), ("Reverb P1", OffReverbP1), ("Reverb P2", OffReverbP1 + 1),
        ("Reverb P3", OffReverbP1 + 2), ("Reverb P4", OffReverbP1 + 3),
        ("Power Amp", OffPowerAmpState), ("Power Amp Type", OffPowerAmpType), ("Cab", OffCabState), ("Cab Type", OffCabType),
        ("Resonance", OffResonance), ("Presence", OffPresence),
    ];

    private static int StateOffset(FxBlock block) => block switch
    {
        FxBlock.Pedal => OffPedalState,
        FxBlock.Amp => OffAmpState,
        FxBlock.Modulation => OffModState,
        FxBlock.Delay => OffDelayState,
        FxBlock.Reverb => OffReverbState,
        FxBlock.PowerAmp => OffPowerAmpState,
        FxBlock.Cabinet => OffCabState,
        _ => throw new ArgumentOutOfRangeException(nameof(block)),
    };

    private static int TypeOffset(FxBlock block) => block switch
    {
        FxBlock.Pedal => OffPedalType,
        FxBlock.Amp => OffAmpType,
        FxBlock.Modulation => OffModType,
        FxBlock.Delay => OffDelayType,
        FxBlock.Reverb => OffReverbType,
        FxBlock.PowerAmp => OffPowerAmpType,
        FxBlock.Cabinet => OffCabType,
        _ => throw new ArgumentOutOfRangeException(nameof(block)),
    };

    private static int ParamOffset(FxBlock block, int number)
    {
        if (number is < 1 or > 4) return -1;
        return block switch
        {
            FxBlock.Pedal => OffPedalP1 + number - 1,
            FxBlock.Modulation => OffModP1 + number - 1,
            FxBlock.Delay => number == 1 ? -1 : OffDelayP2 + number - 2,
            FxBlock.Reverb => OffReverbP1 + number - 1,
            _ => -1,
        };
    }

    private static byte Clamp(int v, int max) => (byte)Math.Clamp(v, 0, max);

    private static byte[] CreateDefault()
    {
        var d = new byte[FirmwareDataLength];
        for (int i = 0; i < NameLength; i++) d[i] = (byte)' ';
        d[^4] = 1; d[^3] = 2; d[^2] = 3; d[^1] = 4;
        return d;
    }
}
