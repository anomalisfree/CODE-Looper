using CodeLooper.Localization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodeLooper.Marshall;

/// <summary>A preset with the amp slot it belongs to (0..99), if any.</summary>
public sealed record SlotPreset(int? Slot, CodePreset Preset);

/// <summary>
/// Preset files: <c>.codepreset</c> (one preset) and <c>.codebank</c> (several, e.g. a backup of all 100 slots) are
/// JSON with the raw 64-byte block in hex (exact round trip) plus the settings in readable form; <c>.syx</c> holds
/// CODE SysEx store messages, as other CODE editors and MIDI tools exchange presets.
/// </summary>
public static class CodePresetFile
{
    public const string PresetExtension = ".codepreset";
    public const string BankExtension = ".codebank";
    public const string SyxExtension = ".syx";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // readable "·", "×"
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Save(string path, IReadOnlyList<SlotPreset> presets)
    {
        if (presets.Count == 0) throw new ArgumentException("Nothing to save.", nameof(presets));
        string ext = Path.GetExtension(path).ToLowerInvariant();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (ext == SyxExtension)
        {
            using var f = File.Create(path);
            for (int i = 0; i < presets.Count; i++)
            {
                int slot = presets[i].Slot ?? (presets.Count == 1 ? 0 : i);
                f.Write(CodeSysEx.StorePreset(Math.Clamp(slot, 0, CodeCatalog.PresetCount - 1), presets[i].Preset.ForStore()));
            }
            return;
        }
        var file = new FileDto
        {
            Format = presets.Count == 1 && ext != BankExtension ? "CODE Looper preset" : "CODE Looper bank",
            Version = 1,
            Saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Presets = presets.Select(ToDto).ToList(),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(file, Json));
    }

    public static void Save(string path, CodePreset preset, int? slot = null) => Save(path, [new SlotPreset(slot, preset)]);

    /// <summary>Reads every preset in a .codepreset / .codebank / .syx file.</summary>
    public static IReadOnlyList<SlotPreset> Load(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == SyxExtension)
        {
            var list = new List<SlotPreset>();
            foreach (var msg in CodeSysEx.SplitMessages(File.ReadAllBytes(path)))
                if (CodeSysEx.TryParsePresetMessage(msg, out var r))
                    list.Add(new SlotPreset(r.IsCurrentSettings ? null : r.PresetNumber, r.Preset.Normalized()));
            if (list.Count == 0) throw new InvalidDataException(L.T("file.noPresets"));
            return list;
        }
        var file = JsonSerializer.Deserialize<FileDto>(File.ReadAllText(path), Json)
                   ?? throw new InvalidDataException(L.T("file.empty"));
        var result = file.Presets?.Select(FromDto).ToList() ?? [];
        if (result.Count == 0) throw new InvalidDataException(L.T("file.noPresets"));
        return result;
    }

    private static PresetDto ToDto(SlotPreset sp)
    {
        var p = sp.Preset;
        return new PresetDto
        {
            Slot = sp.Slot is int s ? s + 1 : null,
            Name = p.Name,
            Raw = Convert.ToHexString(p.Normalized().Data),
            Amp = Describe(p, FxBlock.Amp),
            Gain = p.Gain, Bass = p.Bass, Middle = p.Middle, Treble = p.Treble, Volume = p.Volume,
            Presence = p.Presence, Resonance = p.Resonance, Gate = p.GateThreshold,
            Pedal = Describe(p, FxBlock.Pedal),
            Modulation = Describe(p, FxBlock.Modulation),
            Delay = Describe(p, FxBlock.Delay),
            Reverb = Describe(p, FxBlock.Reverb),
            PowerAmp = Describe(p, FxBlock.PowerAmp),
            Cabinet = Describe(p, FxBlock.Cabinet),
        };
    }

    private static SlotPreset FromDto(PresetDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Raw)) throw new InvalidDataException(L.T("file.noRaw"));
        var bytes = Convert.FromHexString(d.Raw.Replace(" ", ""));
        if (bytes.Length < CodePreset.MinDataLength) throw new InvalidDataException(L.T("file.tooShort"));
        for (int i = 0; i < bytes.Length; i++) bytes[i] &= 0x7F;
        int? slot = d.Slot is int s && s is >= 1 and <= CodeCatalog.PresetCount ? s - 1 : null;
        return new SlotPreset(slot, new CodePreset(bytes).Normalized());
    }

    /// <summary>"On · Plexi" / "Off · Hall: Decay 40, Pre-delay 10, …" — readable only, ignored on load.</summary>
    private static string Describe(CodePreset p, FxBlock block)
    {
        string head = $"{(p.IsEnabled(block) ? "On" : "Off")} · {p.TypeName(block)}";
        var specs = CodeParams.Of(block, p.TypeOf(block));
        if (specs.Count == 0) return head;
        var parts = new List<string>();
        for (int i = 0; i < specs.Count; i++)
        {
            var spec = specs[i];
            int raw = block == FxBlock.Delay && i == 0 ? p.DelayTimeMs : p.Param(block, i + 1);
            parts.Add($"{spec.Name} {spec.Format(raw)}");
        }
        return $"{head}: {string.Join(", ", parts)}";
    }

    private sealed class FileDto
    {
        public string? Format { get; set; }
        public int Version { get; set; }
        public string? Saved { get; set; }
        public List<PresetDto>? Presets { get; set; }
    }

    private sealed class PresetDto
    {
        /// <summary>1..100 as on the amp's display.</summary>
        public int? Slot { get; set; }
        public string? Name { get; set; }
        /// <summary>The 64-byte block in hex: this is what is loaded.</summary>
        public string? Raw { get; set; }
        public string? Amp { get; set; }
        public int Gain { get; set; }
        public int Bass { get; set; }
        public int Middle { get; set; }
        public int Treble { get; set; }
        public int Volume { get; set; }
        public int Presence { get; set; }
        public int Resonance { get; set; }
        public int Gate { get; set; }
        public string? Pedal { get; set; }
        public string? Modulation { get; set; }
        public string? Delay { get; set; }
        public string? Reverb { get; set; }
        public string? PowerAmp { get; set; }
        public string? Cabinet { get; set; }
    }
}
