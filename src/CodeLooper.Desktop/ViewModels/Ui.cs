namespace CodeLooper.Desktop.ViewModels;

/// <summary>
/// The UI thread, for view models that know no UI framework: the host raises its events on any thread, the view
/// models change their properties on this one.
/// </summary>
public interface IUiThread
{
    bool CheckAccess();

    /// <summary>Runs <paramref name="action"/> on the UI thread after the work waiting there.</summary>
    void Post(Action action);
}

/// <summary>A status light; the theme picks its colour (see <c>Themes/StateBrushes.cs</c>).</summary>
public enum StatusLevel
{
    /// <summary>Not known yet (grey).</summary>
    Unknown,
    /// <summary>Working (green).</summary>
    Ok,
    /// <summary>Working, with a recent problem (amber).</summary>
    Warning,
    /// <summary>Not working (red).</summary>
    Error,
}

/// <summary>The colour role of a looper state (a track, its main button); the theme picks the colour.</summary>
public enum Tone
{
    /// <summary>Empty, stopped, a note (grey).</summary>
    Muted,
    /// <summary>Armed, waiting to record (blue).</summary>
    Armed,
    /// <summary>Recording (red).</summary>
    Recording,
    /// <summary>Overdubbing (amber).</summary>
    Overdub,
    /// <summary>Playing (green).</summary>
    Playing,
    /// <summary>The theme's accent (gold).</summary>
    Accent,
    /// <summary>The plain text colour (a note being tuned).</summary>
    Text,
}

/// <summary>What a file dialog is for: the file types it offers.</summary>
public enum FileKind
{
    /// <summary>A saved session: its <c>session.json</c>.</summary>
    Session,
    /// <summary>A WAV file.</summary>
    Wav,
    /// <summary>CODE presets to open: one (<c>.codepreset</c>), a bank (<c>.codebank</c>) or SysEx (<c>.syx</c>).</summary>
    Presets,
    /// <summary>One CODE preset to save: <c>.codepreset</c> or <c>.syx</c>.</summary>
    Preset,
    /// <summary>All the amp's presets to save: <c>.codebank</c> or <c>.syx</c>.</summary>
    Bank,
}

/// <summary>
/// Messages, questions, file dialogs and folders, for view models that know no UI framework. In the app: dialogs in
/// the dark theme and the system's file dialogs (<c>Views/AvaloniaDialogs.cs</c>).
/// </summary>
public interface IDialogs
{
    /// <summary>A message with an OK button; <paramref name="error"/> marks it as an error.</summary>
    Task Message(string text, bool error = false);

    /// <summary>A yes/no question; true for yes.</summary>
    Task<bool> Ask(string question);

    /// <summary>The path chosen to save to, or null when cancelled.</summary>
    Task<string?> SaveFile(string title, string folder, string fileName, FileKind kind);

    /// <summary>The file chosen to open, or null when cancelled.</summary>
    Task<string?> OpenFile(string title, string folder, FileKind kind);

    /// <summary>Shows <paramref name="folder"/> in the system's file manager (Finder, Explorer).</summary>
    void ShowFolder(string folder);
}
