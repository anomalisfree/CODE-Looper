using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using CodeLooper.App.Services;
using CodeLooper.Localization;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CodeLooper.App.ViewModels;

/// <summary>What the editor window asks the user.</summary>
public interface IPresetEditorDialogs
{
    bool Confirm(string title, string message);
    string? OpenFile();
    string? SaveFile(string suggestedName, bool bank);
}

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

    public BlockViewModel(PresetEditorViewModel editor, FxBlock block, string title, string subtitle, Color color)
    {
        _editor = editor;
        Block = block;
        Title = title;
        Subtitle = subtitle;
        Color = new SolidColorBrush(color);
        Color.Freeze();
        Glow = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x38, color.R, color.G, color.B));
        Glow.Freeze();
        Types = CodeCatalog.TypesOf(block);
    }

    public FxBlock Block { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Description => CodeParams.Describe(Block);
    public Brush Color { get; }
    public Brush Glow { get; }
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
        if (!_quiet) _editor.OnBlockTypeChanged(this);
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
/// is stored), plus storing into amp slots (with a backup and a read-back check) and preset files.
/// </summary>
public sealed partial class PresetEditorViewModel : ObservableObject, IDisposable
{
    private readonly LooperHost? _host;
    private readonly CodeAmp? _amp;
    private readonly IPresetEditorDialogs _dialogs;
    private readonly Dispatcher _ui;
    private readonly PresetBackup _backup = new();
    private readonly DispatcherTimer _verifyTimer;
    private readonly HashSet<string> _toVerify = new();
    private readonly List<long> _taps = new();
    private CodePreset _working = new();
    private CodePreset? _baseline;
    private int? _sourceSlot;
    private string? _sourceFile;
    private int _ignoreProgramUntil;
    private int _expectProgram = -1;
    private CancellationTokenSource? _cts = new();
    private bool _quietName;

    public PresetEditorViewModel(LooperHost? host, IPresetEditorDialogs dialogs)
    {
        _host = host;
        _amp = host?.Amp;
        _dialogs = dialogs;
        _ui = Dispatcher.CurrentDispatcher;
        _verifyTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Background, (_, _) => _ = VerifyLiveAsync(), _ui);
        _verifyTimer.Stop();

        Pedal = new BlockViewModel(this, FxBlock.Pedal, "PEDAL", L.T("ed.pedal"), Color.FromRgb(0xE8, 0x8A, 0x2E));
        Amp = new BlockViewModel(this, FxBlock.Amp, "AMP", L.T("ed.amp"), Color.FromRgb(0xD4, 0xAF, 0x5A));
        Modulation = new BlockViewModel(this, FxBlock.Modulation, "MOD", L.T("ed.mod"), Color.FromRgb(0x4F, 0xA3, 0xE0));
        Delay = new BlockViewModel(this, FxBlock.Delay, "DELAY", L.T("ed.delay"), Color.FromRgb(0x3D, 0xBE, 0x8B));
        Reverb = new BlockViewModel(this, FxBlock.Reverb, "REVERB", L.T("ed.reverb"), Color.FromRgb(0xA7, 0x7B, 0xE0));
        PowerAmp = new BlockViewModel(this, FxBlock.PowerAmp, "POWER", L.T("ed.power"), Color.FromRgb(0xC9, 0x6B, 0x5A));
        Cabinet = new BlockViewModel(this, FxBlock.Cabinet, "CAB", L.T("ed.cab"), Color.FromRgb(0x9E, 0x8E, 0x70));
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
    [ObservableProperty] private EditorStatus _status;
    [ObservableProperty] private bool _live = true;
    [ObservableProperty] private bool _ampConnected;
    [ObservableProperty] private SlotItem? _selectedSlot;
    [ObservableProperty] private SlotItem? _selectedFileItem;
    [ObservableProperty] private bool _showFile;
    [ObservableProperty] private string _fileTitle = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private bool _storePanelOpen;
    [ObservableProperty] private SlotItem? _storeTarget;
    [ObservableProperty] private string _storeWarning = "";

    public bool HasFile => FileItems.Count > 0;
    public string BackupFolder => PresetBackup.Folder;

    public Brush StatusBrush => Status switch
    {
        EditorStatus.Ok => new SolidColorBrush(Color.FromRgb(0x43, 0xA0, 0x47)),
        EditorStatus.Warning => new SolidColorBrush(Color.FromRgb(0xFF, 0xA0, 0x00)),
        EditorStatus.Error => new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)),
        EditorStatus.Busy => new SolidColorBrush(Color.FromRgb(0x42, 0xA5, 0xF5)),
        _ => new SolidColorBrush(Color.FromRgb(0x8E, 0x88, 0x7D)),
    };

    partial void OnStatusChanged(EditorStatus value) => OnPropertyChanged(nameof(StatusBrush));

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
        if (cur is null || cur.TypeOf(b.Block) != _working.TypeOf(b.Block)) return;
        await _ui.InvokeAsync(() =>
        {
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

    private void ScheduleVerify(string id)
    {
        _toVerify.Add(id);
        _verifyTimer.Stop();
        _verifyTimer.Start();
    }

    /// <summary>
    /// Gain, Treble, Presence and Resonance have no CC in Marshall's chart: after they are turned, read the
    /// amp's live settings back and say whether it followed.
    /// </summary>
    private async Task VerifyLiveAsync()
    {
        _verifyTimer.Stop();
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

    private void OnAmpConnection() => _ui.InvokeAsync(() =>
    {
        AmpConnected = _amp?.IsConnected == true;
        if (AmpConnected) _ = AttachToAmpAsync();
    });

    private void OnAmpPreset(int slot, CodePreset p) => _ui.InvokeAsync(() =>
    {
        if (slot >= 0 && slot < Slots.Count) Slots[slot].Preset = p;
    });

    private void OnAmpMessage(MidiMessage msg, bool echo)
    {
        if (echo || msg.Kind != MidiKind.ControlChange) return;
        // A knob or a footswitch on the amp: show the change.
        _ui.InvokeAsync(() =>
        {
            if (_sourceFile is not null || _sourceSlot != _amp?.CurrentProgram) return;
            if (!_working.ApplyControlChange(msg.Data1, msg.Data2)) return;
            ShowPreset(_working);
            UpdateDirty();
        });
    }

    private void OnAmpProgram(int program) => _ui.InvokeAsync(async () =>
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
    });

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
        if (IsDirty && !_dialogs.Confirm(L.T("ed.unsaved"),
                L.F("ed.discardOpen", _working.Name, slot + 1)))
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
    private void OpenFile()
    {
        var path = _dialogs.OpenFile();
        if (path is null) return;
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
            if (!ConfirmDiscard()) return;
            Load(list[0].Preset, list[0].Preset, list[0].Slot, path, sendLive: true);
            Say(L.F(LiveOn ? "ed.fileOpenedLive" : "ed.fileOpened", list[0].Preset.Name), EditorStatus.Ok);
        }
        else Say(L.F("ed.fileHas", L.P("unit.presets", list.Count)), EditorStatus.Ok);
    }

    private string? _fileItemsPath;

    partial void OnSelectedFileItemChanged(SlotItem? value)
    {
        if (value?.Preset is null || _fileItemsPath is null) return;
        if (!ConfirmDiscard()) return;
        Load(value.Preset, value.Preset, value.Slot, _fileItemsPath, sendLive: true);
        Say(L.F(LiveOn ? "ed.fromFileLive" : "ed.fromFile", value.Preset.Name));
    }

    private bool ConfirmDiscard() =>
        !IsDirty || _dialogs.Confirm(L.T("ed.unsaved"), L.F("ed.discardContinue", _working.Name));

    [RelayCommand]
    private void SaveToFile()
    {
        string name = string.IsNullOrWhiteSpace(_working.Name) ? "preset" : _working.Name.Trim();
        var path = _dialogs.SaveFile(Safe(name) + CodePresetFile.PresetExtension, bank: false);
        if (path is null) return;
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
        var path = _dialogs.SaveFile($"CODE-{DateTime.Now:yyyy-MM-dd}{CodePresetFile.BankExtension}", bank: true);
        if (path is null) return;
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

    // ------------------------------------------------------------------ storing into the amp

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

    [RelayCommand]
    private async Task ConfirmStore()
    {
        if (StoreTarget?.Slot is not int slot) return;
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
        if (!_dialogs.Confirm(L.T("ed.storeFileTitle"),
                L.F("ed.storeFileAsk", L.P("unit.presets", items.Count), slots, PresetBackup.Folder)))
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
        _verifyTimer.Stop();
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
