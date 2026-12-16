namespace CodeLooper.Desktop.Views;

/// <summary>
/// The key names of the keys tab that differ between the systems: Ctrl on Windows is Cmd on the Mac, and the Mac's
/// key that deletes is called delete (Windows' Backspace; there is no Delete key on most Mac keyboards).
/// </summary>
public static class KeyNames
{
    private static readonly bool Mac = OperatingSystem.IsMacOS();

    public static string Undo { get; } = Mac ? "Z / Cmd+Z" : "Z / Ctrl+Z";
    public static string Redo { get; } = Mac ? "Y / Cmd+Y" : "Y / Ctrl+Y";
    public static string Delete { get; } = Mac ? "delete" : "Delete";
    public static string ShiftDelete { get; } = Mac ? "Shift+delete" : "Shift+Delete";
}
