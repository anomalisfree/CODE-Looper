using System.Collections.ObjectModel;
using System.Diagnostics;
using CodeLooper.Localization;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using CodeLooper.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CodeLooper.Desktop.ViewModels;

/// <summary>The status line of the editor; the theme picks its colour (<see cref="PresetEditorViewModel.StatusTone"/>).</summary>
public enum EditorStatus { Info, Ok, Warning, Error, Busy }

/// <summary>One control: a knob (0..Max) or a choice of modes.</summary>
public sealed partial class ParamViewModel : ObservableObject
{
    private readonly Action<ParamViewModel> _changed;
    private bool _quiet;

    public ParamViewModel(string id, ParamSpec spec, int value, Action<ParamViewModel> changed, int defaultValue = 50)
    {
        Id = id;
        Spec = spec;
        _changed = changed;
        _value = value;
        DefaultValue = spec.IsChoice ? 0 : Math.Min(defaultValue, spec.Max);
    }

    /// <summary>"Gain", "Pedal.2", "Delay.Time"…</summary>
    public string Id { get; }
    public ParamSpec Spec { get; }
    public string Name => Spec.Name;
    public string? Hint => Spec.HintText;
    public int Max => Spec.Max;
    public int DefaultValue { get; }
    public bool IsChoice => Spec.IsChoice;
    public string[] Choices => Spec.Choices ?? [];
    public string Text => Spec.Format(Value);
    /// <summary>The name under a column of modes, in capitals (WPF shows it in small capitals).</summary>
    public string Caption => Name.ToUpperInvariant();

    [ObservableProperty] private int _value;
    [ObservableProperty] private bool _isDimmed;

    /// <summary>Set by a choice list; -1 (no selection) is ignored.</summary>
    public int ChoiceIndex
    {
        get => Value;
        set { if (value >= 0) Value = value; }
    }

    partial void OnValueChanged(int value)
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(ChoiceIndex));
        if (!_quiet) _changed(this);
    }

    /// <summary>Shows a value that came from the preset or the amp (nothing is sent).</summary>
    internal void Show(int value)
    {
        _quiet = true;
        Value = value;
        _quiet = false;
    }
}

/// <summary>One block of the signal chain (Pedal, Amp, Mod, Delay, Reverb, Power Amp, Cab).</summary>
public sealed partial class BlockViewModel : ObservableObject
{
    private readonly PresetEditorViewModel _editor;
    private bool _quiet;

    /// <param name="rgb">The block's colour, 0xRRGGBB (the theme turns it into a brush: <c>Themes/StateBrushes.cs</c>).</param>
    public BlockViewModel(PresetEditorViewModel editor, FxBlock block, string title, string subtitle, uint rgb)
    {
        _editor = editor;
        Block = block;
        Title = title;
        Subtitle = subtitle;
        Rgb = rgb;
        Types = CodeCatalog.TypesOf(block);
    }

    public FxBlock Block { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Description => CodeParams.Describe(Block);
    public uint Rgb { get; }
    public string[] Types { get; }
    /// <summary>Type names short enough for the type buttons (the chain and tooltips show the full names).</summary>
    public string[] TypeLabels => Block == FxBlock.Pedal ? ["Distortion", "Auto Wah", "Pitch", "Comp"] : Types;
    public bool HasParams => Params.Count > 0;
    public ObservableCollection<ParamViewModel> Params { get; } = new();

    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private int _typeIndex;
    [ObservableProperty] private bool _isHighlighted;

    public string TypeName => CodeCatalog.Name(Types, TypeIndex);

    partial void OnIsOnChanged(bool value)
    {
        foreach (var p in Params) p.IsDimmed = !value;
        if (!_quiet) _editor.OnBlockSwitched(this);
    }

    partial void OnTypeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(TypeName));
        // a list shows no selection for a moment while its items change: that is no choice of the player
        if (!_quiet && value >= 0) _editor.OnBlockTypeChanged(this);
    }

    [RelayCommand]
    private void Toggle() => IsOn = !IsOn;

    [RelayCommand]
    private void Highlight() => _editor.HighlightBlock(this);

    internal void Show(bool on, int type)
    {
        _quiet = true;
        IsOn = on;
        TypeIndex = type;
        _quiet = false;
        foreach (var p in Params) p.IsDimmed = !on;
    }

    internal void SetParams(IEnumerable<ParamViewModel> list)
    {
        Params.Clear();
        foreach (var p in list)
        {
            p.IsDimmed = !IsOn;
            Params.Add(p);
        }
        OnPropertyChanged(nameof(HasParams));
    }
}

/// <summary>One preset in the amp list or in an opened file.</summary>
public sealed partial class SlotItem : ObservableObject
{
    public SlotItem(int index, int? slot, CodePreset? preset)
    {
        Index = index;
        Slot = slot;
        Preset = preset;
    }

    public int Index { get; }
    public int? Slot { get; }
    public string Number => Slot is int s ? (s + 1).ToString("00") : "—";

    [ObservableProperty] private CodePreset? _preset;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isEditing;

    public string Name => Preset?.Name is { Length: > 0 } n ? n : Preset is null ? "…" : L.T("ed.noName");
    public string Detail => Preset is null ? "" : $"{Preset.TypeName(FxBlock.Amp)} · {Preset.TypeName(FxBlock.Cabinet)}";

    partial void OnPresetChanged(CodePreset? value)
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Detail));
    }
}

/// <summary>
/// The CODE preset editor: the whole signal chain with every control, live on the amp (Control Change, nothing
/// is stored), plus storing into amp slots (with a backup and a read-back check) and preset files. The logic of the
/// WPF editor (CodeLooper.App/ViewModels/PresetEditorViewModel.cs) with three differences that come from the UI
/// framework only: the questions and file dialogs answer later (<see cref="IDialogs"/>), the check of the four
/// panel controls waits on a task instead of a WPF timer, and colours are numbers the theme turns into brushes.
/// <para>
/// The one write to the amp's memory is <see cref="ConfirmStoreCommand"/> (and <see cref="StoreAllFromFileCommand"/>
/// after its question): only the player starts it. Before the first store of a run all 100 slots are backed up,
/// before each store the slot itself, and after it the slot is read back and compared.
/// </para>
/// </summary>
public sealed partial class PresetEditorViewModel : ObservableObject, IDisposable
{
    /// <summary>How long after Gain, Treble, Presence or Resonance last moved the amp is asked whether it followed.</summary>
    private const int VerifyDelayMs = 700;

    private static string? _lastFolder;

    private readonly LooperHost? _host;
    private readonly CodeAmp? _amp;
    private readonly IUiThread _ui;
    private readonly IDialogs _dialogs;
    private readonly PresetBackup _backup;
    private readonly HashSet<string> _toVerify = new();
    private readonly List<long> _taps = new();
    private CodePreset _working = new();
    private CodePreset? _baseline;
    private int? _sourceSlot;
    private string? _sourceFile;
    private int _ignoreProgramUntil;
    private int _expectProgram = -1;
    private int _verifyRound;
    private CancellationTokenSource? _cts = new();
    private bool _quietName;

    /// <param name="host">The looper, for its amp and its log; null for pictures without one.</param>
    /// <param name="ui">The UI thread: the amp's events come on MIDI threads.</param>
    /// <param name="dialogs">The questions and the file dialogs.</param>
    /// <param name="backupFolder">Where the backups before a store go; the app's own folder unless a test gives one.</param>
    public PresetEditorViewModel(LooperHost? host, IUiThread ui, IDialogs dialogs, string? backupFolder = null)
    {
        _host = host;
        _amp = host?.Amp;
        _ui = ui;
        _dialogs = dialogs;
        _backup = new PresetBackup(backupFolder);
        BackupFolder = backupFolder ?? PresetBackup.Folder;

        Pedal = new BlockViewModel(this, FxBlock.Pedal, "PEDAL", L.T("ed.pedal"), 0xE88A2E);
        Amp = new BlockViewModel(this, FxBlock.Amp, "AMP", L.T("ed.amp"), 0xD4AF5A);
        Modulation = new BlockViewModel(this, FxBlock.Modulation, "MOD", L.T("ed.mod"), 0x4FA3E0);
        Delay = new BlockViewModel(this, FxBlock.Delay, "DELAY", L.T("ed.delay"), 0x3DBE8B);
        Reverb = new BlockViewModel(this, FxBlock.Reverb, "REVERB", L.T("ed.reverb"), 0xA77BE0);
        PowerAmp = new BlockViewModel(this, FxBlock.PowerAmp, "POWER", L.T("ed.power"), 0xC96B5A);
        Cabinet = new BlockViewModel(this, FxBlock.Cabinet, "CAB", L.T("ed.cab"), 0x9E8E70);
        Chain = [Pedal, Amp, Modulation, Delay, Reverb, PowerAmp, Cabinet];

        for (int i = 0; i < CodeCatalog.PresetCount; i++)
            Slots.Add(new SlotItem(i, i, _amp?.Presets[i]));
        StoreSlotOptions = Slots;

        if (_amp is not null)
        {
            _amp.MessageReceived += OnAmpMessage;
            _amp.ProgramChanged += OnAmpProgram;
            _amp.PresetReceived += OnAmpPreset;
            _amp.ConnectionChanged += OnAmpConnection;
        }
        ShowPreset(_working);
        _ = AttachToAmpAsync();
    }

    // ------------------------------------------------------------------ bindable state

    public BlockViewModel Pedal { get; }
    public BlockViewModel Amp { get; }
    public BlockViewModel Modulation { get; }
    public BlockViewModel Delay { get; }
    public BlockViewModel Reverb { get; }
    public BlockViewModel PowerAmp { get; }
    public BlockViewModel Cabinet { get; }
    public IReadOnlyList<BlockViewModel> Chain { get; }

    public ObservableCollection<SlotItem> Slots { get; } = new();
    public ObservableCollection<SlotItem> FileItems { get; } = new();
    public IReadOnlyList<SlotItem> StoreSlotOptions { get; }

    [ObservableProperty] private string _presetName = "";
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private string _sourceText = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusTone))] private EditorStatus _status;
    [ObservableProperty] private bool _live = true;
    [ObservableProperty] private bool _ampConnected;
    [ObservableProperty] private SlotItem? _selectedSlot;
    [ObservableProperty] private SlotItem? _selectedFileItem;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowAmp))] private bool _showFile;
    [ObservableProperty] private string _fileTitle = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NotBusy))] private bool _busy;
    [ObservableProperty] private bool _storePanelOpen;
    [ObservableProperty] private SlotItem? _storeTarget;
    [ObservableProperty] private string _storeWarning = "";

    public bool HasFile => FileItems.Count > 0;
    public bool NotBusy => !Busy;

    /// <summary>The amp's list is shown (not the opened file's).</summary>
    public bool ShowAmp
    {
        get => !ShowFile;
        set => ShowFile = !value;
    }

    /// <summary>Where the backups before a store go.</summary>
    public string BackupFolder { get; }

    /// <summary><see cref="BackupFolder"/> as shown: on the Mac the home folder is "~", as in Finder's Go menu.</summary>
    public string BackupFolderText => Home(BackupFolder);

    /// <summary>The colour of the status line: green done, amber a warning, red an error, blue at work.</summary>
    public Tone StatusTone => Status switch
    {
        EditorStatus.Ok => Tone.Playing,
        EditorStatus.Warning => Tone.Overdub,
        EditorStatus.Error => Tone.Recording,
        EditorStatus.Busy => Tone.Armed,
        _ => Tone.Muted,
    };

    private void Say(string text, EditorStatus status = EditorStatus.Info)
    {
        StatusText = text;
        Status = status;
        if (status is EditorStatus.Ok or EditorStatus.Warning or EditorStatus.Error) _host?.RaiseLog(L.F("ed.logPrefix", text));
    }

    /// <summary>The preset being edited (a copy).</summary>
    public CodePreset Working => _working.Clone();

    // ------------------------------------------------------------------ loading

    private async Task AttachToAmpAsync()
    {
        AmpConnected = _amp?.IsConnected == true;
        if (_amp is null || !_amp.IsConnected)
        {
            SourceText = L.T("ed.ampNotConnected");
            Say(L.T("ed.noAmp"), EditorStatus.Warning);
            return;
        }
        int slot = Math.Max(0, _amp.CurrentProgram);
        MarkActive(slot);
        var live = _amp.Current;
        var stored = await _amp.RequestPresetAsync(slot, 1200) ?? _amp.Presets[slot];
        live ??= await _amp.RequestCurrentSettingsAsync(1200);
        var shown = live ?? stored;
        if (shown is null)
        {
            Say(L.T("ed.noAnswer"), EditorStatus.Warning);
            return;
        }
        if (live is not null && stored is not null) live.Name = stored.Name; // live settings carry the stored name anyway
        Load(shown, stored, slot, null, sendLive: false);
        Say(IsDirty
            ? L.F("ed.changedOnAmp", slot + 1)
            : L.F("ed.attached", slot + 1, shown.Name));
        if (Slots.Any(s => s.Preset is null)) _ = FillNamesAsync();
    }

    /// <summary>Reads the slots whose names are not known yet (the list shows "…").</summary>
    private async Task FillNamesAsync()
    {
        if (_amp is null) return;
        for (int i = 0; i < CodeCatalog.PresetCount && _amp.IsConnected; i++)
            if (_amp.Presets[i] is null)
                await _amp.RequestPresetAsync(i, 700);
    }

    private void Load(CodePreset preset, CodePreset? baseline, int? slot, string? file, bool sendLive)
    {
        _working = preset.Normalized();
        _baseline = baseline?.Normalized();
        _sourceSlot = slot;
        _sourceFile = file;
        ShowPreset(_working);
        foreach (var s in Slots) s.IsEditing = slot == s.Slot && file is null;
        SourceText = file is not null
            ? L.F("ed.file", Path.GetFileName(file)) + (slot is int fs ? L.F("ed.fileSlot", fs + 1) : "")
            : slot is int s2 ? L.F("ed.ampSlot", s2 + 1) : L.T("ed.newPreset");
        UpdateDirty();
        if (sendLive && Live && _amp?.IsConnected == true) _amp.SendPresetLive(_working);
    }

    /// <summary>Shows every value of <paramref name="p"/> (nothing is sent).</summary>
    private void ShowPreset(CodePreset p)
    {
        _quietName = true;
        PresetName = p.Name;
        _quietName = false;
        foreach (var b in Chain)
        {
            b.Show(p.IsEnabled(b.Block), p.TypeOf(b.Block));
            RebuildParams(b, p);
        }
    }

    private void RebuildParams(BlockViewModel b, CodePreset p)
    {
        switch (b.Block)
        {
            case FxBlock.Amp:
                b.SetParams([
                    Panel("Gain", "ed.p.gain", p.Gain),
                    Panel("Bass", "ed.p.bass", p.Bass),
                    Panel("Middle", "ed.p.middle", p.Middle),
                    Panel("Treble", "ed.p.treble", p.Treble),
                    Panel("Volume", "ed.p.volume", p.Volume),
                    Panel("Gate", "ed.p.gate", p.GateThreshold, 0),
                ]);
                break;
            case FxBlock.PowerAmp:
                b.SetParams([
                    Panel("Presence", "ed.p.presence", p.Presence),
                    Panel("Resonance", "ed.p.resonance", p.Resonance),
                ]);
                break;
            case FxBlock.Cabinet:
                b.SetParams([]);
                break;
            default:
                var specs = CodeParams.Of(b.Block, p.TypeOf(b.Block));
                var list = new List<ParamViewModel>();
                for (int i = 0; i < specs.Count; i++)
                {
                    int n = i + 1;
                    bool time = b.Block == FxBlock.Delay && n == 1;
                    int value = time ? p.DelayTimeMs : p.Param(b.Block, n);
                    list.Add(new ParamViewModel(time ? "Delay.Time" : $"{b.Block}.{n}", specs[i], value, OnParamChanged,
                                                time ? 400 : 50));
                }
                b.SetParams(list);
                break;
        }
    }

    private ParamViewModel Panel(string name, string hint, int value, int def = 50) =>
        new(name, new ParamSpec(name, Hint: hint), value, OnParamChanged, def);

    // ------------------------------------------------------------------ edits

    partial void OnPresetNameChanged(string value)
    {
        if (_quietName) return;
        string clean = new string((value ?? "").Select(c => c is >= ' ' and < (char)0x7F ? c : '?').ToArray());
        if (clean.Length > CodePreset.NameLength) clean = clean[..CodePreset.NameLength];
        _working.Name = clean;
        if (clean != value)
        {
            _quietName = true;
            PresetName = clean;
            _quietName = false;
        }
        UpdateDirty();
    }

    private void OnParamChanged(ParamViewModel p)
    {
        int v = p.Value;
        int cc;
        switch (p.Id)
        {
            case "Gain": _working.Gain = v; cc = CodeCC.Gain; break;
            case "Bass": _working.Bass = v; cc = CodeCC.Bass; break;
            case "Middle": _working.Middle = v; cc = CodeCC.Middle; break;
            case "Treble": _working.Treble = v; cc = CodeCC.Treble; break;
            case "Volume": _working.Volume = v; cc = CodeCC.Volume; break;
            case "Gate": _working.GateThreshold = v; cc = CodeCC.GateThreshold; break;
            case "Presence": _working.Presence = v; cc = CodeCC.Presence; break;
            case "Resonance": _working.Resonance = v; cc = CodeCC.Resonance; break;
            case "Delay.Time":
                _working.DelayTimeMs = v;
                if (LiveOn) _amp!.SetDelayTimeMs(v);
                UpdateDirty();
                return;
            default:
                var parts = p.Id.Split('.');
                var block = Enum.Parse<FxBlock>(parts[0]);
                int n = int.Parse(parts[1]);
                _working.SetParam(block, n, v);
                cc = CodeParams.ParamCc(block, n);
                break;
        }
        if (LiveOn && cc >= 0)
        {
            _amp!.SendControlChange(cc, v);
            if (p.Id is "Gain" or "Treble" or "Presence" or "Resonance") ScheduleVerify(p.Id);
        }
        UpdateDirty();
    }

    internal void OnBlockSwitched(BlockViewModel b)
    {
        _working.SetEnabled(b.Block, b.IsOn);
        if (LiveOn) _amp!.SetFxEnabled(b.Block, b.IsOn);
        UpdateDirty();
    }

    internal void OnBlockTypeChanged(BlockViewModel b)
    {
        _working.SetType(b.Block, b.TypeIndex);
        RebuildParams(b, _working);
        if (LiveOn)
        {
            _amp!.SetFxType(b.Block, b.TypeIndex);
            if (b.Params.Count > 0) _ = SyncBlockAfterTypeChangeAsync(b);
        }
        UpdateDirty();
    }

    /// <summary>After a type change the amp may set its own values for the new type: show what it has.</summary>
    private async Task SyncBlockAfterTypeChangeAsync(BlockViewModel b)
    {
        await Task.Delay(250);
        var amp = _amp;
        if (amp is null) return;
        var cur = await amp.RequestCurrentSettingsAsync(1000);
        if (cur is null) return;
        _ui.Post(() =>
        {
            if (cur.TypeOf(b.Block) != _working.TypeOf(b.Block)) return;
            for (int n = 1; n <= 4; n++) _working.SetParam(b.Block, n, cur.Param(b.Block, n));
            if (b.Block == FxBlock.Delay) _working.DelayTimeMs = cur.DelayTimeMs;
            RebuildParams(b, _working);
            UpdateDirty();
        });
    }

    internal void HighlightBlock(BlockViewModel target)
    {
        foreach (var b in Chain) b.IsHighlighted = b == target;
        HighlightRequested?.Invoke(target);
    }

    /// <summary>The view scrolls the block's controls into view.</summary>
    public event Action<BlockViewModel>? HighlightRequested;

    private bool LiveOn => Live && _amp?.IsConnected == true;

    partial void OnLiveChanged(bool value)
    {
        if (value && _amp?.IsConnected == true)
        {
            _amp.SendPresetLive(_working);
            Say(L.T("ed.liveOn"));
        }
        else if (!value) Say(L.T("ed.liveOff"));
    }

    private void UpdateDirty() => IsDirty = _baseline is null || !_working.SameSettings(_baseline);

    // ------------------------------------------------------------------ checking the four panel CCs

    /// <summary>Asks the amp <see cref="VerifyDelayMs"/> after the last of these controls moved (each move starts the wait anew).</summary>
    private void ScheduleVerify(string id)
    {
        _toVerify.Add(id);
        int round = ++_verifyRound;
        _ = Task.Delay(VerifyDelayMs).ContinueWith(_ => _ui.Post(() =>
        {
            if (round == _verifyRound) _ = VerifyLiveAsync();
        }), TaskScheduler.Default);
    }

    /// <summary>
    /// Gain, Treble, Presence and Resonance have no CC in Marshall's chart: after they are turned, read the
    /// amp's live settings back and say whether it followed.
    /// </summary>
    private async Task VerifyLiveAsync()
    {
        if (_amp is null || _toVerify.Count == 0) return;
        var ids = _toVerify.ToList();
        _toVerify.Clear();
        var cur = await _amp.RequestCurrentSettingsAsync(1000);
        if (cur is null) return;
        var missed = ids.Where(id => id switch
        {
            "Gain" => cur.Gain != _working.Gain,
            "Treble" => cur.Treble != _working.Treble,
            "Presence" => cur.Presence != _working.Presence,
            "Resonance" => cur.Resonance != _working.Resonance,
            _ => false,
        }).ToList();
        if (missed.Count > 0)
            Say(L.F("ed.notLive", string.Join(", ", missed)), EditorStatus.Warning);
    }

    // ------------------------------------------------------------------ the amp

    private void OnAmpConnection() => _ui.Post(() =>
    {
        AmpConnected = _amp?.IsConnected == true;
        if (AmpConnected) _ = AttachToAmpAsync();
    });

    private void OnAmpPreset(int slot, CodePreset p) => _ui.Post(() =>
    {
        if (slot >= 0 && slot < Slots.Count) Slots[slot].Preset = p;
    });

    private void OnAmpMessage(MidiMessage msg, bool echo)
    {
        if (echo || msg.Kind != MidiKind.ControlChange) return;
        // A knob or a footswitch on the amp: show the change.
        _ui.Post(() =>
        {
            if (_sourceFile is not null || _sourceSlot != _amp?.CurrentProgram) return;
            if (!_working.ApplyControlChange(msg.Data1, msg.Data2)) return;
            ShowPreset(_working);
            UpdateDirty();
        });
    }

    private void OnAmpProgram(int program) => _ui.Post(() => _ = OnAmpProgramAsync(program));

    private async Task OnAmpProgramAsync(int program)
    {
        MarkActive(program);
        if (program == _expectProgram && Environment.TickCount < _ignoreProgramUntil)
        {
            _expectProgram = -1; // our own switch
            return;
        }
        if (IsDirty)
        {
            Say(L.F("ed.ampSwitched", program + 1), EditorStatus.Warning);
            return;
        }
        await OpenSlotAsync(program, switchAmp: false);
    }

    private void MarkActive(int slot)
    {
        foreach (var s in Slots) s.IsActive = s.Slot == slot;
    }

    partial void OnSelectedSlotChanged(SlotItem? value)
    {
        if (value?.Slot is not int slot || (slot == _sourceSlot && _sourceFile is null)) return;
        _ = SelectSlotAsync(slot);
    }

    private async Task SelectSlotAsync(int slot)
    {
        if (IsDirty && !await _dialogs.Ask(L.F("ed.discardOpen", _working.Name, slot + 1)))
        {
            SelectedSlot = Slots.FirstOrDefault(s => s.Slot == _sourceSlot && _sourceFile is null);
            return;
        }
        await OpenSlotAsync(slot, switchAmp: true);
    }

    private async Task OpenSlotAsync(int slot, bool switchAmp)
    {
        if (_amp is null || !_amp.IsConnected)
        {
            if (Slots[slot].Preset is { } cached) Load(cached, cached, slot, null, sendLive: false);
            return;
        }
        if (switchAmp && Live)
        {
            _expectProgram = slot;
            _ignoreProgramUntil = Environment.TickCount + 600;
            _amp.SelectPreset(slot);
        }
        var stored = await _amp.RequestPresetAsync(slot, 1200) ?? _amp.Presets[slot];
        if (stored is null)
        {
            Say(L.F("ed.readFailed", slot + 1), EditorStatus.Warning);
            return;
        }
        Load(stored, stored, slot, null, sendLive: false);
        if (SelectedSlot?.Slot != slot) SelectedSlot = Slots[slot];
        Say(switchAmp && !Live
            ? L.F("ed.openedNotSwitched", slot + 1, stored.Name)
            : L.F("ed.opened", slot + 1, stored.Name));
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private void Revert()
    {
        if (_baseline is null) return;
        Load(_baseline, _baseline, _sourceSlot, _sourceFile, sendLive: true);
        Say(L.T("ed.reverted"));
    }

    [RelayCommand]
    private void Audition()
    {
        if (_amp?.IsConnected != true) { Say(L.T("ed.ampNotConnectedDot"), EditorStatus.Warning); return; }
        _amp.SendPresetLive(_working);
        Say(L.T("ed.auditioned"));
    }

    [RelayCommand]
    private async Task RefreshAll()
    {
        if (_amp?.IsConnected != true) { Say(L.T("ed.ampNotConnectedDot"), EditorStatus.Warning); return; }
        Busy = true;
        try
        {
            Say(L.T("ed.readingAll"), EditorStatus.Busy);
            int n = await _amp.ReadAllPresetsAsync(new Progress<int>(i => Say(L.F("ed.readingN", i), EditorStatus.Busy)));
            Say(n == 100 ? L.T("ed.readAllDone") : L.F("ed.readSome", n), n == 100 ? EditorStatus.Ok : EditorStatus.Warning);
        }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task OpenFile()
    {
        var path = await _dialogs.OpenFile(Plain("editor.openFile"), _lastFolder ?? DefaultFolder(), FileKind.Presets);
        if (path is null) return;
        _lastFolder = Path.GetDirectoryName(path);
        IReadOnlyList<SlotPreset> list;
        try { list = CodePresetFile.Load(path); }
        catch (Exception ex) { Say(L.F("ed.openFailed", Path.GetFileName(path), ex.Message), EditorStatus.Error); return; }

        FileItems.Clear();
        for (int i = 0; i < list.Count; i++) FileItems.Add(new SlotItem(i, list[i].Slot, list[i].Preset));
        _fileItemsPath = path;
        FileTitle = $"{Path.GetFileName(path)} · {L.P("unit.presets", list.Count)}";
        OnPropertyChanged(nameof(HasFile));
        ShowFile = true;
        if (list.Count == 1)
        {
            if (!await ConfirmDiscard()) return;
            Load(list[0].Preset, list[0].Preset, list[0].Slot, path, sendLive: true);
            Say(L.F(LiveOn ? "ed.fileOpenedLive" : "ed.fileOpened", list[0].Preset.Name), EditorStatus.Ok);
        }
        else Say(L.F("ed.fileHas", L.P("unit.presets", list.Count)), EditorStatus.Ok);
    }

    private string? _fileItemsPath;

    partial void OnSelectedFileItemChanged(SlotItem? value)
    {
        if (value?.Preset is null || _fileItemsPath is null) return;
        _ = OpenFileItemAsync(value.Preset, value.Slot, _fileItemsPath);
    }

    private async Task OpenFileItemAsync(CodePreset preset, int? slot, string path)
    {
        if (!await ConfirmDiscard()) return;
        Load(preset, preset, slot, path, sendLive: true);
        Say(L.F(LiveOn ? "ed.fromFileLive" : "ed.fromFile", preset.Name));
    }

    private async Task<bool> ConfirmDiscard() =>
        !IsDirty || await _dialogs.Ask(L.F("ed.discardContinue", _working.Name));

    /// <summary>Whether the window may close: a preset with changes saved nowhere is closed only on a yes.</summary>
    public async Task<bool> CanCloseAsync() => !IsDirty || await _dialogs.Ask(L.T("ed.closeAsk"));

    [RelayCommand]
    private async Task SaveToFile()
    {
        string name = string.IsNullOrWhiteSpace(_working.Name) ? "preset" : _working.Name.Trim();
        var path = await _dialogs.SaveFile(Plain("editor.saveFileTip"), _lastFolder ?? DefaultFolder(),
                                           Safe(name) + CodePresetFile.PresetExtension, FileKind.Preset);
        if (path is null) return;
        _lastFolder = Path.GetDirectoryName(path);
        try
        {
            CodePresetFile.Save(path, _working, _sourceSlot);
            if (_sourceFile is not null || _sourceSlot is null) { _sourceFile = path; _baseline = _working.Clone(); UpdateDirty(); SourceText = L.F("ed.file", Path.GetFileName(path)); }
            Say(L.F("ed.savedTo", Path.GetFileName(path)), EditorStatus.Ok);
        }
        catch (Exception ex) { Say(L.F("msg.saveFailed", ex.Message), EditorStatus.Error); }
    }

    [RelayCommand]
    private async Task ExportAll()
    {
        if (_amp?.IsConnected != true) { Say(L.T("ed.ampNotConnectedDot"), EditorStatus.Warning); return; }
        var path = await _dialogs.SaveFile(Plain("editor.exportAll"), _lastFolder ?? DefaultFolder(),
                                           $"CODE-{DateTime.Now:yyyy-MM-dd}{CodePresetFile.BankExtension}", FileKind.Bank);
        if (path is null) return;
        _lastFolder = Path.GetDirectoryName(path);
        Busy = true;
        try
        {
            var list = new List<SlotPreset>();
            for (int slot = 0; slot < CodeCatalog.PresetCount; slot++)
            {
                Say(L.F("ed.readingN", slot + 1), EditorStatus.Busy);
                var p = await _amp.RequestPresetAsync(slot, 900) ?? await _amp.RequestPresetAsync(slot, 1500);
                if (p is null) { Say(L.F("ed.exportReadFailed", slot + 1), EditorStatus.Error); return; }
                list.Add(new SlotPreset(slot, p));
            }
            CodePresetFile.Save(path, list);
            Say(L.F("ed.exported", Path.GetFileName(path)), EditorStatus.Ok);
        }
        catch (Exception ex) { Say(L.F("msg.saveFailed", ex.Message), EditorStatus.Error); }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void TapTempo()
    {
        long now = Stopwatch.GetTimestamp();
        if (_taps.Count > 0 && Stopwatch.GetElapsedTime(_taps[^1], now).TotalSeconds > 2.5) _taps.Clear();
        _taps.Add(now);
        if (_taps.Count > 5) _taps.RemoveAt(0);
        if (_taps.Count < 2) { Say(L.T("ed.tapAgain")); return; }
        double ms = Stopwatch.GetElapsedTime(_taps[0], now).TotalMilliseconds / (_taps.Count - 1);
        var time = Delay.Params.FirstOrDefault(p => p.Id == "Delay.Time");
        if (time is null) return;
        time.Value = (int)Math.Clamp(Math.Round(ms), 1, CodeCC.MaxDelayMs);
        Say(L.F("ed.tap", time.Value, 60000.0 / time.Value));
    }

    /// <summary>The backup folder in Finder or Explorer.</summary>
    [RelayCommand]
    private void OpenBackups()
    {
        try
        {
            Directory.CreateDirectory(BackupFolder);
            _dialogs.ShowFolder(BackupFolder);
        }
        catch { /* nothing to open */ }
    }

    // ------------------------------------------------------------------ storing into the amp

    /// <summary>Opens the store panel (it writes nothing: only its Store button does).</summary>
    [RelayCommand]
    private void OpenStore()
    {
        if (_amp?.IsConnected != true) { Say(L.T("ed.ampNotConnectedDot"), EditorStatus.Warning); return; }
        StoreTarget = Slots[Math.Clamp(_sourceSlot ?? Math.Max(0, _amp.CurrentProgram), 0, Slots.Count - 1)];
        StorePanelOpen = true;
    }

    partial void OnStoreTargetChanged(SlotItem? value)
    {
        StoreWarning = value?.Preset is { } old
            ? L.F("ed.slotHas", value.Number, old.Name, old.TypeName(FxBlock.Amp))
            : value is null ? "" : L.F("ed.slotUnread", value.Number);
    }

    [RelayCommand]
    private void CancelStore() => StorePanelOpen = false;

    /// <summary>The Store button of the store panel: the player's go-ahead to write the preset into the slot chosen.</summary>
    [RelayCommand]
    private async Task ConfirmStore()
    {
        if (!StorePanelOpen || StoreTarget?.Slot is not int slot) return;
        StorePanelOpen = false;
        await StoreAsync([(slot, _working.Clone())], editing: true);
    }

    [RelayCommand]
    private async Task StoreAllFromFile()
    {
        var items = FileItems.Where(f => f.Slot is not null && f.Preset is not null).ToList();
        if (items.Count == 0) { Say(L.T("ed.fileNoSlots"), EditorStatus.Warning); return; }
        if (_amp?.IsConnected != true) { Say(L.T("ed.ampNotConnectedDot"), EditorStatus.Warning); return; }
        string slots = items.Count == 100 ? L.T("ed.allSlots") : L.F("ed.slots", string.Join(", ", items.Take(12).Select(i => i.Number)) + (items.Count > 12 ? "…" : ""));
        if (!await _dialogs.Ask(L.F("ed.storeFileAsk", L.P("unit.presets", items.Count), slots, BackupFolderText)))
            return;
        await StoreAsync(items.Select(i => (i.Slot!.Value, i.Preset!.Clone())).ToList(), editing: false);
    }

    private async Task StoreAsync(IReadOnlyList<(int slot, CodePreset preset)> items, bool editing)
    {
        var amp = _amp;
        if (amp is null || !amp.IsConnected) { Say(L.T("ed.ampNotConnectedDot"), EditorStatus.Warning); return; }
        Busy = true;
        var ct = _cts?.Token ?? CancellationToken.None;
        try
        {
            if (_backup.SessionFile is null)
            {
                Say(L.T("ed.backupReading"), EditorStatus.Busy);
                bool ok = await _backup.EnsureFullBackupAsync(amp,
                    new Progress<int>(i => Say(L.F("ed.backupN", i), EditorStatus.Busy)), ct);
                if (!ok)
                {
                    Say(L.T("ed.backupFailed"), EditorStatus.Error);
                    return;
                }
                _host?.RaiseLog(L.F("ed.backupLog", _backup.SessionFile));
            }

            int verified = 0;
            var problems = new List<string>();
            foreach (var (slot, preset) in items)
            {
                Say(L.F("ed.storing", preset.Name, slot + 1), EditorStatus.Busy);
                if (await _backup.BackupSlotAsync(amp, slot, ct) is null)
                {
                    problems.Add(L.F("ed.pSkipped", slot + 1));
                    continue;
                }
                _expectProgram = slot;
                _ignoreProgramUntil = Environment.TickCount + 1500;
                var r = await amp.StorePresetAsync(slot, preset, ct);
                switch (r.Outcome)
                {
                    case StoreOutcome.Verified:
                        verified++;
                        Slots[slot].Preset = r.ReadBack;
                        break;
                    case StoreOutcome.Mismatch:
                        Slots[slot].Preset = r.ReadBack;
                        problems.Add(L.F("ed.pDiffers", slot + 1, string.Join(", ", r.Differences.Take(6))));
                        break;
                    default:
                        problems.Add(L.F("ed.pNoAnswer", slot + 1));
                        break;
                }
            }

            if (editing && items.Count == 1)
            {
                var (slot, preset) = items[0];
                var back = Slots[slot].Preset ?? preset;
                MarkActive(slot);
                Load(problems.Count == 0 ? preset : back, back, slot, null, sendLive: false);
                SelectedSlot = Slots[slot];
            }
            string where = L.F("ed.where", Path.GetFileName(_backup.SessionFile));
            if (problems.Count == 0)
                Say(items.Count == 1
                    ? L.F("ed.storedOne", items[0].preset.Name, items[0].slot + 1) + " " + where
                    : L.F("ed.storedMany", L.P("unit.presets", verified)) + " " + where, EditorStatus.Ok);
            else
                Say(L.F("ed.storeProblems", verified, items.Count, string.Join("; ", problems.Take(4))) + " " + where, EditorStatus.Error);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Say(L.F("ed.storeFailed", ex.Message), EditorStatus.Error); }
        finally { Busy = false; }
    }

    // ------------------------------------------------------------------ helpers

    private static string Safe(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();

    /// <summary>A button's text as a dialog title: "📂  Open a preset file…" → "Open a preset file".</summary>
    private static string Plain(string key)
    {
        string text = L.T(key);
        int start = 0;
        while (start < text.Length && !char.IsLetterOrDigit(text[start])) start++;
        return text[start..].TrimEnd('…', '.', ' ');
    }

    /// <summary>A path with the home folder as "~" (not on Windows, whose users know %USERPROFILE% paths whole).</summary>
    internal static string Home(string path)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return !OperatingSystem.IsWindows() && home.Length > 1 && path.StartsWith(home + "/", StringComparison.Ordinal)
            ? "~" + path[home.Length..]
            : path;
    }

    /// <summary>Documents/CODE Looper/Presets, as the WPF app.</summary>
    private static string DefaultFolder()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CODE Looper", "Presets");
        try { Directory.CreateDirectory(dir); } catch { }
        return dir;
    }

    /// <summary>
    /// For developer pictures without an amp: fills the list and the editor. <paramref name="asIfConnected"/> shows the
    /// amp buttons enabled (guide pictures); there is still no amp to send anything to.
    /// </summary>
    internal void ShowDemo(IReadOnlyList<CodePreset> presets, int active, bool asIfConnected = false)
    {
        for (int i = 0; i < presets.Count && i < Slots.Count; i++) Slots[i].Preset = presets[i];
        MarkActive(active);
        Load(presets[active], presets[active], active, null, sendLive: false);
        _working.Gain = Math.Min(100, _working.Gain + 12);
        ShowPreset(_working);
        UpdateDirty();
        SelectedSlot = Slots[active];
        if (asIfConnected)
        {
            AmpConnected = true;
            Say(L.F("ed.attached", active + 1, presets[active].Name), EditorStatus.Info);
        }
        else Say(L.T("ed.demo"), EditorStatus.Info);
    }

    public void Dispose()
    {
        _verifyRound++;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        if (_amp is not null)
        {
            _amp.MessageReceived -= OnAmpMessage;
            _amp.ProgramChanged -= OnAmpProgram;
            _amp.PresetReceived -= OnAmpPreset;
            _amp.ConnectionChanged -= OnAmpConnection;
        }
    }
}
