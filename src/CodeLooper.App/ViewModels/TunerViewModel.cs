using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CodeLooper.Analysis;
using CodeLooper.App.Services;
using CodeLooper.Localization;

namespace CodeLooper.App.ViewModels;

/// <summary>One string of the chosen tuning under the tuner's note.</summary>
public sealed partial class TunerStringViewModel(int note) : ObservableObject
{
    public int Note { get; } = note;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isTicked;
}

/// <summary>A tuning in the list: its name and its notes.</summary>
public sealed class TuningOption(GuitarTuning tuning, Func<string> text) : TextOption(text)
{
    public GuitarTuning Tuning { get; } = tuning;
}

/// <summary>
/// The guitar tuner over the tracks (T, a footswitch, or the button at the top). It reads the newest input the looper
/// keeps anyway, about 30 times a second while it is open, and never touches the amp or the loops: they play on.
/// </summary>
public sealed partial class TunerViewModel : ObservableObject
{
    private const double ReadEvery = 1.0 / 30;
    private const int MinReference = 410, MaxReference = 470;

    private readonly LooperHost _host;
    private Tuner? _tuner;
    private float[] _buffer = [];
    private double _lastRead = double.NegativeInfinity;
    private TunerReading _reading = TunerReading.None;
    private int _centsNote = int.MinValue;   // the note and the whole cents last written out
    private int _centsShown;
    private bool _demo;

    public TunerViewModel(LooperHost host)
    {
        _host = host;
        TuningOptions = GuitarTuning.All.Select(t => new TuningOption(t, () => TuningText(t))).ToList();
        LoadStrings();
        Show(TunerReading.None);
    }

    private Settings.AppSettings Settings => _host.Settings;

    [ObservableProperty] private bool _isOpen;

    [ObservableProperty] private string _noteText = "";
    [ObservableProperty] private string _octaveText = "";
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private Brush _noteBrush = Brushes.Gray;
    [ObservableProperty] private Brush _statusBrush = Brushes.Gray;
    [ObservableProperty] private double _cents = double.NaN;
    [ObservableProperty] private bool _live;
    [ObservableProperty] private bool _inTune;

    public double InTuneCents => Tuner.InTuneCents;

    public ObservableCollection<TunerStringViewModel> Strings { get; } = new();
    public bool HasStrings => Strings.Count > 0;

    public IReadOnlyList<TuningOption> TuningOptions { get; }

    public int TuningIndex
    {
        get => Math.Max(0, TuningOptions.ToList().FindIndex(o => o.Tuning == Tuning));
        set
        {
            if (value < 0 || value >= TuningOptions.Count || TuningOptions[value].Tuning == Tuning) return;
            Settings.TunerTuning = TuningOptions[value].Tuning.Id;
            _host.SaveSettings();
            if (_tuner is not null) _tuner.Tuning = Tuning;
            LoadStrings();
            OnPropertyChanged();
            Show(_tuner is null ? TunerReading.None : _reading.HasNote ? _tuner.Describe(_reading.Frequency) with { Live = _reading.Live } : _reading);
        }
    }

    private GuitarTuning Tuning => GuitarTuning.Find(Settings.TunerTuning);

    /// <summary>C D E or Do Re Mi.</summary>
    public IReadOnlyList<string> NamingOptions { get; } = ["C D E", "Do Re Mi"];

    public int NamingIndex
    {
        get => Settings.TunerSolfege ? 1 : 0;
        set
        {
            if (value is < 0 or > 1 || value == NamingIndex) return;
            Settings.TunerSolfege = value == 1;
            _host.SaveSettings();
            foreach (var o in TuningOptions) o.Refresh();
            LoadStrings();
            OnPropertyChanged();
            Show(_reading);
        }
    }

    /// <summary>Concert pitch: A4 in whole Hz.</summary>
    public int ReferenceHz
    {
        get => (int)Math.Round(Math.Clamp(Settings.TunerReferenceHz, MinReference, MaxReference));
        set
        {
            value = Math.Clamp(value, MinReference, MaxReference);
            if (value == ReferenceHz) return;
            Settings.TunerReferenceHz = value;
            _host.SaveSettings();
            if (_tuner is not null) _tuner.ReferenceHz = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ReferenceText));
            if (_reading.HasNote && _tuner is not null) Show(_tuner.Describe(_reading.Frequency) with { Live = _reading.Live });
        }
    }

    public string ReferenceText => L.F("tuner.reference", ReferenceHz);

    [RelayCommand] private void ReferenceUp() => ReferenceHz++;
    [RelayCommand] private void ReferenceDown() => ReferenceHz--;
    [RelayCommand] private void ReferenceReset() => ReferenceHz = 440;

    [RelayCommand]
    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    [RelayCommand]
    public void Close() => IsOpen = false;

    public void Open()
    {
        _tuner?.Reset();
        _demo = false;
        foreach (var s in Strings) s.IsTicked = false;
        Show(TunerReading.None);
        IsOpen = true;
    }

    /// <summary>Called every frame: reads the input while the tuner is open.</summary>
    internal void Tick(double now)
    {
        if (!IsOpen || _demo || now - _lastRead < ReadEvery) return;
        _lastRead = now;
        var engine = _host.Engine;
        if (engine is null || _host.Audio is not { IsRunning: true })
        {
            Show(TunerReading.None, L.T("tuner.noAudio"));
            return;
        }
        if (_tuner is null || _tuner.SampleRate != engine.SampleRate)
        {
            _tuner = new Tuner(engine.SampleRate) { Tuning = Tuning, ReferenceHz = ReferenceHz };
            _buffer = new float[_tuner.FrameLength];
        }
        if (!engine.ReadHistory(engine.HistoryEnd - _buffer.Length, _buffer)) return;
        var r = _tuner.Update(_buffer, now, engine.SoundThreshold * 0.5f);
        for (int i = 0; i < Strings.Count && i < _tuner.Ticked.Count; i++) Strings[i].IsTicked = _tuner.Ticked[i];
        Show(r);
    }

    /// <summary>The tuner open with a fixed reading (pictures for the guide): the A string a little flat, the low E done.</summary>
    internal void ShowDemo()
    {
        _demo = true;
        IsOpen = true;
        var tuner = new Tuner(48000) { Tuning = Tuning, ReferenceHz = ReferenceHz };
        var note = Tuning.IsChromatic ? 45 : Tuning.Strings[Math.Min(1, Tuning.Strings.Length - 1)];
        var r = tuner.Describe(Tuner.NoteFrequency(note, ReferenceHz) * Math.Pow(2, -6.4 / 1200));
        if (Strings.Count > 0) Strings[0].IsTicked = true;
        Show(r);
    }

    internal void RefreshTexts()
    {
        foreach (var o in TuningOptions) o.Refresh();
        OnPropertyChanged(nameof(ReferenceText));
        Show(_reading);
    }

    private void LoadStrings()
    {
        var tuning = Tuning;
        var ticked = Strings.Count == tuning.Strings.Length ? Strings.Select(s => s.IsTicked).ToArray() : null;
        Strings.Clear();
        for (int i = 0; i < tuning.Strings.Length; i++)
        {
            Strings.Add(new TunerStringViewModel(tuning.Strings[i])
            {
                Name = NoteNames.WithOctave(tuning.Strings[i], tuning.Flats, Settings.TunerSolfege),
                IsTicked = ticked?[i] ?? false,
            });
        }
        OnPropertyChanged(nameof(HasStrings));
    }

    private string TuningText(GuitarTuning t)
    {
        string name = L.T($"tuner.t.{t.Id}");
        if (t.IsChromatic) return name;
        var notes = t.Strings.Select(n => NoteNames.Name(n, t.Flats, Settings.TunerSolfege));
        return $"{name} · {string.Join(" ", notes)}";
    }

    private void Show(TunerReading r, string? silence = null)
    {
        _reading = r;
        var res = Application.Current?.Resources;
        Brush Res(string key) => res?[key] as Brush ?? Brushes.Gray;
        var tuning = Tuning;
        bool solfege = Settings.TunerSolfege;
        for (int i = 0; i < Strings.Count; i++) Strings[i].IsActive = r.HasNote && r.String == i;

        if (!r.HasNote)
        {
            NoteText = "—";
            OctaveText = "";
            DetailText = "";
            StatusText = silence ?? L.T("tuner.play");
            StatusBrush = Res("MutedBrush");
            NoteBrush = Res("MutedBrush");
            Cents = double.NaN;
            Live = false;
            InTune = false;
            _centsNote = int.MinValue;
            return;
        }

        bool flats = tuning.Flats && r.String >= 0;
        NoteText = NoteNames.Name(r.Note, flats, solfege);
        OctaveText = NoteNames.Octave(r.Note).ToString(L.Culture);
        var parts = new List<string>();
        if (r.String >= 0) parts.Add(L.F("tuner.string", tuning.Strings.Length - r.String));
        parts.Add(L.F("tuner.hz", r.Frequency));
        parts.Add(CentsText(r.Note, r.Cents));
        if (r.String >= 0 && Math.Abs(r.Cents) >= 50)
        {
            int played = (int)Math.Round(r.Note + r.Cents / 100);
            parts.Add(L.F("tuner.playing", NoteNames.WithOctave(played, false, solfege)));
        }
        DetailText = string.Join("  ·  ", parts);
        Cents = r.Cents;
        Live = r.Live;
        InTune = r.InTune;
        if (r.InTune)
        {
            StatusText = L.T("tuner.inTune");
            StatusBrush = Res("PlayBrush");
        }
        else
        {
            StatusText = L.T(r.Cents < 0 ? "tuner.flat" : "tuner.sharp");
            StatusBrush = Res(Math.Abs(r.Cents) <= 10 ? "AccentBrush" : "RecBrush");
        }
        NoteBrush = !r.Live ? Res("MutedBrush") : r.InTune ? Res("PlayBrush") : Res("TextBrush");
    }

    /// <summary>
    /// +3 ¢, −1 ¢, 0 ¢: whole cents (the strobe shows finer), and the number shown changes only once the reading is
    /// clearly nearer the next one, so it does not flicker between two.
    /// </summary>
    private string CentsText(int note, double cents)
    {
        if (note != _centsNote || Math.Abs(cents - _centsShown) > 0.8)
        {
            _centsNote = note;
            _centsShown = (int)Math.Round(cents);
        }
        string number = Math.Abs(_centsShown).ToString(L.Culture);
        return _centsShown == 0 ? $"{number} ¢" : $"{(_centsShown < 0 ? "−" : "+")}{number} ¢";
    }
}
