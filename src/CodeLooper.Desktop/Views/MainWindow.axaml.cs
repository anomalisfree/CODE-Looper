using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CodeLooper.Control;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Localization;

// Avalonia.Controls.Control is spelled out: CodeLooper.Control (Core's footswitch and MIDI actions) hides it here.
namespace CodeLooper.Desktop.Views;

public partial class MainWindow : Window
{
    private bool _closed;
    private readonly HashSet<Key> _down = [];

    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            // as the WPF window: never larger than the screen's working area
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var work = screen.WorkingArea.Size.ToSize(screen.Scaling);
                Width = Math.Min(Width, work.Width * 0.96);
                Height = Math.Min(Height, work.Height * 0.96);
            }
            RequestAnimationFrame(OnFrame);
        };
        Closed += (_, _) =>
        {
            _closed = true;
            L.Changed -= BuildMenu;
        };
        // the keys belong to the looper: seen before any control (WPF's PreviewKeyDown)
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => _down.Remove(e.Key), RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => _down.Clear();
        TracksList.AddHandler(PointerPressedEvent, OnTrackPressed, RoutingStrategies.Bubble);
        BuildMenu();
        L.Changed += BuildMenu;
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    /// <summary>What pictures show: the whole client area.</summary>
    internal Avalonia.Controls.Control Picture => this;

    private void OnFrame(TimeSpan time)
    {
        if (_closed) return;
        Vm?.Tick();
        RequestAnimationFrame(OnFrame);
    }

    /// <summary>A click on a track card, not on one of its controls (they take the click themselves), selects the track.</summary>
    private void OnTrackPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        for (var v = e.Source as Visual; v is not null && v != TracksList; v = v.GetVisualParent())
        {
            if (v is StyledElement { DataContext: TrackViewModel track })
            {
                track.SelectCommand.Execute(null);
                return;
            }
        }
    }

    private void OnSettings(object? sender, RoutedEventArgs e) => _ = OpenSettings();

    private void OnCalibrate(object? sender, RoutedEventArgs e) => _ = OpenCalibration();

    /// <summary>The settings over the window, until Apply or Cancel; true when they were applied.</summary>
    internal Task<bool> OpenSettings() =>
        Vm is { } vm ? new SettingsWindow { DataContext = vm.CreateSettings() }.ShowDialog<bool>(this) : Task.FromResult(false);

    /// <summary>The latency calibration over the window, until it is closed.</summary>
    internal Task OpenCalibration() =>
        Vm is { } vm ? new CalibrationWindow { DataContext = vm.CreateCalibration() }.ShowDialog(this) : Task.CompletedTask;

    private PresetEditorWindow? _editor;

    private void OnPresetEditor(object? sender, RoutedEventArgs e) => OpenPresetEditor();

    /// <summary>The CODE preset editor: one window, not modal (the looper keeps working); a second call brings it to the front.</summary>
    internal PresetEditorWindow? OpenPresetEditor()
    {
        if (_editor is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return open;
        }
        if (Vm is not { } vm) return null;
        var editor = new PresetEditorWindow { DataContext = vm.CreatePresetEditor() };
        if (Screens.ScreenFromWindow(this) is { } screen)
        {
            // as the WPF window: never larger than the screen's working area
            var work = screen.WorkingArea.Size.ToSize(screen.Scaling);
            editor.Width = Math.Min(editor.Width, work.Width * 0.96);
            editor.Height = Math.Min(editor.Height, work.Height * 0.96);
        }
        editor.Closed += (_, _) => _editor = null;
        _editor = editor;
        editor.Show(this);
        return editor;
    }

    /// <summary>A double click on the tuner's concert pitch sets it back to 440 Hz.</summary>
    private void OnReferenceDoubleTapped(object? sender, TappedEventArgs e) => Vm?.Tuner.ReferenceResetCommand.Execute(null);

    // ------------------------------------------------------------------ the Mac's menu bar

    /// <summary>
    /// The File menu of the Mac's menu bar (the app menu with Quit comes from Avalonia): open, save, export, with
    /// the shortcuts the keys below also answer. Windows shows no menu bar, as the WPF app.
    /// </summary>
    private void BuildMenu()
    {
        var command = PlatformCommand;
        NativeMenuItem Item(string key, Func<MainViewModel, System.Windows.Input.ICommand> cmd, Key? gesture = null)
        {
            var item = new NativeMenuItem(L.T(key));
            if (gesture is { } k) item.Gesture = new KeyGesture(k, command);
            item.Click += (_, _) => { if (Vm is { } vm) cmd(vm).Execute(null); };
            return item;
        }
        var file = new NativeMenu();
        file.Add(Item("main.open", vm => vm.LoadSessionCommand, Key.O));
        file.Add(Item("main.save", vm => vm.SaveSessionCommand, Key.S));
        file.Add(Item("main.export", vm => vm.ExportMixCommand));
        var menu = new NativeMenu();
        menu.Add(new NativeMenuItem(L.T("menu.file")) { Menu = file });
        NativeMenu.SetMenu(this, menu);
    }

    /// <summary>The modifier of shortcuts: Cmd on the Mac, Ctrl on Windows.</summary>
    private static KeyModifiers PlatformCommand => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    // ------------------------------------------------------------------ keys (as the WPF window)

    /// <summary>Global keyboard control. Handled in the tunnelling phase so focused controls never see Space/Enter twice.</summary>
    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (e.Handled || Vm is not { } vm) return;
        bool repeat = !_down.Add(e.Key);

        var focused = FocusManager?.GetFocusedElement() as Visual;
        if (focused is TextBox textBox)
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                // the tempo box: the text counts, then the keys are the looper's again
                Avalonia.Data.BindingOperations.GetBindingExpressionBase(textBox, TextBox.TextProperty)?.UpdateSource();
                Focus();
                e.Handled = true;
            }
            return;
        }
        if (Ancestor<ComboBox>(e.Source as Visual) is { IsDropDownOpen: true } || Ancestor<ComboBoxItem>(e.Source as Visual) is not null) return;
        // inside a list, Delete / arrows edit the list, not the looper
        if (Ancestor<ListBox>(focused) is not null && e.Key is Key.Delete or Key.Back or Key.Up or Key.Down or Key.Home or Key.End) return;

        var key = e.Key;
        var mods = e.KeyModifiers;
        bool shift = mods.HasFlag(KeyModifiers.Shift);
        bool command = (mods & PlatformCommand) != 0;
        if (mods.HasFlag(KeyModifiers.Alt)) return;
        // on the Mac Ctrl is not the shortcut key: Ctrl+letter does nothing, as Win+letter on Windows
        if (!command && (mods & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) return;

        if (repeat)
        {
            // never auto-repeat looper actions, but swallow the keys we own
            e.Handled = IsLooperKey(key);
            return;
        }

        var host = vm.Host;
        bool handled = true;
        int digit = DigitOf(key);

        if (digit >= 1 && digit <= vm.Tracks.Count)
        {
            if (shift) host.Execute(LooperAction.RecPlay, digit - 1);
            else host.Execute(LooperAction.SelectTrack, digit - 1);
        }
        else
        {
            switch (key)
            {
                case Key.Space: host.Execute(LooperAction.RecPlay); break;
                case Key.O when command: vm.LoadSessionCommand.Execute(null); break;
                case Key.O: host.Execute(LooperAction.Overdub); break;
                case Key.S when shift: host.Execute(LooperAction.StopAll); break;
                case Key.S when !command: host.Execute(LooperAction.Stop); break;
                case Key.S when command: vm.SaveSessionCommand.Execute(null); break;
                case Key.Z: host.Execute(LooperAction.Undo); break;
                case Key.Y: host.Execute(LooperAction.Redo); break;
                case Key.Delete or Key.Back when shift: vm.ClearAllCommand.Execute(null); break;
                case Key.Delete or Key.Back: host.Execute(LooperAction.Clear); break;
                case Key.Enter: host.Execute(LooperAction.PlayStopAll); break;
                case Key.R: host.Execute(LooperAction.Restart); break;
                case Key.C when !command: host.Execute(LooperAction.CaptureRecent); break;
                case Key.M: host.Execute(LooperAction.ToggleMetronome); break;
                case Key.P: host.Execute(LooperAction.RecordPerformance); break;
                case Key.Right: host.Execute(LooperAction.NextTrack); break;
                case Key.Left: host.Execute(LooperAction.PreviousTrack); break;
                case Key.Tab when shift: host.Execute(LooperAction.PreviousTrack); break;
                case Key.Tab: host.Execute(LooperAction.NextTrack); break;
                case Key.PageDown: host.Execute(LooperAction.NextPreset); break;
                case Key.PageUp: host.Execute(LooperAction.PreviousPreset); break;
                case Key.T when !command: host.Execute(LooperAction.ToggleTuner); break;
                case Key.Escape when vm.Tuner.IsOpen: vm.Tuner.Close(); break;
                case Key.E when !command: OpenPresetEditor(); break;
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

    private static T? Ancestor<T>(Visual? v) where T : Visual
    {
        for (; v is not null; v = v.GetVisualParent())
            if (v is T t) return t;
        return null;
    }
}
