namespace CodeLooper.Midi;

public enum MidiKind
{
    NoteOff,
    NoteOn,
    PolyPressure,
    ControlChange,
    ProgramChange,
    ChannelPressure,
    PitchBend,
    SysEx,
    System,
}

/// <summary>A decoded MIDI message. Channel is 1..16 for channel messages, 0 otherwise.</summary>
public readonly record struct MidiMessage(MidiKind Kind, int Channel, int Data1, int Data2, byte[]? SysEx = null)
{
    public static MidiMessage FromShort(int raw)
    {
        int status = raw & 0xFF;
        int d1 = (raw >> 8) & 0x7F;
        int d2 = (raw >> 16) & 0x7F;
        int ch = (status & 0x0F) + 1;
        return (status & 0xF0) switch
        {
            0x80 => new MidiMessage(MidiKind.NoteOff, ch, d1, d2),
            0x90 => d2 == 0 ? new MidiMessage(MidiKind.NoteOff, ch, d1, 0) : new MidiMessage(MidiKind.NoteOn, ch, d1, d2),
            0xA0 => new MidiMessage(MidiKind.PolyPressure, ch, d1, d2),
            0xB0 => new MidiMessage(MidiKind.ControlChange, ch, d1, d2),
            0xC0 => new MidiMessage(MidiKind.ProgramChange, ch, d1, 0),
            0xD0 => new MidiMessage(MidiKind.ChannelPressure, ch, d1, 0),
            0xE0 => new MidiMessage(MidiKind.PitchBend, ch, d1, d2),
            _ => new MidiMessage(MidiKind.System, 0, status, d1),
        };
    }

    public static MidiMessage ControlChange(int channel, int cc, int value) => new(MidiKind.ControlChange, channel, cc, value);
    public static MidiMessage ProgramChange(int channel, int program) => new(MidiKind.ProgramChange, channel, program, 0);

    public int ToShort()
    {
        int ch = Math.Clamp(Channel, 1, 16) - 1;
        int status = Kind switch
        {
            MidiKind.NoteOff => 0x80 | ch,
            MidiKind.NoteOn => 0x90 | ch,
            MidiKind.PolyPressure => 0xA0 | ch,
            MidiKind.ControlChange => 0xB0 | ch,
            MidiKind.ProgramChange => 0xC0 | ch,
            MidiKind.ChannelPressure => 0xD0 | ch,
            MidiKind.PitchBend => 0xE0 | ch,
            _ => Data1 & 0xFF,
        };
        return status | ((Data1 & 0x7F) << 8) | ((Data2 & 0x7F) << 16);
    }

    public override string ToString() => Kind switch
    {
        MidiKind.ControlChange => $"CC {Data1} = {Data2} (ch {Channel})",
        MidiKind.ProgramChange => $"PC {Data1} (ch {Channel})",
        MidiKind.NoteOn => $"Note On {Data1} vel {Data2} (ch {Channel})",
        MidiKind.NoteOff => $"Note Off {Data1} (ch {Channel})",
        MidiKind.SysEx => $"SysEx [{SysEx?.Length ?? 0} bytes] {Hex(SysEx, 16)}",
        _ => $"{Kind} {Data1} {Data2} (ch {Channel})",
    };

    public static string Hex(byte[]? bytes, int max = int.MaxValue)
    {
        if (bytes is null) return string.Empty;
        int n = Math.Min(bytes.Length, max);
        var s = string.Join(' ', bytes.Take(n).Select(b => b.ToString("X2")));
        return bytes.Length > n ? s + " …" : s;
    }
}
