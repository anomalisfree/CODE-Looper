namespace CodeLooper.Marshall;

/// <summary>
/// Builds and parses CODE manufacturer SysEx messages.
/// <para>
/// Verified against a CODE 50 (family 0x30, model 0x10): the location bytes are the reverse of the
/// overview table in spec CATS-00238-v2. <c>0x72 01 nn</c> returns stored preset nn, and
/// <c>0x73 01 xx</c> returns the live settings with the active preset number in byte 9.
/// Replies carry 64 data bytes (the spec says 62).
/// </para>
/// <para>
/// Live changes go through PC/CC messages only. The one SysEx write is <see cref="StorePreset"/>
/// (<c>0x72 02 nn</c> + data, then a Program Change to nn, as the CODE editors commit a write). It is sent
/// only on an explicit store by the player, after the slot has been backed up, and the slot is read back
/// to check what the amp kept (<see cref="CodeAmp.StorePresetAsync"/>).
/// </para>
/// </summary>
public static class CodeSysEx
{
    public const byte Start = 0xF0;
    public const byte End = 0xF7;
    /// <summary>Stored preset slot (observed behaviour).</summary>
    public const byte LocationPreset = 0x72;
    /// <summary>Live / current settings (observed behaviour).</summary>
    public const byte LocationCurrent = 0x73;
    public const byte CmdRecall = 0x01;
    public const byte CmdSet = 0x02;
    public const byte CmdData = 0x03;

    private static readonly byte[] ManufacturerId = [0x00, 0x21, 0x15];
    private const byte GlobalId = 0x7F;

    /// <summary>Asks CODE to send back its live settings; the reply carries the active preset number.</summary>
    public static byte[] RecallCurrentSettings() => Build(LocationCurrent, CmdRecall, 0, null);

    /// <summary>Asks CODE to send back stored preset <paramref name="preset"/> (0..99).</summary>
    public static byte[] RecallPreset(int preset) => Build(LocationPreset, CmdRecall, CheckPreset(preset), null);

    /// <summary>
    /// Writes <paramref name="data"/> into stored preset slot <paramref name="preset"/> (0..99). Persistent: it
    /// replaces what the slot held. Must be followed by a Program Change to the slot.
    /// </summary>
    public static byte[] StorePreset(int preset, CodePreset data)
    {
        if (data.Length != CodePreset.FirmwareDataLength)
            throw new ArgumentException($"A stored preset must be {CodePreset.FirmwareDataLength} bytes.", nameof(data));
        return Build(LocationPreset, CmdSet, CheckPreset(preset), data);
    }

    public static bool IsCodeSysEx(ReadOnlySpan<byte> msg)
    {
        msg = Normalize(msg);
        return msg.Length >= 10 && msg[0] == Start
            && msg[1] == ManufacturerId[0] && msg[2] == ManufacturerId[1] && msg[3] == ManufacturerId[2];
    }

    /// <summary>
    /// Parses a data reply (command 0x03). Accepts the message with or without trailing bytes after F7.
    /// </summary>
    public static bool TryParseData(ReadOnlySpan<byte> msg, out CodeSysExReply reply) => TryParse(msg, false, out reply);

    /// <summary>Parses a data reply or a store / set message (as found in .syx preset files).</summary>
    public static bool TryParsePresetMessage(ReadOnlySpan<byte> msg, out CodeSysExReply reply) => TryParse(msg, true, out reply);

    /// <summary>Splits a .syx file into its F0..F7 messages.</summary>
    public static IEnumerable<byte[]> SplitMessages(byte[] bytes)
    {
        int start = -1;
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == Start) start = i;
            else if (bytes[i] == End && start >= 0)
            {
                yield return bytes[start..(i + 1)];
                start = -1;
            }
        }
    }

    private static bool TryParse(ReadOnlySpan<byte> msg, bool acceptSet, out CodeSysExReply reply)
    {
        reply = default;
        msg = Normalize(msg);
        if (!IsCodeSysEx(msg)) return false;
        byte location = msg[7];
        byte command = msg[8];
        bool commandOk = command == CmdData || (acceptSet && command == CmdSet);
        if (!commandOk || (location != LocationCurrent && location != LocationPreset)) return false;
        int end = msg.Slice(10).IndexOf(End);
        if (end < 0) end = msg.Length - 10;           // driver stripped F7
        if (end < CodePreset.MinDataLength) return false; // truncated message
        var data = msg.Slice(10, end);
        reply = new CodeSysExReply(
            location == LocationCurrent,
            msg[9],
            new CodePreset(data),
            msg[4], msg[5], msg[6]);
        return true;
    }

    private static ReadOnlySpan<byte> Normalize(ReadOnlySpan<byte> msg)
    {
        // Some drivers deliver the buffer without the leading F0; restore a consistent view.
        if (msg.Length > 0 && msg[0] != Start && msg.Length >= 3 && msg[0] == 0x00 && msg[1] == 0x21 && msg[2] == 0x15)
        {
            var copy = new byte[msg.Length + 1];
            copy[0] = Start;
            msg.CopyTo(copy.AsSpan(1));
            return copy;
        }
        return msg;
    }

    private static byte[] Build(byte location, byte command, byte preset, CodePreset? data)
    {
        int len = 10 + (data?.Length ?? 0) + 1;
        var m = new byte[len];
        m[0] = Start;
        m[1] = ManufacturerId[0];
        m[2] = ManufacturerId[1];
        m[3] = ManufacturerId[2];
        m[4] = GlobalId;
        m[5] = GlobalId;
        m[6] = GlobalId;
        m[7] = location;
        m[8] = command;
        m[9] = preset;
        if (data is not null)
        {
            var src = data.Data;
            for (int i = 0; i < src.Length; i++)
                m[10 + i] = (byte)(src[i] & 0x7F); // SysEx data bytes must be 7-bit
        }
        m[^1] = End;
        return m;
    }

    private static byte CheckPreset(int preset)
    {
        if (preset is < 0 or >= CodeCatalog.PresetCount)
            throw new ArgumentOutOfRangeException(nameof(preset), "CODE presets are 0..99.");
        return (byte)preset;
    }
}

public readonly record struct CodeSysExReply(
    bool IsCurrentSettings,
    int PresetNumber,
    CodePreset Preset,
    byte FamilyId,
    byte ModelId,
    byte DeviceId);
