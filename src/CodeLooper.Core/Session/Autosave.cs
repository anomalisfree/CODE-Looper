using CodeLooper.Looper;

namespace CodeLooper.Session;

/// <summary>
/// Keeps the loops of the last minutes on disk (a session folder), so that after an accidental close or a crash they
/// can be brought back. A new save replaces the folder in one step; an empty looper never overwrites it.
/// </summary>
public sealed class Autosave
{
    private const string DismissedFile = "dismissed";

    public Autosave(string folder) => Folder = Path.GetFullPath(folder);

    /// <summary>Where the last loops are kept.</summary>
    public string Folder { get; }

    private string Temp => Folder + ".new";
    private string Old => Folder + ".old";

    /// <summary>Saves the loops; returns how many tracks were saved (0 = nothing to save, the last save stays).</summary>
    public int Save(LooperEngine engine, IReadOnlyList<int?> presets, IReadOnlyList<string?> presetNames)
    {
        DeleteDir(Temp);
        var info = SessionStore.Save(Temp, engine, presets, presetNames);
        if (info.Tracks.Count == 0)
        {
            DeleteDir(Temp);
            return 0;
        }
        DeleteDir(Old);
        if (Directory.Exists(Folder)) Directory.Move(Folder, Old);
        Directory.Move(Temp, Folder);
        DeleteDir(Old);
        return info.Tracks.Count;
    }

    /// <summary>The folder of the last save, if there is one (also one cut short by a crash in the middle of replacing it).</summary>
    public string? LatestFolder =>
        File.Exists(Path.Combine(Folder, "session.json")) ? Folder
        : File.Exists(Path.Combine(Old, "session.json")) ? Old
        : null;

    /// <summary>Loops saved last time that the player has not restored or hidden yet; null when there are none.</summary>
    public SessionInfo? Pending()
    {
        var dir = LatestFolder;
        if (dir is null || File.Exists(Path.Combine(dir, DismissedFile))) return null;
        try
        {
            var info = SessionStore.ReadInfo(dir);
            return info.Tracks.Count > 0 ? info : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The player does not want these loops back: they are not offered again (the next save replaces them).</summary>
    public void Dismiss()
    {
        var dir = LatestFolder;
        if (dir is not null) File.WriteAllText(Path.Combine(dir, DismissedFile), DateTime.Now.ToString("O"));
    }

    /// <summary>
    /// Moves the last save, not yet restored, into <paramref name="sessionsRoot"/> as an ordinary session, so that a
    /// new save does not overwrite loops the player has not answered for. Returns the new folder, or null.
    /// </summary>
    public string? Archive(string sessionsRoot)
    {
        var dir = LatestFolder;
        if (dir is null) return null;
        DateTime saved;
        try { saved = SessionStore.ReadInfo(dir).Saved; }
        catch { saved = Directory.GetLastWriteTime(dir); }
        Directory.CreateDirectory(sessionsRoot);
        string target = Path.Combine(sessionsRoot, $"{saved:yyyy-MM-dd HH-mm} autosave");
        for (int k = 2; Directory.Exists(target); k++)
            target = Path.Combine(sessionsRoot, $"{saved:yyyy-MM-dd HH-mm} autosave ({k})");
        Directory.CreateDirectory(target);
        foreach (var f in Directory.GetFiles(dir))
            if (Path.GetFileName(f) != DismissedFile) File.Copy(f, Path.Combine(target, Path.GetFileName(f)));
        DeleteDir(dir);
        return target;
    }

    private static void DeleteDir(string dir)
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }
}
