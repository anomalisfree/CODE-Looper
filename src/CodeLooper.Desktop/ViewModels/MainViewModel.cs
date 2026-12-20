using System.Collections.ObjectModel;
using System.IO;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CodeLooper.Services;
using CodeLooper.Control;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using CodeLooper.Session;

namespace CodeLooper.Desktop.ViewModels;

public sealed partial class FxBlockViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _isOn;

    public FxBlockViewModel(MainViewModel main, FxBlock block)
    {
        _main = main;
        Block = block;
    }

    public FxBlock Block { get; }
    public string Name => CodeCatalog.BlockName(Block).ToUpperInvariant();

    [ObservableProperty] private string _typeName = "—";
    [ObservableProperty] private string _detail = "";

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value) return;
            _isOn = value;
            OnPropertyChanged();
            if (!_main.IsSyncingAmp) _main.Host.Amp.SetFxEnabled(Block, value);
        }
    }

    internal void RefreshTexts() => OnPropertyChanged(nameof(Name));

    internal void Load(CodePreset p)
    {
        _isOn = p.IsEnabled(Block);
        OnPropertyChanged(nameof(IsOn));
        TypeName = p.TypeName(Block);
        Detail = Block switch
        {
            FxBlock.Delay => L.F("unit.ms", p.DelayTimeMs),
            FxBlock.Pedal or FxBlock.Modulation or FxBlock.Reverb => $"{p.Param(Block, 1)} · {p.Param(Block, 2)} · {p.Param(Block, 3)} · {p.Param(Block, 4)}",
            _ => "",
        };
    }
}

public sealed partial class KnobValue : ObservableObject
{
    public KnobValue(string name) => Name = name;
    public string Name { get; }
    [ObservableProperty] private int _value;
    public double Fraction => Math.Clamp(Value / 100.0, 0, 1);
    public string Text => (Value / 10.0).ToString("0.0", L.Culture);
    internal void RefreshText() => OnPropertyChanged(nameof(Text));
    partial void OnValueChanged(int value)
    {
        OnPropertyChanged(nameof(Fraction));
        OnPropertyChanged(nameof(Text));
    }
}

/// <summary>
/// A class, not a record: after a language change the list gets new items, and an equal item would keep showing
/// the old text in the closed combo box.
/// </summary>
public sealed class ActionOption(LooperAction action)
{
    public LooperAction Action { get; } = action;
    public override string ToString() => LooperActionNames.Describe(Action);
}

/// <summary>
/// The main window's view model, a copy of the WPF one (CodeLooper.App/ViewModels/MainViewModel.cs) that knows no UI
/// framework: states and colour roles instead of brushes, <see cref="IUiThread"/> instead of WPF's dispatcher,
/// <see cref="IDialogs"/> instead of message boxes and file dialogs. Keep the texts and the logic the same as in the
/// WPF one. The settings and calibration windows get their own view models (<see cref="CreateSettings"/>,
/// <see cref="CreateCalibration"/>); the WPF app has that code in its windows. The preset editor's model
/// (<see cref="CreatePresetEditor"/>) is the WPF one moved over.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IUiThread _ui;
    private readonly IDialogs _dialogs;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTick;
    private double _lastStats;
    private double _inHold, _outHold;
    private double _lastSyncedDelayMs = -1;
    private long _lastCycle = -1;
    private double _lastBeats;
    private long _lastGlitches = -1;
    private StreamWriter? _midiFile;
    private double _lastGlitchAt = double.NegativeInfinity;

    /// <param name="platform">The audio and MIDI devices.</param>
    /// <param name="ui">The UI thread.</param>
    /// <param name="dialogs">Messages, questions and file dialogs.</param>
    /// <param name="sandbox">Settings for a developer run that saves nothing and leaves the amp alone (see <see cref="LooperHost"/>).</param>
    public MainViewModel(IPlatform platform, IUiThread ui, IDialogs dialogs, Settings.AppSettings? sandbox = null)
    {
        _ui = ui;
        _dialogs = dialogs;
        Platform = platform;
        Host = new LooperHost(platform, sandbox);
        Tuner = new TunerViewModel(Host);
        Host.Log += m => Post(() => AddLog(m));
        Host.AudioStateChanged += () => Post(OnAudioStateChanged);
        Host.SelectedTrackChanged += i => Post(() => { foreach (var t in Tracks) t.IsSelected = t.Index == i; });
        Host.MidiActivity += (m, fromAmp, echo, handled) => Post(() => AddMidiLog(m, fromAmp, echo, handled));
        Host.BindingLearned += b => Post(() => OnBindingLearned(b));
        Host.Notice += m => Post(() => { Notice = m; _noticeUntil = _clock.Elapsed.TotalSeconds + 12; });
        Host.ActionExecuted += (a, _) =>
        {
            if (a == LooperAction.ToggleMetronome) Post(() => OnPropertyChanged(nameof(Metronome)));
            else if (a == LooperAction.ToggleTuner) Post(Tuner.Toggle);
        };
        Host.Amp.ProgramChanged += p => Post(() => OnProgramChanged(p));
        Host.Amp.CurrentSettingsChanged += p => Post(() => LoadAmpSettings(p));
        Host.Amp.PresetReceived += (n, p) => Post(() => OnPresetName(n, p.Name));
        Host.Amp.ConnectionChanged += () => Post(UpdateAmpStatus);
        Host.Amp.TunerNote += n => Post(() => TunerNote = NoteName(n));

        for (int i = 0; i < CodeCatalog.PresetCount; i++)
            AmpPresetOptions.Add(new PresetOption(i, $"{i + 1:00}  —"));
        TrackPresetOptions.Add(new PresetOption(-1, L.T("track.noPreset")));
        for (int i = 0; i < CodeCatalog.PresetCount; i++)
            TrackPresetOptions.Add(new PresetOption(i, $"{i + 1:00}  —"));

        foreach (var b in new[] { FxBlock.Pedal, FxBlock.Modulation, FxBlock.Delay, FxBlock.Reverb })
            FxBlocks.Add(new FxBlockViewModel(this, b));
        foreach (var b in Host.Settings.MidiBindings) Bindings.Add(b);

        LearnActions = Enum.GetValues<LooperAction>().Select(a => new ActionOption(a)).ToList();
        LearnAction = LearnActions[0];
        LearnTrackOptions = TrackChoices();
        InitPractice();
        L.Changed += OnLanguageChanged;
    }

    private static List<string> TrackChoices() =>
        [L.T("foot.selectedTrack"), .. Enumerable.Range(1, 8).Select(i => L.F("foot.trackN", i))];

    // ------------------------------------------------------------------ language

    public IReadOnlyList<LanguageInfo> Languages => L.Languages;

    public LanguageInfo SelectedLanguage
    {
        get => L.Current;
        set
        {
            if (value is null || value.Code == L.Language) return;
            Host.Settings.Language = value.Code;
            Host.SaveSettings();
            L.SetLanguage(value.Code);
        }
    }

    /// <summary>Texts made in code follow the language too: lists are rebuilt (keeping the choice) and every text property is re-read.</summary>
    private void OnLanguageChanged()
    {
        foreach (var o in RecordLengthOptions) o.Refresh();
        foreach (var o in AccuracyOptions) o.Refresh();
        if (_offer is not null) RestoreOffer = OfferText(_offer);
        int learn = LearnTrackIndex;
        LearnTrackOptions = TrackChoices();
        OnPropertyChanged(nameof(LearnTrackOptions));
        LearnTrackIndex = learn;
        var action = LearnAction.Action;
        LearnActions = Enum.GetValues<LooperAction>().Select(a => new ActionOption(a)).ToList();
        OnPropertyChanged(nameof(LearnActions));
        LearnAction = LearnActions.First(a => a.Action == action);
        foreach (var o in DelaySyncOptions) o.Refresh();
        // Swapping the "no preset" item clears the selection of the tracks showing it; that must not reach the settings.
        IsRelabeling = true;
        try
        {
            TrackPresetOptions[0] = new PresetOption(-1, L.T("track.noPreset"));
            foreach (var t in Tracks) t.RefreshTexts();
        }
        finally { IsRelabeling = false; }
        Bindings.Clear();
        foreach (var b in Host.Settings.MidiBindings) Bindings.Add(b);
        foreach (var f in FxBlocks) f.RefreshTexts();
        foreach (var k in Knobs) k.RefreshText();
        Tuner.RefreshTexts();
        _lastCycle = -1;
        _lastSyncedDelayMs = -1;
        UpdateAmpStatus();
        UpdateAudioStats();
        if (Host.Amp.Current is { } current) LoadAmpSettings(current);
        RefreshPracticeTexts();
        OnPropertyChanged(string.Empty);
    }

    public LooperHost Host { get; }

    /// <summary>The system's devices: the settings list them.</summary>
    internal IPlatform Platform { get; }

    /// <summary>The settings window's model, filled from the settings as they are now.</summary>
    public SettingsViewModel CreateSettings() => new(this, _dialogs);

    /// <summary>The calibration window's model.</summary>
    public CalibrationViewModel CreateCalibration() => new(Host);

    /// <summary>The preset editor's model: it reads the amp at once (nothing is written until the player stores).</summary>
    public PresetEditorViewModel CreatePresetEditor() => new(Host, _ui, _dialogs);

    public TunerViewModel Tuner { get; }

    public ObservableCollection<TrackViewModel> Tracks { get; } = new();
    public ObservableCollection<FxBlockViewModel> FxBlocks { get; } = new();
    public ObservableCollection<PresetOption> AmpPresetOptions { get; } = new();
    public ObservableCollection<PresetOption> TrackPresetOptions { get; } = new();
    public ObservableCollection<MidiBinding> Bindings { get; } = new();
    public ObservableCollection<string> MidiLog { get; } = new();
    public ObservableCollection<string> AppLog { get; } = new();
    internal bool IsSyncingAmp { get; private set; }
    internal bool IsRelabeling { get; private set; }

    // ------------------------------------------------------------------ status

    [ObservableProperty] private string _audioStatus = L.T("audio.notStarted");
    [ObservableProperty] private StatusLevel _audioLevel;
    [ObservableProperty] private string _audioDetails = "";
    [ObservableProperty] private string _ampStatus = L.T("code.notConnected");
    [ObservableProperty] private StatusLevel _ampLevel;
    [ObservableProperty] private double _inputLevel;
    [ObservableProperty] private double _outputLevel;
    [ObservableProperty] private string _cycleText = L.T("main.noCycle");
    [ObservableProperty] private string _tempoText = "120.0";
    [ObservableProperty] private int _beatIndex;
    [ObservableProperty] private int _beatsPerBarView = 4;
    [ObservableProperty] private string _beatText = "";
    [ObservableProperty] private string _learnStatus = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TunerText))]
    private string _tunerNote = "";

    public string TunerText => L.F("code.tuner", TunerNote);

    // ------------------------------------------------------------------ transport settings (two-way)

    public bool Metronome
    {
        get => Host.Settings.Metronome;
        set
        {
            Host.Settings.Metronome = value;
            if (Host.Engine is { } e)
            {
                e.Metronome.Enabled = value;
                if (value && e.CycleLength == 0) e.Post(CommandType.ResetMetronome);
            }
            OnPropertyChanged();
            Host.SaveSettings();
        }
    }

    public double MetronomeVolume
    {
        get => Host.Settings.MetronomeVolume * 100;
        set { Host.Settings.MetronomeVolume = value / 100; if (Host.Engine is { } e) e.Metronome.Volume = (float)(value / 100); OnPropertyChanged(); }
    }

    public bool FixedTempo
    {
        get => Host.Settings.FixedTempo;
        set
        {
            Host.Settings.FixedTempo = value;
            Host.ApplyEngineSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RecordLengthFirstLoopByPress));
            Host.SaveSettings();
        }
    }

    // ------------------------------------------------------------------ recording aids

    private static readonly int[] RecordBarChoices = [0, 1, 2, 4, 8, 16];

    public IReadOnlyList<TextOption> RecordLengthOptions { get; } =
        RecordBarChoices.Select(b => new TextOption(() => b == 0 ? L.T("opt.byPress") : L.P("unit.bars", b))).ToList();

    /// <summary>Set recording length: index into "by press", 1, 2, 4, 8, 16 bars.</summary>
    public int RecordLengthIndex
    {
        get => Math.Max(0, Array.IndexOf(RecordBarChoices, Host.Settings.RecordBars));
        set
        {
            if (value < 0 || value >= RecordBarChoices.Length) return;
            Host.Settings.RecordBars = RecordBarChoices[value];
            Host.ApplyEngineSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(RecordLengthFirstLoopByPress));
            Host.SaveSettings();
        }
    }

    /// <summary>A set length, but free tempo: the first loop still ends at the press (its bar is not known before).</summary>
    public bool RecordLengthFirstLoopByPress => Host.Settings.RecordBars > 0 && !Host.Settings.FixedTempo;

    public bool StartOnSound
    {
        get => Host.Settings.StartOnSound;
        set { Host.Settings.StartOnSound = value; Host.ApplyEngineSettings(); OnPropertyChanged(); Host.SaveSettings(); }
    }

    public bool CountIn
    {
        get => Host.Settings.CountIn;
        set { Host.Settings.CountIn = value; Host.ApplyEngineSettings(); OnPropertyChanged(); Host.SaveSettings(); }
    }

    public bool QuantizeToCycle
    {
        get => Host.Settings.QuantizeToCycle;
        set { Host.Settings.QuantizeToCycle = value; Host.ApplyEngineSettings(); OnPropertyChanged(); Host.SaveSettings(); }
    }

    public bool FlowDubFirst
    {
        get => Host.Settings.Flow == RecordFlow.RecordDubPlay;
        set
        {
            Host.Settings.Flow = value ? RecordFlow.RecordDubPlay : RecordFlow.RecordPlayDub;
            Host.ApplyEngineSettings();
            OnPropertyChanged();
            OnPropertyChanged(nameof(FlowText));
            Host.SaveSettings();
        }
    }

    public string FlowText => L.T(FlowDubFirst ? "flow.dubFirst" : "flow.playFirst");

    [RelayCommand] private void ToggleFlow() => FlowDubFirst = !FlowDubFirst;

    public bool SmartLoop
    {
        get => Host.Settings.SmartLoop;
        set { Host.Settings.SmartLoop = value; OnPropertyChanged(); Host.SaveSettings(); }
    }

    /// <summary>How evenly you play (loose, even, very even), under the smart loop switch: how strictly the smart
    /// loop and "loop what I played" compare the passes of a phrase.</summary>
    public IReadOnlyList<TextOption> AccuracyOptions { get; } = Enum.GetValues<Analysis.PlayerAccuracy>()
        .Select(a => new TextOption(() => L.T("accuracy." + a.ToString().ToLowerInvariant()))).ToList();

    public int AccuracyIndex
    {
        get => (int)(Enum.TryParse<Analysis.PlayerAccuracy>(Host.Settings.PlayerAccuracy, out var a) ? a : Analysis.PlayerAccuracy.Steady);
        set
        {
            if (value < 0 || value >= AccuracyOptions.Count) return; // the list being rebuilt
            Host.Settings.PlayerAccuracy = ((Analysis.PlayerAccuracy)value).ToString();
            OnPropertyChanged();
            Host.SaveSettings();
        }
    }

    [RelayCommand] private void CaptureRecent() => Host.Execute(LooperAction.CaptureRecent);

    private double _noticeUntil;

    /// <summary>Latest smart-loop result, shown under the transport for a few seconds.</summary>
    [ObservableProperty] private string _notice = "";

    public double Bpm
    {
        get => Host.Engine?.Bpm ?? Host.Settings.Bpm;
        set
        {
            if (value is < 30 or > 300) return;
            if (Host.Engine is { } e)
            {
                e.Bpm = value;
                if (e.CycleLength == 0) { Host.Settings.Bpm = value; Host.SaveSettings(); }
            }
            else
            {
                Host.Settings.Bpm = value;
            }
            OnPropertyChanged();
        }
    }

    public double BeatsPerCycle
    {
        get => Host.Engine?.BeatsPerCycle ?? 4;
        set
        {
            if (Host.Engine is { } e && value >= 1) e.BeatsPerCycle = Math.Round(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(Bpm));
        }
    }

    [RelayCommand] private void BeatsDouble() => BeatsPerCycle = Math.Min(256, BeatsPerCycle * 2);
    [RelayCommand] private void BeatsHalve() => BeatsPerCycle = Math.Max(1, Math.Round(BeatsPerCycle / 2));
    [RelayCommand] private void BeatsPlus() => BeatsPerCycle += 1;
    [RelayCommand] private void BeatsMinus() => BeatsPerCycle = Math.Max(1, BeatsPerCycle - 1);

    public IReadOnlyList<int> BeatsPerBarOptions { get; } = [2, 3, 4, 5, 6, 7, 8, 9, 12];

    public int BeatsPerBar
    {
        get => Host.Settings.BeatsPerBar;
        set
        {
            Host.Settings.BeatsPerBar = Math.Clamp(value, 1, 16);
            Host.ApplyEngineSettings();
            OnPropertyChanged();
            Host.SaveSettings();
        }
    }

    public double MasterGainDb
    {
        get => Host.Settings.MasterGainDb;
        set { Host.Settings.MasterGainDb = Math.Round(value, 1); Host.ApplyEngineSettings(); OnPropertyChanged(); OnPropertyChanged(nameof(MasterGainText)); }
    }

    public string MasterGainText => L.F("unit.db", MasterGainDb);

    public double InputGainDb
    {
        get => Host.Settings.InputGainDb;
        set { Host.Settings.InputGainDb = Math.Round(value, 1); Host.ApplyEngineSettings(); OnPropertyChanged(); OnPropertyChanged(nameof(InputGainText)); }
    }

    public string InputGainText => L.F("unit.db", InputGainDb);

    // ------------------------------------------------------------------ CODE panel

    [ObservableProperty] private string _presetNumber = "--";
    [ObservableProperty] private string _presetName = "";
    [ObservableProperty] private string _ampModel = "";
    [ObservableProperty] private string _cabinet = "";
    public IReadOnlyList<KnobValue> Knobs { get; } =
        [new("GAIN"), new("BASS"), new("MIDDLE"), new("TREBLE"), new("VOLUME"), new("PRESENCE"), new("RESONANCE")];
    [ObservableProperty] private bool _ampConnected;

    /// <summary>The preset the CODE panel shows in a demo without the amp (guide pictures).</summary>
    private int? _demoProgram;

    public int SelectedAmpPreset
    {
        get => _demoProgram ?? Host.Amp.CurrentProgram;
        set
        {
            if (value < 0 || value == Host.Amp.CurrentProgram || IsSyncingAmp) return;
            Host.Amp.SelectPreset(value);
        }
    }

    public IReadOnlyList<DelaySyncOption> DelaySyncOptions { get; } =
    [
        new(2, () => "1/2"), new(1, () => "1/4"), new(0.75, () => L.T("delay.dotted8")), new(2.0 / 3, () => L.T("delay.triplet4")),
        new(0.5, () => "1/8"), new(1.0 / 3, () => L.T("delay.triplet8")), new(0.25, () => "1/16"),
    ];

    public bool DelaySync
    {
        get => Host.Settings.DelaySync;
        set { Host.Settings.DelaySync = value; _lastSyncedDelayMs = -1; OnPropertyChanged(); Host.SaveSettings(); }
    }

    public DelaySyncOption? DelaySyncOption
    {
        get => DelaySyncOptions.FirstOrDefault(o => Math.Abs(o.Beats - Host.Settings.DelaySyncBeats) < 1e-6) ?? DelaySyncOptions[2];
        set
        {
            if (value is null) return;
            Host.Settings.DelaySyncBeats = value.Beats;
            _lastSyncedDelayMs = -1;
            OnPropertyChanged();
            Host.SaveSettings();
        }
    }

    [ObservableProperty] private string _delaySyncText = "";

    public bool RecallPresetOnRecord
    {
        get => Host.Settings.RecallPresetOnRecord;
        set { Host.Settings.RecallPresetOnRecord = value; OnPropertyChanged(); Host.SaveSettings(); }
    }

    [RelayCommand] private void NextPreset() => Host.Execute(LooperAction.NextPreset);
    [RelayCommand] private void PreviousPreset() => Host.Execute(LooperAction.PreviousPreset);

    [RelayCommand]
    private void ReconnectAmp()
    {
        if (Host.IsSandbox) return;
        Host.Amp.Disconnect();
        Host.ConnectAmp();
        UpdateAmpStatus();
    }

    // ------------------------------------------------------------------ footswitch / MIDI learn

    public IReadOnlyList<ActionOption> LearnActions { get; private set; }
    public IReadOnlyList<string> LearnTrackOptions { get; private set; }
    [ObservableProperty] private ActionOption _learnAction;
    [ObservableProperty] private int _learnTrackIndex;
    [ObservableProperty] private bool _learnRevert = true;
    [ObservableProperty] private bool _isLearning;
    [ObservableProperty] private MidiBinding? _selectedBinding;

    [RelayCommand]
    private void StartLearn()
    {
        Host.BeginLearn(LearnAction.Action, LearnTrackIndex - 1, LearnRevert);
        IsLearning = true;
        LearnStatus = L.F("foot.learnPrompt", LearnAction);
    }

    [RelayCommand]
    private void CancelLearn()
    {
        Host.CancelLearn();
        IsLearning = false;
        LearnStatus = "";
    }

    [RelayCommand]
    private void RemoveBinding(MidiBinding? binding)
    {
        binding ??= SelectedBinding;
        if (binding is null) return;
        Bindings.Remove(binding);
        Host.Settings.MidiBindings.Remove(binding);
        Host.SaveSettings();
    }

    [RelayCommand]
    private void LoadFxModePreset()
    {
        Host.Settings.MidiBindings = MidiBinding.CodeFxModePreset();
        Bindings.Clear();
        foreach (var b in Host.Settings.MidiBindings) Bindings.Add(b);
        Host.SaveSettings();
        AddLog(L.T("log.footDefaults"));
    }

    [RelayCommand]
    private void ClearMidiLog() => MidiLog.Clear();

    private void OnBindingLearned(MidiBinding binding)
    {
        // replace an existing binding for the same trigger
        var existing = Host.Settings.MidiBindings.Where(b => b.Trigger == binding.Trigger).ToList();
        foreach (var e in existing) { Host.Settings.MidiBindings.Remove(e); Bindings.Remove(e); }
        Host.Settings.MidiBindings.Add(binding);
        Bindings.Add(binding);
        Host.SaveSettings();
        IsLearning = false;
        LearnStatus = L.F("foot.assigned", binding.TriggerText, binding.ActionText);
    }

    // ------------------------------------------------------------------ transport commands

    [RelayCommand] private void PlayAll() => Host.Execute(LooperAction.PlayAll);
    [RelayCommand] private void StopAll() => Host.Execute(LooperAction.StopAll);
    [RelayCommand] private void Restart() => Host.Execute(LooperAction.Restart);

    [RelayCommand]
    private async Task ClearAll()
    {
        if (Host.Engine?.Tracks.Any(t => t.Length > 0) == true && !await _dialogs.Ask(L.T("ask.clearAll")))
            return;
        Host.Execute(LooperAction.ClearAll);
    }

    [RelayCommand]
    private void RestartAudio()
    {
        Host.JournalOnly("Restart audio (the player).");
        Host.StartAudio();
        RebuildTracks();
    }

    // ------------------------------------------------------------------ sessions

    [RelayCommand]
    private async Task SaveSession()
    {
        var engine = Host.Engine;
        if (engine is null || engine.Tracks.All(t => t.Length == 0))
        {
            await _dialogs.Message(L.T("msg.nothingToSave"));
            return;
        }
        string? file = await _dialogs.SaveFile(L.T("dlg.saveSession"), EnsureDir(SessionStore.DefaultRoot),
                                               DateTime.Now.ToString("yyyy-MM-dd HH-mm"), FileKind.Session);
        if (file is null) return;
        string folder = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file));
        try
        {
            var names = Enumerable.Range(0, CodeCatalog.PresetCount).Select(i => Host.Amp.PresetNames[i]).ToList();
            var info = SessionStore.Save(folder, engine, Host.Settings.TrackPresets, names);
            Host.Settings.LastSessionFolder = folder;
            Host.SaveSettings();
            AddLog(L.F("log.sessionSaved", folder, L.P("unit.tracks", info.Tracks.Count)));
        }
        catch (Exception ex)
        {
            await _dialogs.Message(L.F("msg.saveFailed", ex.Message), error: true);
        }
    }

    [RelayCommand]
    private async Task LoadSession()
    {
        var engine = Host.Engine;
        if (engine is null) { await _dialogs.Message(L.T("msg.startAudioFirst")); return; }
        string? file = await _dialogs.OpenFile(L.T("dlg.openSession"), EnsureDir(SessionStore.DefaultRoot), FileKind.Session);
        if (file is null) return;
        try
        {
            var folder = Path.GetDirectoryName(file)!;
            var info = SessionStore.Load(folder, engine);
            foreach (var t in info.Tracks)
                if (t.Index < Host.Settings.TrackPresets.Length) Host.Settings.TrackPresets[t.Index] = t.CodePreset;
            Host.Settings.LastSessionFolder = folder;
            Host.SaveSettings();
            foreach (var t in Tracks) t.RefreshPresetSelection();
            AddLog(L.F("log.sessionLoaded", folder));
        }
        catch (Exception ex)
        {
            await _dialogs.Message(L.F("msg.openFailed", ex.Message), error: true);
        }
    }

    [RelayCommand]
    private async Task ExportMix()
    {
        var engine = Host.Engine;
        if (engine is null || engine.Tracks.All(t => t.Length == 0)) { await _dialogs.Message(L.T("msg.noTracks")); return; }
        string? file = await _dialogs.SaveFile(L.T("dlg.exportMix"),
                                               EnsureDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CODE Looper")),
                                               $"loop {DateTime.Now:yyyy-MM-dd HH-mm}.wav", FileKind.Wav);
        if (file is null) return;
        try
        {
            double sec = SessionStore.ExportMix(file, engine);
            AddLog(L.F("log.exported", sec, file));
        }
        catch (Exception ex)
        {
            await _dialogs.Message(L.F("msg.exportFailed", ex.Message), error: true);
        }
    }

    private static string EnsureDir(string path)
    {
        try { Directory.CreateDirectory(path); } catch { }
        return path;
    }

    // ------------------------------------------------------------------ lifecycle

    public void Start()
    {
        AddLog(L.T("log.started"));
        StartPower();
        Host.StartAudio();
        RebuildTracks();
        if (!Host.IsSandbox)
        {
            if (!Host.ConnectAmp())
                AddLog(L.T("log.noAmp"));
            Host.ConnectExtraMidi();
        }
        UpdateAmpStatus();
        OfferAutosave();
    }

    // ------------------------------------------------------------------ autosave

    private readonly Autosave _autosave = new(Path.Combine(Settings.AppSettings.Folder, "Autosave"));
    private SessionInfo? _offer;
    private int _autosaveSignature;
    private bool _autosaveDirty;
    private double _autosaveDirtyAt;
    private Task? _autosaveTask;

    /// <summary>Loops of last time not restored yet (empty = no offer).</summary>
    [ObservableProperty] private string _restoreOffer = "";

    private bool AutosaveActive => !Host.Silent && !Host.IsSandbox && Host.Settings.Autosave;

    private static string OfferText(SessionInfo info) =>
        L.F("autosave.offer", L.P("unit.tracks", info.Tracks.Count), info.Saved.ToString("g", L.Culture));

    private void OfferAutosave()
    {
        if (!AutosaveActive) return;
        _offer = _autosave.Pending();
        if (_offer is not null) RestoreOffer = OfferText(_offer);
    }

    /// <summary>Developer check of the offer's look (snapshot runs): nothing on disk is read or changed.</summary>
    internal void ShowOfferDemo()
    {
        _offer = new SessionInfo { Saved = new DateTime(2026, 12, 14, 21, 40, 0), Tracks = [new(), new(), new()] };
        RestoreOffer = OfferText(_offer);
    }

    private void CloseOffer()
    {
        _offer = null;
        RestoreOffer = "";
    }

    [RelayCommand]
    private async Task RestoreAutosave()
    {
        var engine = Host.Engine;
        string? folder = _autosave.LatestFolder;
        if (_offer is null || engine is null || folder is null || !AutosaveActive) { CloseOffer(); return; }
        if (engine.Tracks.Any(t => t.State != TrackState.Empty) && !await _dialogs.Ask(L.T("autosave.replace")))
            return;
        try
        {
            var info = SessionStore.Load(folder, engine);
            foreach (var t in info.Tracks)
                if (t.Index < Host.Settings.TrackPresets.Length) Host.Settings.TrackPresets[t.Index] = t.CodePreset;
            Host.SaveSettings();
            foreach (var t in Tracks) t.RefreshPresetSelection();
            AddLog(L.F("log.autosaveRestored", L.P("unit.tracks", info.Tracks.Count)));
        }
        catch (Exception ex)
        {
            await _dialogs.Message(L.F("msg.openFailed", ex.Message), error: true);
        }
        CloseOffer();
    }

    [RelayCommand]
    private void HideAutosave()
    {
        try { _autosave.Dismiss(); }
        catch (Exception ex) { AddLog(L.F("log.autosaveFailed", ex.Message)); }
        CloseOffer();
    }

    private static int Signature(LooperEngine e, int?[] presets)
    {
        var h = new HashCode();
        h.Add(e.CycleLength);
        h.Add(e.BeatsPerCycle);
        foreach (var t in e.Tracks)
        {
            h.Add(t.Version);
            h.Add(t.Length);
            h.Add(t.Volume);
            h.Add(t.Pan);
            h.Add(t.Feedback);
            h.Add(t.Mute);
            h.Add(t.Reverse);
            h.Add(t.Sync);
        }
        foreach (var p in presets) h.Add(p);
        return h.ToHashCode();
    }

    /// <summary>
    /// Twice a second: once the loops changed and then stayed as they are for two seconds, with nothing being
    /// recorded, they are saved in the background. An empty looper keeps the last save.
    /// </summary>
    private void AutosaveTick(double now)
    {
        var e = Host.Engine;
        if (e is null || !AutosaveActive || _autosaveTask is { IsCompleted: false }) return;
        int sig = Signature(e, Host.Settings.TrackPresets);
        if (sig != _autosaveSignature)
        {
            _autosaveSignature = sig;
            _autosaveDirty = true;
            _autosaveDirtyAt = now;
            return;
        }
        if (!_autosaveDirty || now - _autosaveDirtyAt < 2) return;
        if (e.Tracks.Any(t => t.State is TrackState.Recording or TrackState.Overdubbing or TrackState.Armed || t.IsFinishing)) return;
        _autosaveDirty = false;
        if (!e.Tracks.Any(t => t.Length > 0)) return;
        _autosaveTask = Task.Run(SaveAutosaveJob(e));
    }

    /// <summary>The save itself, for any thread. Loops of last time nobody answered for are kept as a session first.</summary>
    private Action SaveAutosaveJob(LooperEngine e)
    {
        bool archive = _offer is not null;
        if (archive) CloseOffer();
        var presets = Host.Settings.TrackPresets.ToArray();
        var names = Enumerable.Range(0, CodeCatalog.PresetCount).Select(i => Host.Amp.PresetNames[i]).ToList();
        return () =>
        {
            try
            {
                if (archive && _autosave.Archive(SessionStore.DefaultRoot) is { } kept)
                    Post(() => AddLog(L.F("log.autosaveKept", kept)));
                int saved = _autosave.Save(e, presets, names);
                if (saved > 0) Host.JournalOnly($"Autosave: {saved} track(s) saved.");
            }
            catch (Exception ex)
            {
                Post(() => AddLog(L.F("log.autosaveFailed", ex.Message)));
            }
        };
    }

    /// <summary>On exit: the last changes are saved too (also an overdub in progress, as it is now).</summary>
    private void SaveAutosaveOnExit()
    {
        var e = Host.Engine;
        if (e is null || !AutosaveActive) return;
        try { _autosaveTask?.Wait(5000); } catch { }
        bool changed = _autosaveDirty || Signature(e, Host.Settings.TrackPresets) != _autosaveSignature;
        if (!changed || !e.Tracks.Any(t => t.Length > 0 && !t.IsFinishing)) return;
        SaveAutosaveJob(e)();
    }

    public void RebuildTracks()
    {
        Tracks.Clear();
        var engine = Host.Engine;
        if (engine is null) return;
        var presets = Host.Settings.TrackPresets;
        if (presets.Length < engine.Tracks.Count)
            Host.Settings.TrackPresets = [.. presets, .. new int?[engine.Tracks.Count - presets.Length]];
        foreach (var t in engine.Tracks)
            Tracks.Add(new TrackViewModel(this, t) { IsSelected = t.Index == Host.SelectedTrack });
        OnPropertyChanged(nameof(Bpm));
        OnPropertyChanged(nameof(BeatsPerCycle));
    }

    /// <summary>Called every rendered frame.</summary>
    public void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTick, 0.001, 0.25);
        _lastTick = now;

        if (Notice.Length > 0 && now > _noticeUntil) Notice = "";
        Tuner.Tick(now);
        WatchSleep(now);

        var engine = Host.Engine;
        if (engine is null) return;
        long t = engine.EstimateNow();
        long cycle = engine.CycleLength;
        foreach (var tr in Tracks) tr.Update(t, cycle, engine.SampleRate, Host.Settings.Flow, dt);
        PracticeTick(engine, now);

        _inHold = Math.Max(engine.TakeInputPeak(), _inHold * Math.Pow(0.05, dt));
        _outHold = Math.Max(engine.TakeOutputPeak(), _outHold * Math.Pow(0.05, dt));
        InputLevel = _inHold;
        OutputLevel = _outHold;

        // tempo & beat
        double bpm = engine.Bpm;
        TempoText = $"{bpm:0.0}";
        BeatsPerBarView = engine.Metronome.BeatsPerBar;
        if (cycle > 0)
        {
            double beatLen = cycle / engine.BeatsPerCycle;
            long rel = LooperMathUi.Mod(t - engine.CycleAnchor, cycle);
            int beat = (int)(rel / beatLen);
            BeatIndex = beat % Math.Max(1, BeatsPerBarView);
            BeatText = $"{beat + 1} / {engine.BeatsPerCycle:0}";
            if (cycle != _lastCycle || engine.BeatsPerCycle != _lastBeats)
            {
                _lastCycle = cycle;
                _lastBeats = engine.BeatsPerCycle;
                CycleText = L.F("main.cycle", cycle / (double)engine.SampleRate, L.P("unit.beats", (long)Math.Round(engine.BeatsPerCycle)));
                OnPropertyChanged(nameof(Bpm));
                OnPropertyChanged(nameof(BeatsPerCycle));
            }
        }
        else if (_lastCycle != 0)
        {
            _lastCycle = 0;
            CycleText = L.T("main.noCycle");
            BeatText = "";
            BeatIndex = -1;
            OnPropertyChanged(nameof(Bpm));
        }

        if (now - _lastStats > 0.5)
        {
            _lastStats = now;
            UpdateAudioStats();
            SyncDelayToTempo(bpm);
            AutosaveTick(now);
        }
    }

    private void SyncDelayToTempo(double bpm)
    {
        if (!Host.Settings.DelaySync || !Host.Amp.IsConnected || bpm <= 0)
        {
            DelaySyncText = "";
            return;
        }
        double ms = Math.Round(60000.0 / bpm * Host.Settings.DelaySyncBeats);
        while (ms > CodeCC.MaxDelayMs) ms /= 2;
        DelaySyncText = L.F("code.delaySyncText", ms, bpm);
        if (Math.Abs(ms - _lastSyncedDelayMs) >= 1)
        {
            _lastSyncedDelayMs = ms;
            Host.Amp.SetDelayTimeMs((int)ms);
        }
    }

    private void UpdateAudioStats()
    {
        var audio = Host.Audio;
        if (audio is null || !audio.IsRunning)
        {
            AudioStatus = L.T(Host.AudioError is null ? "audio.stopped" : "audio.error");
            AudioLevel = StatusLevel.Error;
            AudioDetails = Host.AudioError ?? "";
            return;
        }
        var s = audio.Stats;
        double rt = (Host.Engine!.InputLatencyFrames + Host.Engine.OutputLatencyFrames) * 1000.0 / s.SampleRate;
        AudioStatus = L.F("audio.status", s.SampleRate / 1000.0, L.T(s.Exclusive ? "audio.exclusiveShort" : "audio.sharedShort"), s.InputLatencyMs, s.OutputLatencyMs, s.CpuLoad * 100);
        long glitches = s.Underruns + s.Overruns;
        if (glitches != _lastGlitches)
        {
            if (_lastGlitches >= 0 && glitches > _lastGlitches) _lastGlitchAt = _clock.Elapsed.TotalSeconds;
            _lastGlitches = glitches;
        }
        bool recentGlitch = _clock.Elapsed.TotalSeconds - _lastGlitchAt < 5;
        AudioLevel = recentGlitch ? StatusLevel.Warning : StatusLevel.Ok;
        AudioDetails = L.F("audio.details", audio.CaptureName, s.CaptureFormat, audio.RenderName, s.RenderFormat, rt,
                           Host.Settings.CurrentLatencyOffsetMs, s.Underruns, s.Overruns, s.Drops);
    }

    private void OnAudioStateChanged()
    {
        _lastGlitches = -1;
        UpdateAudioStats();
        if (Host.Engine is not null && (Tracks.Count != Host.Engine.Tracks.Count || (Tracks.Count > 0 && Tracks[0].Track != Host.Engine.Tracks[0])))
            RebuildTracks();
    }

    // ------------------------------------------------------------------ CODE state

    private void UpdateAmpStatus()
    {
        AmpConnected = Host.Amp.IsConnected;
        AmpStatus = AmpConnected ? L.F("code.connected", Host.Amp.InputName) : L.T("code.notConnected");
        AmpLevel = AmpConnected ? StatusLevel.Ok : StatusLevel.Error;
    }

    private void OnProgramChanged(int program)
    {
        _lastSyncedDelayMs = -1; // a new preset brings its own delay time
        PresetNumber = program >= 0 ? $"{program + 1:00}" : "--";
        PresetName = program >= 0 ? Host.Amp.PresetNames[program] ?? "" : "";
        IsSyncingAmp = true;
        OnPropertyChanged(nameof(SelectedAmpPreset));
        IsSyncingAmp = false;
    }

    private void LoadAmpSettings(CodePreset p)
    {
        IsSyncingAmp = true;
        try
        {
            if (!string.IsNullOrWhiteSpace(p.Name)) PresetName = p.Name;
            AmpModel = $"{p.TypeName(FxBlock.Amp)}{(p.IsEnabled(FxBlock.Amp) ? "" : L.T("code.off"))}";
            Cabinet = $"{p.TypeName(FxBlock.Cabinet)} · {p.TypeName(FxBlock.PowerAmp)}";
            int[] values = [p.Gain, p.Bass, p.Middle, p.Treble, p.Volume, p.Presence, p.Resonance];
            for (int i = 0; i < Knobs.Count; i++) Knobs[i].Value = values[i];
            foreach (var fx in FxBlocks) fx.Load(p);
            if (Host.Amp.CurrentProgram >= 0) PresetNumber = $"{Host.Amp.CurrentProgram + 1:00}";
            OnPropertyChanged(nameof(SelectedAmpPreset));
        }
        finally
        {
            IsSyncingAmp = false;
        }
    }

    private void OnPresetName(int n, string name)
    {
        if (n < 0 || n >= CodeCatalog.PresetCount) return;
        IsSyncingAmp = true;
        AmpPresetOptions[n] = new PresetOption(n, $"{n + 1:00}  {name}");
        TrackPresetOptions[n + 1] = new PresetOption(n, $"{n + 1:00}  {name}");
        OnPropertyChanged(nameof(SelectedAmpPreset));
        IsSyncingAmp = false;
        if (n == Host.Amp.CurrentProgram) PresetName = name;
        foreach (var t in Tracks)
            if (t.PresetKey == n) t.RefreshPresetSelection();
    }

    /// <summary>
    /// The CODE panel filled from <paramref name="presets"/> as if the amp were connected, for the guide pictures of a
    /// sandbox run: nothing is sent anywhere.
    /// </summary>
    internal void ShowAmpDemo(IReadOnlyList<CodePreset> presets, int current)
    {
        for (int i = 0; i < presets.Count; i++) OnPresetName(i, presets[i].Name);
        _demoProgram = current;
        LoadAmpSettings(presets[current]);
        PresetNumber = $"{current + 1:00}";
        PresetName = presets[current].Name;
        AmpConnected = true;
        AmpStatus = L.F("code.connected", "CODE");
        AmpLevel = StatusLevel.Ok;
    }

    // ------------------------------------------------------------------ logs

    private void AddLog(string message)
    {
        AppLog.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");
        while (AppLog.Count > 300) AppLog.RemoveAt(AppLog.Count - 1);
    }

    private void AddMidiLog(MidiMessage m, bool fromAmp, bool echo, bool handled)
    {
        if (m.Kind == MidiKind.SysEx)
        {
            // SysEx is mostly preset data we asked for; keep it out of the list but in the file for diagnosis
            var b = m.SysEx ?? [];
            string head = string.Join(" ", b.Take(12).Select(x => x.ToString("X2")));
            WriteMidiFile($"{DateTime.Now:HH:mm:ss.fff}  {(fromAmp ? "CODE" : "MIDI")}  SysEx {b.Length} bytes: {head}{(b.Length > 12 ? " …" : "")}");
            return;
        }
        string src = fromAmp ? "CODE" : "MIDI";
        string text = m.Kind == MidiKind.ControlChange && fromAmp ? $"{CodeCC.Describe(m.Data1)} = {m.Data2}  (CC {m.Data1})" : m.ToString();
        string tag = handled ? L.T("midi.handled") : echo ? L.T("midi.echo") : "";
        string line = $"{DateTime.Now:HH:mm:ss.fff}  {src}  {text}{tag}";
        MidiLog.Insert(0, line);
        while (MidiLog.Count > 300) MidiLog.RemoveAt(MidiLog.Count - 1);
        WriteMidiFile(line);
    }

    /// <summary>The MIDI monitor is also kept in a file, so footswitch traffic can be checked afterwards.</summary>
    public string MidiLogHint =>
        L.F("midi.hint", MidiLogPath);

    public static string MidiLogPath => Path.Combine(Settings.AppSettings.Folder, "midi-monitor.log");

    private void WriteMidiFile(string line)
    {
        if (Host.IsSandbox) return; // tests and pictures keep out of the player's log, as the host's journal does
        try
        {
            if (_midiFile is null)
            {
                Directory.CreateDirectory(Settings.AppSettings.Folder);
                var info = new FileInfo(MidiLogPath);
                bool append = !info.Exists || info.Length < 2_000_000;
                _midiFile = new StreamWriter(MidiLogPath, append, System.Text.Encoding.UTF8) { AutoFlush = true };
                _midiFile.WriteLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  CODE Looper, MIDI monitor ====");
            }
            _midiFile.WriteLine(line);
        }
        catch
        {
            // logging must never disturb playing
        }
    }

    private static string NoteName(int note)
    {
        string[] names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
        return $"{names[note % 12]}{note / 12 - 1}";
    }

    private void Post(Action a)
    {
        if (_ui.CheckAccess()) a();
        else _ui.Post(a);
    }

    public void Dispose()
    {
        L.Changed -= OnLanguageChanged;
        StopPower();
        SaveAutosaveOnExit();
        Host.SaveSettings();
        Host.Dispose();
        _midiFile?.Dispose();
        _midiFile = null;
    }
}

internal static class LooperMathUi
{
    public static long Mod(long a, long m)
    {
        long r = a % m;
        return r < 0 ? r + m : r;
    }
}
