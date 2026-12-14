using CodeLooper.Marshall;

namespace CodeLooper.Tests;

public class PresetEditorCoreTests
{
    // Stored preset 1 ("JTM Chill") as the CODE 50 sent it.
    private const string PresetReply =
        "F0 00 21 15 30 10 03 72 03 00 4A 54 4D 20 43 68 69 6C 6C 20 20 20 20 20 20 20 20 20 00 12 33 35 1D 64 00 01 00 64 1F 32 01 00 18 00 03 33 2A 00 00 00 00 03 74 41 00 30 01 01 2B 0A 25 2F 01 01 01 02 20 16 03 04 01 02 03 04 F7";

    private static byte[] Bytes(string hex) => hex.Split(' ').Select(h => Convert.ToByte(h, 16)).ToArray();

    private static CodePreset Jtm()
    {
        Assert.True(CodeSysEx.TryParseData(Bytes(PresetReply), out var r));
        return r.Preset;
    }

    [Fact]
    public void A_store_message_is_the_reply_layout_with_the_set_command_and_the_editor_tail()
    {
        var p = Jtm();
        var msg = CodeSysEx.StorePreset(41, p.ForStore());
        Assert.Equal(75, msg.Length);                      // the same size as the amp's own preset messages
        Assert.Equal(Bytes("F0 00 21 15 7F 7F 7F 72 02 29"), msg[..10]);
        Assert.Equal(0xF7, msg[^1]);
        Assert.Equal(p.Data[..58].ToArray(), msg[10..68]); // name and settings unchanged
        Assert.Equal(CodePreset.StoreTail, msg[68..74]);
        Assert.All(msg[1..^1], b => Assert.True(b < 0x80));
        Assert.Throws<ArgumentOutOfRangeException>(() => CodeSysEx.StorePreset(100, p.ForStore()));
    }

    [Fact]
    public void The_four_panel_controls_missing_from_the_chart_are_mirrored_from_their_ccs()
    {
        var p = Jtm();
        Assert.True(p.ApplyControlChange(CodeCC.Gain, 77));
        Assert.True(p.ApplyControlChange(CodeCC.Treble, 66));
        Assert.True(p.ApplyControlChange(CodeCC.Presence, 55));
        Assert.True(p.ApplyControlChange(CodeCC.Resonance, 44));
        Assert.Equal((77, 66, 55, 44), (p.Gain, p.Treble, p.Presence, p.Resonance));
        Assert.Equal(["Gain", "Treble", "Resonance", "Presence"], p.Differences(Jtm()));
        Assert.False(p.SameSettings(Jtm()));
        Assert.True(Jtm().SameSettings(Jtm().ForStore())); // the tail is not a setting
    }

    [Theory]
    [InlineData(".codepreset")]
    [InlineData(".codebank")]
    [InlineData(".syx")]
    public void Preset_files_round_trip_every_byte_of_the_settings(string ext)
    {
        var a = Jtm();
        var b = Jtm();
        b.Name = "MY LEAD";
        b.Gain = 90;
        b.SetType(FxBlock.Delay, 2);
        b.DelayTimeMs = 3999;
        string path = Path.Combine(Path.GetTempPath(), $"codelooper-test-{Guid.NewGuid():N}{ext}");
        try
        {
            CodePresetFile.Save(path, [new SlotPreset(0, a), new SlotPreset(41, b)]);
            var back = CodePresetFile.Load(path);
            Assert.Equal(2, back.Count);
            Assert.Equal(0, back[0].Slot);
            Assert.Equal(41, back[1].Slot);
            Assert.True(back[0].Preset.SameSettings(a));
            Assert.True(back[1].Preset.SameSettings(b));
            Assert.Equal("MY LEAD", back[1].Preset.Name);
            Assert.Equal(3999, back[1].Preset.DelayTimeMs);
            Assert.Equal(64, back[1].Preset.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_single_preset_file_is_readable_json_with_the_raw_block()
    {
        string path = Path.Combine(Path.GetTempPath(), $"codelooper-test-{Guid.NewGuid():N}.codepreset");
        try
        {
            CodePresetFile.Save(path, Jtm(), 0);
            string json = File.ReadAllText(path);
            Assert.Contains("\"Name\": \"JTM Chill\"", json);
            Assert.Contains("\"Slot\": 1", json);                    // as on the amp's display
            Assert.Contains("On · Hall: Decay 43, Pre-delay 10", json);
            Assert.Contains("\"Raw\": \"4A544D", json);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Every_effect_type_has_four_named_parameters_and_modes_fit_their_range()
    {
        foreach (var block in new[] { FxBlock.Pedal, FxBlock.Modulation, FxBlock.Delay, FxBlock.Reverb })
            for (int type = 0; type < CodeCatalog.TypesOf(block).Length; type++)
            {
                var specs = CodeParams.Of(block, type);
                Assert.Equal(4, specs.Count);
                foreach (var s in specs.Where(s => s.IsChoice)) Assert.Equal(s.Choices!.Length - 1, s.Max);
                for (int n = 1; n <= 4; n++)
                    if (!(block == FxBlock.Delay && n == 1)) Assert.True(CodeParams.ParamCc(block, n) > 0);
            }
        Assert.Equal("-12 st", CodeParams.Of(FxBlock.Pedal, 2)[0].Format(0));
        Assert.Equal("+50 c", CodeParams.Of(FxBlock.Pedal, 2)[1].Format(100));
        Assert.Equal("ODR", CodeParams.Of(FxBlock.Pedal, 0)[0].Format(1));
    }
}
