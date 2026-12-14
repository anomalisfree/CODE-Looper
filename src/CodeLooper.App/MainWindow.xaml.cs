using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CodeLooper.App.ViewModels;
using CodeLooper.Control;

namespace CodeLooper.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        var work = SystemParameters.WorkArea;
        Width = Math.Min(Width, work.Width * 0.96);
        Height = Math.Min(Height, work.Height * 0.96);
        CompositionTarget.Rendering += OnRendering;
        Closed += (_, _) => CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e) => _vm.Tick();

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow(_vm) { Owner = this };
        dlg.ShowDialog();
    }

    private PresetEditorWindow? _editor;

    /// <summary>The CODE preset editor (one window, not modal: the looper keeps working).</summary>
    private void OnPresetEditor(object sender, RoutedEventArgs e) => OpenPresetEditor();

    internal PresetEditorWindow OpenPresetEditor()
    {
        if (_editor is { IsLoaded: true })
        {
            if (_editor.WindowState == WindowState.Minimized) _editor.WindowState = WindowState.Normal;
            _editor.Activate();
            return _editor;
        }
        _editor = new PresetEditorWindow(_vm.Host) { Owner = this };
        var work = SystemParameters.WorkArea;
        _editor.Width = Math.Min(_editor.Width, work.Width * 0.96);
        _editor.Height = Math.Min(_editor.Height, work.Height * 0.96);
        _editor.Closed += (_, _) => _editor = null;
        _editor.Show();
        return _editor;
    }

    private void OnCalibrate(object sender, RoutedEventArgs e)
    {
        var dlg = new CalibrationWindow(_vm) { Owner = this };
        dlg.ShowDialog();
    }

    /// <summary>Global keyboard control. Handled in the tunnelling phase so focused buttons never see Space/Enter twice.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;

        var focused = Keyboard.FocusedElement as DependencyObject;
        if (focused is TextBoxBase)
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                if (focused is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                Keyboard.ClearFocus();
                FocusManager.SetFocusedElement(this, this);
                e.Handled = true;
            }
            return;
        }
        if (focused is ComboBox { IsDropDownOpen: true } || FindAncestor<ComboBoxItem>(focused) is not null) return;
        // inside a list, Delete / arrows edit the list, not the looper
        if (FindAncestor<ListBox>(focused) is not null && e.Key is Key.Delete or Key.Back or Key.Up or Key.Down or Key.Home or Key.End) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool shift = mods.HasFlag(ModifierKeys.Shift);
        bool ctrl = mods.HasFlag(ModifierKeys.Control);
        if (mods.HasFlag(ModifierKeys.Alt)) return;

        if (e.IsRepeat)
        {
            // never auto-repeat looper actions, but swallow the keys we own
            e.Handled = IsLooperKey(key);
            return;
        }

        var host = _vm.Host;
        bool handled = true;
        int digit = DigitOf(key);

        if (digit >= 1 && digit <= _vm.Tracks.Count)
        {
            if (shift) host.Execute(LooperAction.RecPlay, digit - 1);
            else host.Execute(LooperAction.SelectTrack, digit - 1);
        }
        else
        {
            switch (key)
            {
                case Key.Space: host.Execute(LooperAction.RecPlay); break;
                case Key.O when ctrl: _vm.LoadSessionCommand.Execute(null); break;
                case Key.O: host.Execute(LooperAction.Overdub); break;
                case Key.S when shift: host.Execute(LooperAction.StopAll); break;
                case Key.S when !ctrl: host.Execute(LooperAction.Stop); break;
                case Key.S when ctrl: _vm.SaveSessionCommand.Execute(null); break;
                case Key.Z: host.Execute(LooperAction.Undo); break;
                case Key.Y: host.Execute(LooperAction.Redo); break;
                case Key.Delete or Key.Back when shift: _vm.ClearAllCommand.Execute(null); break;
                case Key.Delete or Key.Back: host.Execute(LooperAction.Clear); break;
                case Key.Enter: host.Execute(LooperAction.PlayStopAll); break;
                case Key.R: host.Execute(LooperAction.Restart); break;
                case Key.C when !ctrl: host.Execute(LooperAction.CaptureRecent); break;
                case Key.M: host.Execute(LooperAction.ToggleMetronome); break;
                case Key.P: host.Execute(LooperAction.RecordPerformance); break;
                case Key.T when !ctrl: host.Execute(LooperAction.ToggleTuner); break;
                case Key.Escape when _vm.Tuner.IsOpen: _vm.Tuner.Close(); break;
                case Key.E when !ctrl: OpenPresetEditor(); break;
                case Key.Right: host.Execute(LooperAction.NextTrack); break;
                case Key.Left: host.Execute(LooperAction.PreviousTrack); break;
                case Key.Tab when shift: host.Execute(LooperAction.PreviousTrack); break;
                case Key.Tab: host.Execute(LooperAction.NextTrack); break;
                case Key.PageDown: host.Execute(LooperAction.NextPreset); break;
                case Key.PageUp: host.Execute(LooperAction.PreviousPreset); break;
                default: handled = false; break;
            }
        }
        e.Handled = handled;
    }

    private static bool IsLooperKey(Key key) => DigitOf(key) > 0 || key is Key.Space or Key.O or Key.S or Key.Z or Key.Y or Key.Delete
        or Key.Back or Key.Enter or Key.R or Key.C or Key.E or Key.M or Key.P or Key.T or Key.Left or Key.Right or Key.Tab or Key.PageUp or Key.PageDown;

    private static int DigitOf(Key key) => key switch
    {
        >= Key.D1 and <= Key.D9 => key - Key.D0,
        >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad0,
        _ => -1,
    };

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }
}
