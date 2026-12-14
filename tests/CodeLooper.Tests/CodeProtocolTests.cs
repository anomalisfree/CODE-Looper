using CodeLooper.Marshall;
using CodeLooper.Midi;

namespace CodeLooper.Tests;

public class CodeProtocolTests
{
    // Live-settings reply captured from a CODE 50 (preset 30 "DSL Clean" active).
    private const string CurrentReply =
        "F0 00 21 15 30 10 03 73 03 1D 44 53 4C 20 43 6C 65 61 6E 20 20 20 20 20 20 20 20 20 00 23 3E 22 52 07 00 00 2D 38 3F 30 01 01 19 00 01 15 34 00 47 00 00 07 68 14 64 32 00 00 30 26 2B 25 01 00 01 06 0A 0B 0C 0D 1A 1B 1C 1D F7";

    // Stored preset 1 ("JTM Chill") reply.
    private const string PresetReply =
        "F0 00 21 15 30 10 03 72 03 00 4A 54 4D 20 43 68 69 6C 6C 20 20 20 20 20 20 20 20 20 00 12 33 35 1D 64 00 01 00 64 1F 32 01 00 18 00 03 33 2A 00 00 00 00 03 74 41 00 30 01 01 2B 0A 25 2F 01 01 01 02 20 16 03 04 01 02 03 04 F7";

    private static byte[] Bytes(string hex) => hex.Split(' ').Select(h => Convert.ToByte(h, 16)).ToArray();

    [Fact]
    public void Recall_requests_match_observed_protocol()
    {
        Assert.Equal(Bytes("F0 00 21 15 7F 7F 7F 73 01 00 F7"), CodeSysEx.RecallCurrentSettings());
        Assert.Equal(Bytes("F0 00 21 15 7F 7F 7F 72 01 1D F7"), CodeSysEx.RecallPreset(29));
        Assert.Throws<ArgumentOutOfRangeException>(() => CodeSysEx.RecallPreset(100));
    }

    [Fact]
    public void Parses_live_settings_reply()
    {
        Assert.True(CodeSysEx.TryParseData(Bytes(CurrentReply), out var reply));
        Assert.True(reply.IsCurrentSettings);
        Assert.Equal(29, reply.PresetNumber);
        Assert.Equal(64, reply.Preset.Length);
        var p = reply.Preset;
        Assert.Equal("DSL Clean", p.Name);
        Assert.Equal("CL DSL", p.TypeName(FxBlock.Amp));
        Assert.Equal(35, p.Gain);
        Assert.Equal(1000, p.DelayTimeMs);
        Assert.False(p.IsEnabled(FxBlock.Reverb));
        Assert.Equal("1960X", p.TypeName(FxBlock.Cabinet));
    }

    [Fact]
    public void Parses_stored_preset_reply()
    {
        Assert.True(CodeSysEx.TryParseData(Bytes(PresetReply), out var reply));
        Assert.False(reply.IsCurrentSettings);
        Assert.Equal(0, reply.PresetNumber);
        var p = reply.Preset;
        Assert.Equal("JTM Chill", p.Name);
        Assert.Equal("JTM45", p.TypeName(FxBlock.Amp));
        Assert.Equal(18, p.Gain);
        Assert.Equal(51, p.Bass);
        Assert.Equal(29, p.Treble);
        Assert.Equal(500, p.DelayTimeMs);
        Assert.True(p.IsEnabled(FxBlock.Reverb));
        Assert.Equal("Hall", p.TypeName(FxBlock.Reverb));
        Assert.Equal("Vintage Marshall", p.TypeName(FxBlock.PowerAmp));
        Assert.Equal("1912", p.TypeName(FxBlock.Cabinet));
    }

    [Fact]
    public void Control_changes_update_the_mirrored_preset()
    {
        Assert.True(CodeSysEx.TryParseData(Bytes(PresetReply), out var reply));
        var p = reply.Preset;
        Assert.True(p.ApplyControlChange(CodeCC.ReverbOn, 0));
        Assert.False(p.IsEnabled(FxBlock.Reverb));
        Assert.True(p.ApplyControlChange(CodeCC.DelayTimeMsb, 3));
        Assert.True(p.ApplyControlChange(CodeCC.DelayTimeLsb, 0x74 + 2));
        Assert.Equal(502, p.DelayTimeMs);
        Assert.True(p.ApplyControlChange(CodeCC.AmpType, 8));
        Assert.Equal("JCM800", p.TypeName(FxBlock.Amp));
        Assert.False(p.ApplyControlChange(1, 64));
    }

    [Fact]
    public void Short_midi_messages_round_trip()
    {
        var cc = MidiMessage.ControlChange(1, CodeCC.DelayOn, 1);
        Assert.Equal(cc, MidiMessage.FromShort(cc.ToShort()));
        var pc = MidiMessage.ProgramChange(16, 99);
        Assert.Equal(pc, MidiMessage.FromShort(pc.ToShort()));
        Assert.Equal(MidiKind.NoteOn, MidiMessage.FromShort(0x00403C90).Kind);
        Assert.Equal(MidiKind.NoteOff, MidiMessage.FromShort(0x00003C90).Kind); // velocity 0 = note off
    }
}
