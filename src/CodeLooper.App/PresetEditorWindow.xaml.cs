using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CodeLooper.App.Services;
using CodeLooper.Localization;
using CodeLooper.App.ViewModels;
using Microsoft.Win32;

namespace CodeLooper.App;

public partial class PresetEditorWindow : Window, IPresetEditorDialogs
{
    private static string? _lastFolder;

    public PresetEditorWindow(LooperHost? host)
    {
        InitializeComponent();
        Editor = new PresetEditorViewModel(host, this);
        DataContext = Editor;
        Editor.HighlightRequested += OnHighlight;
    }

    public PresetEditorViewModel Editor { get; }

    private void OnHighlight(BlockViewModel block)
    {
        foreach (var fe in FindVisuals<FrameworkElement>(ControlsScroll))
            if (fe.Tag as string == "BlockCard" && fe.DataContext == block)
            {
                fe.BringIntoView();
                break;
            }
    }

    /// <summary>Four effect cards side by side when they fit, else two rows of two.</summary>
    private void OnControlsSizeChanged(object sender, SizeChangedEventArgs e) =>
        FxGrid.Columns = e.NewSize.Width >= 1150 ? 4 : 2;

    /// <summary>False for developer snapshots (no question on close).</summary>
    internal bool ConfirmOnClose { get; set; } = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (ConfirmOnClose && Editor.IsDirty && !Confirm(L.T("ed.unsaved"), L.T("ed.closeAsk")))
            e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        Editor.Dispose();
        base.OnClosed(e);
    }

    private void OnOpenBackups(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(PresetBackup.Folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{PresetBackup.Folder}\"") { UseShellExecute = true });
        }
        catch { /* nothing to open */ }
    }

    // ------------------------------------------------------------------ dialogs

    public bool Confirm(string title, string message) =>
        MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static string Filter => L.T("ed.filterOpen");

    public string? OpenFile()
    {
        var dlg = new OpenFileDialog { Filter = Filter, InitialDirectory = _lastFolder ?? DefaultFolder() };
        if (dlg.ShowDialog(this) != true) return null;
        _lastFolder = Path.GetDirectoryName(dlg.FileName);
        return dlg.FileName;
    }

    public string? SaveFile(string suggestedName, bool bank)
    {
        var dlg = new SaveFileDialog
        {
            FileName = suggestedName,
            InitialDirectory = _lastFolder ?? DefaultFolder(),
            Filter = bank
                ? L.T("ed.filterBank")
                : L.T("ed.filterPreset"),
            AddExtension = true,
        };
        if (dlg.ShowDialog(this) != true) return null;
        _lastFolder = Path.GetDirectoryName(dlg.FileName);
        return dlg.FileName;
    }

    private static string DefaultFolder()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CODE Looper", "Presets");
        try { Directory.CreateDirectory(dir); } catch { }
        return dir;
    }

    private static IEnumerable<T> FindVisuals<T>(DependencyObject root) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var d in FindVisuals<T>(child)) yield return d;
        }
    }
}
