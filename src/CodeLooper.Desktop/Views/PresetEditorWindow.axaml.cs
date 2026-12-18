using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CodeLooper.Desktop.ViewModels;

namespace CodeLooper.Desktop.Views;

/// <summary>
/// The CODE preset editor (<see cref="PresetEditorViewModel"/>): one window beside the looper, not modal. A click on
/// a chain block scrolls its controls into view; the four effect cards stand side by side when they fit, else two
/// rows of two; a preset with changes saved nowhere is closed only on a yes. Closing lets the view model go.
/// </summary>
public partial class PresetEditorWindow : Window
{
    private PresetEditorViewModel? _editor;
    private bool _mayClose;
    private bool _asking;

    public PresetEditorWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_editor is not null) _editor.HighlightRequested -= OnHighlight;
            _editor = DataContext as PresetEditorViewModel;
            if (_editor is not null) _editor.HighlightRequested += OnHighlight;
        };
        Closing += OnClosingAsk;
        Closed += (_, _) => _editor?.Dispose();
    }

    /// <summary>False for developer pictures (no question on close).</summary>
    internal bool ConfirmOnClose { get; set; } = true;

    private void OnHighlight(BlockViewModel block)
    {
        foreach (var card in ControlsScroll.GetVisualDescendants().OfType<Avalonia.Controls.Control>())
            if (card.Tag as string == "BlockCard" && card.DataContext == block)
            {
                card.BringIntoView();
                break;
            }
    }

    /// <summary>Four effect cards side by side when they fit, else two rows of two.</summary>
    private void OnControlsSizeChanged(object? sender, SizeChangedEventArgs e) =>
        FxGrid.Columns = e.NewSize.Width >= 1150 ? 4 : 2;

    /// <summary>
    /// The question is answered later, so the first close is held and the window closes itself after a yes. Only a
    /// close of this window asks: when the looper's window or the app closes, the editor goes with it.
    /// </summary>
    private async void OnClosingAsk(object? sender, WindowClosingEventArgs e)
    {
        if (_mayClose || !ConfirmOnClose || _editor is not { IsDirty: true } editor || e.CloseReason != WindowCloseReason.WindowClosing) return;
        e.Cancel = true;
        if (_asking) return;
        _asking = true;
        try
        {
            if (!await editor.CanCloseAsync()) return;
        }
        finally { _asking = false; }
        _mayClose = true;
        Dispatcher.UIThread.Post(Close); // not from inside this close, when the answer came at once
    }
}
