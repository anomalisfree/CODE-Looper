using System.Globalization;
using System.Windows;
using CodeLooper.App.ViewModels;
using CodeLooper.Audio;
using CodeLooper.Localization;
using CodeLooper.Midi;

namespace CodeLooper.App;

public partial class SettingsWindow : Window
{
    private sealed record Choice<T>(T Value, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly MainViewModel _vm;
    private readonly IReadOnlyList<AudioDeviceInfo> _captures;
    private readonly IReadOnlyList<AudioDeviceInfo> _renders;

    public SettingsWindow(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        var s = vm.Host.Settings;

        try { _captures = AudioDevices.Capture(); } catch { _captures = []; }
        try { _renders = AudioDevices.Render(); } catch { _renders = []; }
        CaptureBox.ItemsSource = _captures;
        RenderBox.ItemsSource = _renders;
        CaptureBox.SelectedItem = AudioDevices.Pick(_captures, s.CaptureDeviceId, "CODE");
        RenderBox.SelectedItem = AudioDevices.Pick(_renders, s.RenderDeviceId, "CODE");
        CaptureBox.SelectionChanged += (_, _) => FillChannels(-1);

        SharedRadio.IsChecked = !s.Exclusive;
        ExclusiveRadio.IsChecked = s.Exclusive;
        Select(BufferBox, new[] { 3, 5, 10, 15, 20, 30, 50 }.Select(v => new Choice<int>(v, L.F("unit.ms", v))), s.BufferMs);
        FillChannels(s.InputChannel);
        OffsetBox.Text = s.CurrentLatencyOffsetMs.ToString("0.0", CultureInfo.InvariantCulture);
        MonitorCheck.IsChecked = s.SoftwareMonitoring;

        Select(TracksBox, Enumerable.Range(1, 8).Select(v => new Choice<int>(v, v.ToString())), s.TrackCount);
        Select(MaxLoopBox, new[] { 30.0, 60, 120, 240, 480 }.Select(v => new Choice<double>(v, v < 60 ? L.F("unit.secInt", v) : L.F("unit.min", v / 60))), s.MaxLoopSeconds);
        Select(UndoBox, new[] { 1, 2, 4, 8, 16, 32 }.Select(v => new Choice<int>(v, v.ToString())), s.UndoDepth);
        DoubleStopCheck.IsChecked = s.DoubleStopClears;
        AutosaveCheck.IsChecked = s.Autosave;
        TimingCheck.IsChecked = s.TimingAnalysis;

        var midiIns = SafeList(MidiDevices.Inputs);
        // the CODE port is matched by name ("CODE" finds "CODE" or "2- CODE"), so offer the real port names
        string codeCurrent = midiIns.FirstOrDefault(n => n.Equals(s.CodeMidiDevice, StringComparison.OrdinalIgnoreCase))
                             ?? midiIns.FirstOrDefault(n => n.Contains(s.CodeMidiDevice, StringComparison.OrdinalIgnoreCase))
                             ?? s.CodeMidiDevice;
        Select(CodeMidiBox, midiIns.Select(n => new Choice<string>(n, n)), codeCurrent);
        Select(ChannelMidiBox, Enumerable.Range(1, 16).Select(v => new Choice<int>(v, v.ToString())), s.CodeMidiChannel);
        ControllerLatencyBox.Text = s.ControllerLatencyMs.ToString("0", CultureInfo.InvariantCulture);
        var extra = new List<Choice<string?>> { new(null, L.T("common.none")) };
        extra.AddRange(midiIns.Where(n => n != codeCurrent).Select(n => new Choice<string?>(n, n)));
        Select(ExtraMidiBox, extra, s.ExtraMidiInput);

        LanguageBox.ItemsSource = L.Languages;
        LanguageBox.SelectedItem = L.Current;
    }

    private static IReadOnlyList<string> SafeList(Func<IReadOnlyList<string>> f)
    {
        try { return f(); } catch { return []; }
    }

    private static void Select<T>(System.Windows.Controls.ComboBox box, IEnumerable<Choice<T>> items, T value)
    {
        var list = items.ToList();
        if (value is not null && list.All(c => !EqualityComparer<T>.Default.Equals(c.Value, value)))
            list.Add(new Choice<T>(value, value.ToString() ?? ""));
        box.ItemsSource = list;
        box.SelectedItem = list.FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Value, value)) ?? list[0];
    }

    private static T Value<T>(System.Windows.Controls.ComboBox box, T fallback) => box.SelectedItem is Choice<T> c ? c.Value : fallback;

    private void FillChannels(int selected)
    {
        int channels = (CaptureBox.SelectedItem as AudioDeviceInfo)?.Channels ?? 1;
        var items = new List<Choice<int>> { new(-1, channels > 1 ? L.T("settings.allChannels") : L.F("settings.channelN", 1)) };
        if (channels > 1) items.AddRange(Enumerable.Range(0, channels).Select(i => new Choice<int>(i, L.F("settings.channelN", i + 1))));
        Select(ChannelBox, items, selected < channels ? selected : -1);
    }

    private static double ParseNumber(string text, double fallback) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var host = _vm.Host;
        var s = host.Settings;

        string? capture = (CaptureBox.SelectedItem as AudioDeviceInfo)?.Id ?? s.CaptureDeviceId;
        string? render = (RenderBox.SelectedItem as AudioDeviceInfo)?.Id ?? s.RenderDeviceId;
        bool exclusive = ExclusiveRadio.IsChecked == true;
        int buffer = Value(BufferBox, s.BufferMs);
        int channel = Value(ChannelBox, s.InputChannel);
        int tracks = Value(TracksBox, s.TrackCount);
        double maxLoop = Value(MaxLoopBox, s.MaxLoopSeconds);
        int undo = Value(UndoBox, s.UndoDepth);

        bool engineChange = tracks != s.TrackCount || Math.Abs(maxLoop - s.MaxLoopSeconds) > 0.5 || undo != s.UndoDepth;
        bool audioChange = engineChange || capture != s.CaptureDeviceId || render != s.RenderDeviceId || exclusive != s.Exclusive
                           || buffer != s.BufferMs || channel != s.InputChannel;

        if (engineChange && host.Engine?.Tracks.Any(t => t.Length > 0) == true &&
            MessageBox.Show(this, L.T("settings.resetWarning"),
                "CODE Looper", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        s.CaptureDeviceId = capture;
        s.RenderDeviceId = render;
        s.Exclusive = exclusive;
        s.BufferMs = buffer;
        s.InputChannel = channel;
        s.TrackCount = tracks;
        s.MaxLoopSeconds = maxLoop;
        s.UndoDepth = undo;
        s.SoftwareMonitoring = MonitorCheck.IsChecked == true;
        s.DoubleStopClears = DoubleStopCheck.IsChecked == true;
        s.Autosave = AutosaveCheck.IsChecked == true;
        s.TimingAnalysis = TimingCheck.IsChecked == true;
        // the offset belongs to the (new) device/mode combination
        s.CurrentLatencyOffsetMs = Math.Clamp(ParseNumber(OffsetBox.Text, s.CurrentLatencyOffsetMs), -200, 500);
        s.ControllerLatencyMs = Math.Clamp(ParseNumber(ControllerLatencyBox.Text, s.ControllerLatencyMs), 0, 200);

        string codeMidi = Value(CodeMidiBox, s.CodeMidiDevice);
        if (string.IsNullOrWhiteSpace(codeMidi)) codeMidi = "CODE";
        int midiChannel = Value(ChannelMidiBox, s.CodeMidiChannel);
        bool ampChange = codeMidi != s.CodeMidiDevice || midiChannel != s.CodeMidiChannel || !host.Amp.IsConnected;
        s.CodeMidiDevice = codeMidi;
        s.CodeMidiChannel = midiChannel;
        string? extra = Value<string?>(ExtraMidiBox, s.ExtraMidiInput);
        bool extraChange = extra != s.ExtraMidiInput;
        s.ExtraMidiInput = extra;
        host.SaveSettings();

        if (audioChange)
        {
            if (engineChange) host.Engine?.Post(Looper.CommandType.StopAll);
            _vm.RestartAudioCommand.Execute(null);
        }
        else
        {
            host.ApplyEngineSettings();
            host.ApplyLatencyOffset(s.CurrentLatencyOffsetMs);
        }
        if (ampChange) _vm.ReconnectAmpCommand.Execute(null);
        if (extraChange) host.ConnectExtraMidi();

        if (LanguageBox.SelectedItem is LanguageInfo language) _vm.SelectedLanguage = language;

        DialogResult = true;
    }
}
