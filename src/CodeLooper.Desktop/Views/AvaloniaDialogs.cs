using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Localization;

namespace CodeLooper.Desktop.Views;

/// <summary>
/// The dialogs of the app: messages and questions in the dark theme (<see cref="MessageWindow"/>), the system's file
/// dialogs, and Finder or Explorer for folders. All of them belong to the window <paramref name="main"/> gives, or to
/// the dialog open over it (the settings window asks its question over itself).
/// </summary>
internal sealed class AvaloniaDialogs(Func<Window?> main) : IDialogs
{
    private Window? Owner()
    {
        var window = main();
        while (window?.OwnedWindows.LastOrDefault(w => w.IsVisible) is { } over) window = over;
        return window;
    }

    public Task Message(string text, bool error = false) =>
        Owner() is { } window ? MessageWindow.Show(window, text, error, question: false) : Task.CompletedTask;

    public Task<bool> Ask(string question) =>
        Owner() is { } window ? MessageWindow.Show(window, question, error: false, question: true) : Task.FromResult(false);

    public async Task<string?> SaveFile(string title, string folder, string fileName, FileKind kind)
    {
        if (Owner() is not { } window) return null;
        string? extension = Extension(kind);
        var storage = window.StorageProvider;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = SuggestedName(fileName, kind, OperatingSystem.IsMacOS()),
            SuggestedStartLocation = await Folder(storage, folder),
            // a session is saved as a folder named after the file: no type to choose
            FileTypeChoices = kind switch
            {
                FileKind.Wav => [Wav],
                FileKind.Preset => Types(L.T("ed.filterPreset")),
                FileKind.Bank => Types(L.T("ed.filterBank")),
                _ => null,
            },
            DefaultExtension = extension,
            ShowOverwritePrompt = true,
        });
        return WithExtension(file?.TryGetLocalPath(), extension);
    }

    private static string? Extension(FileKind kind) => kind switch
    {
        FileKind.Wav => "wav",
        FileKind.Preset => "codepreset",
        FileKind.Bank => "codebank",
        _ => null,
    };

    /// <summary>
    /// The name offered in the save panel. The Mac's panel knows .wav as a type and leaves it alone, but not the
    /// looper's own extensions (an app run without a bundle declares no types): it adds them to the name even when
    /// it has them, "CODE-2026-12-18.codebank.codebank". There the name goes without them and the panel adds them.
    /// </summary>
    internal static string SuggestedName(string fileName, FileKind kind, bool mac) =>
        mac && kind is FileKind.Preset or FileKind.Bank ? Path.GetFileNameWithoutExtension(fileName) : fileName;

    /// <summary>The chosen path with its extension once: added when it is missing, a doubled one made single.</summary>
    internal static string? WithExtension(string? path, string? extension)
    {
        if (path is null || extension is null) return path;
        string dot = "." + extension;
        while (path.EndsWith(dot + dot, StringComparison.OrdinalIgnoreCase)) path = path[..^dot.Length];
        return path.EndsWith(dot, StringComparison.OrdinalIgnoreCase) ? path : path + dot;
    }

    public async Task<string?> OpenFile(string title, string folder, FileKind kind)
    {
        if (Owner() is not { } window) return null;
        var storage = window.StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await Folder(storage, folder),
            FileTypeFilter = kind switch
            {
                FileKind.Wav => [Wav],
                FileKind.Presets => Types(L.T("ed.filterOpen")),
                _ => [Session()],
            },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public void ShowFolder(string folder)
    {
        if (Owner() is { } window) _ = window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));
    }

    private static readonly FilePickerFileType Wav = new("WAV")
    {
        Patterns = ["*.wav"],
        AppleUniformTypeIdentifiers = ["com.microsoft.waveform-audio"],
        MimeTypes = ["audio/wav"],
    };

    /// <summary>A session's <c>session.json</c>, named as in the WPF dialog ("CODE Looper session|session.json").</summary>
    private static FilePickerFileType Session() => new(L.T("dlg.sessionFilter").Split('|')[0])
    {
        Patterns = ["session.json"],
        AppleUniformTypeIdentifiers = ["public.json"],
        MimeTypes = ["application/json"],
    };

    /// <summary>
    /// The file types of a WPF filter ("CODE preset (*.codepreset)|*.codepreset|SysEx (*.syx)|*.syx"), as the
    /// language files give them: a name, then its patterns.
    /// </summary>
    internal static List<FilePickerFileType> Types(string filter)
    {
        var parts = filter.Split('|');
        var types = new List<FilePickerFileType>();
        for (int i = 0; i + 1 < parts.Length; i += 2)
        {
            var patterns = parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            types.Add(new FilePickerFileType(parts[i])
            {
                Patterns = patterns,
                // the Mac's panel makes types of the extensions itself; "*.*" is any file
                AppleUniformTypeIdentifiers = patterns.Contains("*.*") ? ["public.item"] : null,
            });
        }
        return types;
    }

    private static async Task<IStorageFolder?> Folder(IStorageProvider storage, string path)
    {
        try { return await storage.TryGetFolderFromPathAsync(new Uri(Path.GetFullPath(path))); }
        catch { return null; }
    }
}

/// <summary>A message or a yes/no question in the dark theme, over its owner.</summary>
internal sealed class MessageWindow : Window
{
    private MessageWindow(string text, bool error, bool question)
    {
        Title = "CODE Looper";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 320;
        MaxWidth = 560;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        if (question)
        {
            buttons.Children.Add(Button("MessageYes", L.T("common.yes"), true));
            buttons.Children.Add(Button("MessageNo", L.T("common.no"), false));
        }
        else
        {
            buttons.Children.Add(Button("MessageOk", L.T("common.ok"), true));
        }

        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 500, FontSize = 13 };
        if (error) body.Foreground = Themes.StateBrushes.ToneBrush(Tone.Recording);
        Content = new StackPanel { Margin = new Thickness(20, 18, 20, 16), Children = { body, buttons } };
    }

    private Button Button(string id, string text, bool result)
    {
        var button = new Button { Content = text, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
        Avalonia.Automation.AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => Close(result);
        return button;
    }

    /// <summary>Shows the message over <paramref name="owner"/>; true when the player answered yes (or OK).</summary>
    public static Task<bool> Show(Window owner, string text, bool error, bool question) =>
        new MessageWindow(text, error, question).ShowDialog<bool>(owner);

    /// <summary>
    /// A message with no window under it (the app's only window): shown at the middle of the screen, in the Dock;
    /// <paramref name="closed"/> runs when the player closes it.
    /// </summary>
    public static MessageWindow ShowAlone(string text, Action closed)
    {
        var window = new MessageWindow(text, error: false, question: false)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowInTaskbar = true,
        };
        window.Closed += (_, _) => closed();
        window.Show();
        return window;
    }
}
