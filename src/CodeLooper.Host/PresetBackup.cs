using System.IO;
using CodeLooper.Marshall;
using CodeLooper.Settings;

namespace CodeLooper.Services;

/// <summary>
/// Backups before anything is written into the amp: on the first store of a run, all 100 slots as they were
/// (<c>backup-….codebank</c>); before every store, the slot as it is now, if it changed since that backup.
/// </summary>
/// <param name="folder">Where the backups go: <see cref="Folder"/> unless a test gives its own.</param>
internal sealed class PresetBackup(string? folder = null)
{
    private readonly Dictionary<int, CodePreset> _originals = new();
    private readonly string _folder = folder ?? Folder;

    public static string Folder => Path.Combine(AppSettings.Folder, "code-backups");

    /// <summary>The full backup of this run, once made.</summary>
    public string? SessionFile { get; private set; }

    /// <summary>Reads all 100 slots from the amp and saves them. Returns false if a slot could not be read.</summary>
    public async Task<bool> EnsureFullBackupAsync(CodeAmp amp, IProgress<int>? progress, CancellationToken ct)
    {
        if (SessionFile is not null) return true;
        var list = new List<SlotPreset>();
        for (int slot = 0; slot < CodeCatalog.PresetCount; slot++)
        {
            ct.ThrowIfCancellationRequested();
            var p = await amp.RequestPresetAsync(slot, 900, ct) ?? await amp.RequestPresetAsync(slot, 1500, ct);
            if (p is null) return false;
            list.Add(new SlotPreset(slot, p));
            progress?.Report(slot + 1);
        }
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, $"backup-{DateTime.Now:yyyyMMdd-HHmmss}{CodePresetFile.BankExtension}");
        CodePresetFile.Save(path, list);
        foreach (var sp in list) _originals[sp.Slot!.Value] = sp.Preset;
        SessionFile = path;
        return true;
    }

    /// <summary>
    /// Reads the slot right before it is overwritten; saves it if it differs from the full backup.
    /// Returns null if the slot could not be read (then nothing must be written).
    /// </summary>
    public async Task<CodePreset?> BackupSlotAsync(CodeAmp amp, int slot, CancellationToken ct)
    {
        var now = await amp.RequestPresetAsync(slot, 1200, ct) ?? await amp.RequestPresetAsync(slot, 2000, ct);
        if (now is null) return null;
        if (!_originals.TryGetValue(slot, out var orig) || !orig.SameSettings(now))
        {
            Directory.CreateDirectory(_folder);
            CodePresetFile.Save(Path.Combine(_folder, $"slot-{slot + 1:00}-before-{DateTime.Now:yyyyMMdd-HHmmss}{CodePresetFile.PresetExtension}"), now, slot);
        }
        return now;
    }
}
