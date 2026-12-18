using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CodeLooper.Audio;
using CodeLooper.Localization;
using CodeLooper.Looper;

namespace CodeLooper.Desktop.ViewModels;

/// <summary>One entry of a settings list: the value kept and the text shown.</summary>
public sealed record Choice<T>(T Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// The settings window: language, audio devices and buffer, the looper's sizes and switches, the CODE's MIDI port.
/// Filled from the settings when it is made; <see cref="Apply"/> writes them back and restarts what changed. The
/// logic of the WPF settings window (CodeLooper.App/SettingsWindow.xaml.cs), with two differences: the WASAPI mode
/// is offered only where the system has one (not on the Mac), and a device the player did not touch stays as it is
/// saved (WPF saves the device it found, so a run without the CODE plugged in made the Mac's microphone stick).
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly IDialogs _dialogs;
    private readonly AudioDeviceInfo? _firstCapture;
    private readonly AudioDeviceInfo? _firstRender;

    internal SettingsViewModel(MainViewModel main, IDialogs dialogs)
    {
        _main = main;
        _dialogs = dialogs;
        var host = main.Host;
        var s = host.Settings;
        var platform = main.Platform;

        _language = L.Current;

        Captures = Safe(platform.CaptureDevices);
        Renders = Safe(platform.RenderDevices);
        _capture = _firstCapture = Pick(Captures, s.CaptureDeviceId, host.Audio?.CaptureName);
        _render = _firstRender = Pick(Renders, s.RenderDeviceId, host.Audio?.RenderName);
        HasExclusiveMode = platform.HasExclusiveMode;
        _exclusive = s.Exclusive && HasExclusiveMode;
        (Buffers, _buffer) = Select(new[] { 3, 5, 10, 15, 20, 30, 50 }.Select(v => new Choice<int>(v, L.F("unit.ms", v))), s.BufferMs);
        (_channels, _channel) = ChannelChoices(_capture, s.InputChannel);
        _offsetText = s.CurrentLatencyOffsetMs.ToString("0.0", CultureInfo.InvariantCulture);
        _monitor = s.SoftwareMonitoring;

        (TrackCounts, _trackCount) = Select(Enumerable.Range(1, 8).Select(v => new Choice<int>(v, v.ToString(CultureInfo.InvariantCulture))), s.TrackCount);
        (MaxLoops, _maxLoop) = Select(new[] { 30.0, 60, 120, 240, 480 }.Select(v => new Choice<double>(v, v < 60 ? L.F("unit.secInt", v) : L.F("unit.min", v / 60))),
                                      s.MaxLoopSeconds);
        (UndoLevels, _undoLevel) = Select(new[] { 1, 2, 4, 8, 16, 32 }.Select(v => new Choice<int>(v, v.ToString(CultureInfo.InvariantCulture))), s.UndoDepth);
        _doubleStop = s.DoubleStopClears;
        _autosave = s.Autosave;
        _timing = s.TimingAnalysis;
        _screenOn = s.KeepScreenOn;
        _afterSleep = s.RecoverAfterSleep;

        var midiIns = Safe(platform.Midi.Inputs);
        // the CODE port is matched by name ("CODE" finds "CODE" or "2- CODE"), so the real port names are offered
        string codeCurrent = midiIns.FirstOrDefault(n => n.Equals(s.CodeMidiDevice, StringComparison.OrdinalIgnoreCase))
                             ?? midiIns.FirstOrDefault(n => n.Contains(s.CodeMidiDevice, StringComparison.OrdinalIgnoreCase))
                             ?? s.CodeMidiDevice;
        (MidiPorts, _midiPort) = Select(midiIns.Select(n => new Choice<string>(n, n)), codeCurrent);
        (MidiChannels, _midiChannel) = Select(Enumerable.Range(1, 16).Select(v => new Choice<int>(v, v.ToString(CultureInfo.InvariantCulture))), s.CodeMidiChannel);
        _footLatencyText = s.ControllerLatencyMs.ToString("0", CultureInfo.InvariantCulture);
        var extra = new List<Choice<string?>> { new(null, L.T("common.none")) };
        extra.AddRange(midiIns.Where(n => n != codeCurrent).Select(n => new Choice<string?>(n, n)));
        (ExtraMidiPorts, _extraMidi) = Select(extra, s.ExtraMidiInput);
    }

    public IReadOnlyList<LanguageInfo> Languages => L.Languages;
    [ObservableProperty] private LanguageInfo _language;

    public IReadOnlyList<AudioDeviceInfo> Captures { get; }
    public IReadOnlyList<AudioDeviceInfo> Renders { get; }
    [ObservableProperty] private AudioDeviceInfo? _capture;
    [ObservableProperty] private AudioDeviceInfo? _render;

    /// <summary>WASAPI's shared or exclusive mode; the row is not there on the Mac.</summary>
    public bool HasExclusiveMode { get; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Shared))] private bool _exclusive;

    public bool Shared
    {
        get => !Exclusive;
        set => Exclusive = !value;
    }

    /// <summary>The note under the audio settings: about exclusive mode on Windows, about the buffer on the Mac.</summary>
    public string AudioNote => L.T(HasExclusiveMode ? "settings.exclusiveNote" : "settings.bufferNote");

    public IReadOnlyList<Choice<int>> Buffers { get; }
    [ObservableProperty] private Choice<int> _buffer;
    [ObservableProperty] private IReadOnlyList<Choice<int>> _channels;
    [ObservableProperty] private Choice<int>? _channel;
    [ObservableProperty] private string _offsetText;
    [ObservableProperty] private bool _monitor;

    public IReadOnlyList<Choice<int>> TrackCounts { get; }
    [ObservableProperty] private Choice<int> _trackCount;
    public IReadOnlyList<Choice<double>> MaxLoops { get; }
    [ObservableProperty] private Choice<double> _maxLoop;
    public IReadOnlyList<Choice<int>> UndoLevels { get; }
    [ObservableProperty] private Choice<int> _undoLevel;
    [ObservableProperty] private bool _doubleStop;
    [ObservableProperty] private bool _autosave;
    [ObservableProperty] private bool _timing;
    [ObservableProperty] private bool _screenOn;
    [ObservableProperty] private bool _afterSleep;

    public IReadOnlyList<Choice<string>> MidiPorts { get; }
    [ObservableProperty] private Choice<string>? _midiPort;
    public IReadOnlyList<Choice<int>> MidiChannels { get; }
    [ObservableProperty] private Choice<int> _midiChannel;
    [ObservableProperty] private string _footLatencyText;
    public IReadOnlyList<Choice<string?>> ExtraMidiPorts { get; }
    [ObservableProperty] private Choice<string?> _extraMidi;

    /// <summary>Another input device has other channels: the list follows, keeping the channel where it can.</summary>
    partial void OnCaptureChanged(AudioDeviceInfo? value)
    {
        (Channels, Channel) = ChannelChoices(value, Channel?.Value ?? -1);
    }

    /// <summary>
    /// Writes the settings and restarts what they change: the audio (devices, buffer, channel, the looper's sizes),
    /// the CODE's MIDI, the extra controller, the language. False when the player keeps the loops instead (changing
    /// the looper's sizes deletes them, and the player is asked first): the window stays open.
    /// </summary>
    public async Task<bool> Apply()
    {
        var host = _main.Host;
        var s = host.Settings;

        string? capture = Capture is not null && Capture != _firstCapture ? Capture.Id : s.CaptureDeviceId;
        string? render = Render is not null && Render != _firstRender ? Render.Id : s.RenderDeviceId;
        bool exclusive = HasExclusiveMode ? Exclusive : s.Exclusive;
        int buffer = Buffer.Value;
        int channel = Channel?.Value ?? s.InputChannel;
        int tracks = TrackCount.Value;
        double maxLoop = MaxLoop.Value;
        int undo = UndoLevel.Value;

        bool engineChange = tracks != s.TrackCount || Math.Abs(maxLoop - s.MaxLoopSeconds) > 0.5 || undo != s.UndoDepth;
        bool audioChange = engineChange || capture != s.CaptureDeviceId || render != s.RenderDeviceId || exclusive != s.Exclusive
                           || buffer != s.BufferMs || channel != s.InputChannel;

        if (engineChange && host.Engine?.Tracks.Any(t => t.Length > 0) == true && !await _dialogs.Ask(L.T("settings.resetWarning")))
            return false;

        s.CaptureDeviceId = capture;
        s.RenderDeviceId = render;
        s.Exclusive = exclusive;
        s.BufferMs = buffer;
        s.InputChannel = channel;
        s.TrackCount = tracks;
        s.MaxLoopSeconds = maxLoop;
        s.UndoDepth = undo;
        s.SoftwareMonitoring = Monitor;
        s.DoubleStopClears = DoubleStop;
        s.Autosave = Autosave;
        s.TimingAnalysis = Timing;
        s.KeepScreenOn = ScreenOn;
        s.RecoverAfterSleep = AfterSleep;
        // the offset belongs to the (new) device and mode
        s.CurrentLatencyOffsetMs = Math.Clamp(ParseNumber(OffsetText, s.CurrentLatencyOffsetMs), -200, 500);
        s.ControllerLatencyMs = Math.Clamp(ParseNumber(FootLatencyText, s.ControllerLatencyMs), 0, 200);

        string codeMidi = MidiPort?.Value ?? s.CodeMidiDevice;
        if (string.IsNullOrWhiteSpace(codeMidi)) codeMidi = "CODE";
        int midiChannel = MidiChannel.Value;
        bool ampChange = codeMidi != s.CodeMidiDevice || midiChannel != s.CodeMidiChannel || !host.Amp.IsConnected;
        s.CodeMidiDevice = codeMidi;
        s.CodeMidiChannel = midiChannel;
        string? extra = ExtraMidi.Value;
        bool extraChange = extra != s.ExtraMidiInput;
        s.ExtraMidiInput = extra;
        host.SaveSettings();

        if (audioChange)
        {
            if (engineChange) host.Engine?.Post(CommandType.StopAll);
            _main.RestartAudioCommand.Execute(null);
        }
        else
        {
            host.ApplyEngineSettings();
            host.ApplyLatencyOffset(s.CurrentLatencyOffsetMs);
        }
        if (ampChange) _main.ReconnectAmpCommand.Execute(null);
        if (extraChange) host.ConnectExtraMidi();
        _main.ApplyScreenOn();

        _main.SelectedLanguage = Language;
        return true;
    }

    // ------------------------------------------------------------------ lists

    /// <summary>
    /// The device shown at first: the one saved, else the one the audio runs on, else one named CODE, else the
    /// system's default.
    /// </summary>
    private static AudioDeviceInfo? Pick(IReadOnlyList<AudioDeviceInfo> devices, string? id, string? running) =>
        (string.IsNullOrEmpty(id) ? null : devices.FirstOrDefault(d => d.Id == id))
        ?? (string.IsNullOrEmpty(running) ? null : devices.FirstOrDefault(d => d.Name == running))
        ?? devices.FirstOrDefault(d => d.Name.Contains("CODE", StringComparison.OrdinalIgnoreCase))
        ?? devices.FirstOrDefault(d => d.IsDefault)
        ?? devices.FirstOrDefault();

    /// <summary>The input channels of <paramref name="device"/>: the sum of all, or each one.</summary>
    private static (IReadOnlyList<Choice<int>>, Choice<int>) ChannelChoices(AudioDeviceInfo? device, int selected)
    {
        int channels = device?.Channels ?? 1;
        var items = new List<Choice<int>> { new(-1, channels > 1 ? L.T("settings.allChannels") : L.F("settings.channelN", 1)) };
        if (channels > 1) items.AddRange(Enumerable.Range(0, channels).Select(i => new Choice<int>(i, L.F("settings.channelN", i + 1))));
        return Select(items, selected < channels ? selected : -1);
    }

    /// <summary><paramref name="items"/> and the one holding <paramref name="value"/>; a value not offered is added.</summary>
    private static (IReadOnlyList<Choice<T>>, Choice<T>) Select<T>(IEnumerable<Choice<T>> items, T value)
    {
        var list = items.ToList();
        var found = list.FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Value, value));
        if (found is null && value is not null)
        {
            found = new Choice<T>(value, Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
            list.Add(found);
        }
        return (list, found ?? list[0]);
    }

    private static IReadOnlyList<T> Safe<T>(Func<IReadOnlyList<T>> list)
    {
        try { return list(); }
        catch { return []; }
    }

    private static double ParseNumber(string text, double fallback) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
