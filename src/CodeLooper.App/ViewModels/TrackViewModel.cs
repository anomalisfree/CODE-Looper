using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CodeLooper.Control;
using CodeLooper.Localization;
using CodeLooper.Looper;

namespace CodeLooper.App.ViewModels;

public sealed record PresetOption(int Key, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class TrackViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private TrackState _lastState = (TrackState)(-1);
    private bool _lastFinishing;
    private bool _lastWaiting;
    private int _lastLength = -1;
    private int _lastUndo = -1, _lastRedo = -1;
    private double _levelHold;

    public TrackViewModel(MainViewModel main, LoopTrack track)
    {
        _main = main;
        Track = track;
        Index = track.Index;
    }

    public LoopTrack Track { get; }
    public int Index { get; }
    public string Title => L.F("foot.trackN", Index + 1);
    public string Number => (Index + 1).ToString();

    [ObservableProperty] private string _stateText = L.T("state.empty");
    [ObservableProperty] private Brush _stateBrush = Brushes.Gray;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private double _pulse;
    [ObservableProperty] private string _lengthText = "";
    [ObservableProperty] private string _recPlayText = L.T("btn.record");
    [ObservableProperty] private Brush _recPlayBrush = Brushes.Gray;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private double _level;
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private bool _canRedo;
    [ObservableProperty] private bool _hasContent;

    // ------------------------------------------------------------------ mix

    public double VolumeDb
    {
        get => Track.Volume <= 0.0001f ? -40 : Math.Round(20 * Math.Log10(Track.Volume), 1);
        set { Track.Volume = value <= -39.9 ? 0f : (float)Math.Pow(10, value / 20); OnPropertyChanged(); OnPropertyChanged(nameof(VolumeText)); }
    }

    public string VolumeText => Track.Volume <= 0.0001f ? L.T("unit.dbMinusInf") : L.F("unit.db", VolumeDb);

    public double Pan
    {
        get => Track.Pan;
        set { Track.Pan = (float)value; OnPropertyChanged(); OnPropertyChanged(nameof(PanText)); }
    }

    public string PanText => Math.Abs(Track.Pan) < 0.02 ? "C" : Track.Pan < 0 ? $"L{-Track.Pan * 100:0}" : $"R{Track.Pan * 100:0}";

    public double FeedbackPercent
    {
        get => Math.Round(Track.Feedback * 100);
        set { Track.Feedback = (float)(value / 100); OnPropertyChanged(); }
    }

    public bool Mute { get => Track.Mute; set { Track.Mute = value; OnPropertyChanged(); } }
    public bool Solo { get => Track.Solo; set { Track.Solo = value; OnPropertyChanged(); } }
    public bool Reverse { get => Track.Reverse; set { Track.Reverse = value; OnPropertyChanged(); } }
    public bool Sync { get => Track.Sync; set { Track.Sync = value; OnPropertyChanged(); } }

    // ------------------------------------------------------------------ CODE preset of this track

    public IReadOnlyList<PresetOption> PresetOptions => _main.TrackPresetOptions;

    public int PresetKey
    {
        get => _main.Host.Settings.TrackPresets.Length > Index && _main.Host.Settings.TrackPresets[Index] is int p ? p : -1;
        set
        {
            var presets = _main.Host.Settings.TrackPresets;
            if (presets.Length <= Index || _main.IsRelabeling) return;
            presets[Index] = value >= 0 ? value : null;
            _main.Host.SaveSettings();
            OnPropertyChanged();
        }
    }

    public void RefreshPresetSelection() => OnPropertyChanged(nameof(PresetKey));

    /// <summary>After a language change: state texts are rebuilt on the next update, the rest re-read.</summary>
    public void RefreshTexts()
    {
        _lastState = (TrackState)(-1);
        OnPropertyChanged(string.Empty);
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand] private void RecPlay() => _main.Host.Execute(LooperAction.RecPlay, Index);
    [RelayCommand] private void Overdub() => _main.Host.Execute(LooperAction.Overdub, Index);
    [RelayCommand] private void Stop() => _main.Host.Execute(LooperAction.Stop, Index);
    [RelayCommand] private void Undo() => _main.Host.Execute(LooperAction.Undo, Index);
    [RelayCommand] private void Redo() => _main.Host.Execute(LooperAction.Redo, Index);
    [RelayCommand] private void Clear() => _main.Host.Execute(LooperAction.Clear, Index);
    [RelayCommand] private void Select() => _main.Host.Execute(LooperAction.SelectTrack, Index);

    [RelayCommand]
    private void AssignCurrentPreset()
    {
        int p = _main.Host.Amp.CurrentProgram;
        if (p >= 0) PresetKey = p;
    }

    // ------------------------------------------------------------------ per-frame update

    /// <summary>A bar in frames: of the loop's tempo once there is a cycle, else of the set tempo.</summary>
    private double BarFrames(long cycle)
    {
        var e = _main.Host.Engine;
        if (e is null) return 1;
        return cycle > 0 ? cycle * e.Metronome.BeatsPerBar / Math.Max(1, e.BeatsPerCycle) : e.BarLength;
    }

    public void Update(long now, long cycle, double sampleRate, RecordFlow flow, double dt)
    {
        var t = Track;
        var state = t.State;
        bool finishing = t.IsFinishing;
        bool waiting = t.IsWaitingForSound;
        int len = t.Length;

        if (state != _lastState || finishing != _lastFinishing || len != _lastLength || waiting != _lastWaiting)
        {
            _lastState = state;
            _lastFinishing = finishing;
            _lastWaiting = waiting;
            _lastLength = len;
            HasContent = len > 0;
            (StateText, StateBrush) = state switch
            {
                TrackState.Empty => (L.T("state.empty"), Res("MutedBrush")),
                TrackState.Armed when waiting => (L.T("state.waitSound"), Res("ArmBrush")),
                TrackState.Armed => (L.T("state.armed"), Res("ArmBrush")),
                TrackState.Recording => (L.T("state.recording"), Res("RecBrush")),
                TrackState.Overdubbing when finishing => (L.T("state.recToDub"), Res("RecBrush")),
                TrackState.Overdubbing => (L.T("state.overdubbing"), Res("DubBrush")),
                TrackState.Playing when finishing => (L.T("state.finishing"), Res("RecBrush")),
                TrackState.Playing => (L.T("state.playing"), Res("PlayBrush")),
                TrackState.Stopped when finishing => (L.T("state.finishing"), Res("RecBrush")),
                TrackState.Stopped => (L.T("state.stopped"), Res("MutedBrush")),
                _ => (state.ToString(), Res("MutedBrush")),
            };
            (RecPlayText, RecPlayBrush) = state switch
            {
                TrackState.Empty => (L.T("btn.record"), Res("RecBrush")),
                TrackState.Armed => (L.T("btn.cancel"), Res("ArmBrush")),
                TrackState.Recording => flow == RecordFlow.RecordDubPlay ? (L.T("btn.overdub"), Res("DubBrush")) : (L.T("btn.play"), Res("PlayBrush")),
                TrackState.Playing => (L.T("btn.overdub"), Res("DubBrush")),
                TrackState.Overdubbing => (L.T("btn.play"), Res("PlayBrush")),
                TrackState.Stopped => (L.T("btn.play"), Res("PlayBrush")),
                _ => ("●", Res("MutedBrush")),
            };
        }

        if (len > 0)
        {
            Progress = t.PositionAt(now) / (double)len;
            Pulse = 0;
            double sec = len / sampleRate;
            string mult = cycle > 0 && t.Sync && len % cycle == 0 && len / cycle > 1 ? $" · ×{len / cycle}" : "";
            LengthText = L.F("unit.sec2", sec) + mult;
        }
        else if (state == TrackState.Recording)
        {
            double elapsed = Math.Max(0, (now - t.LoopAnchor) / sampleRate);
            Pulse = 0.5 + 0.5 * Math.Sin(elapsed * Math.PI * 2);
            int planned = t.PlannedLength;
            if (planned > 0)
            {
                // Set recording length: which bar of how many, and the ring fills up to the end.
                double bar = BarFrames(cycle);
                long bars = Math.Max(1, (long)Math.Round(planned / bar));
                long current = Math.Clamp((long)(elapsed * sampleRate / bar) + 1, 1, bars);
                LengthText = L.F("track.barOf", current, bars);
                Progress = Math.Clamp(elapsed * sampleRate / planned, 0, 1);
            }
            else
            {
                LengthText = L.F("unit.sec1", elapsed);
                Progress = 0;
            }
        }
        else if (state == TrackState.Armed && waiting)
        {
            LengthText = L.T("track.playToStart");
            Pulse = 0.5 + 0.5 * Math.Sin(now / sampleRate * Math.PI * 1.5);
            Progress = 0;
        }
        else if (state == TrackState.Armed)
        {
            double wait = Math.Max(0, (t.ArmedStartTime - now) / sampleRate);
            LengthText = L.F("track.startsIn", wait);
            Pulse = 0.5 + 0.5 * Math.Cos(wait * Math.PI * 4);
            Progress = 0;
        }
        else
        {
            LengthText = "";
            Pulse = 0;
            Progress = 0;
        }

        int u = t.UndoCount, r = t.RedoCount;
        if (u != _lastUndo || r != _lastRedo)
        {
            _lastUndo = u;
            _lastRedo = r;
            CanUndo = u > 0;
            CanRedo = r > 0;
        }

        double peak = t.TakePeak();
        _levelHold = Math.Max(peak, _levelHold * Math.Pow(0.05, dt)); // ~ -26 dB/s fall
        Level = _levelHold;
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
}
