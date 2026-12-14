using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CodeLooper.Analysis;
using CodeLooper.App.Services;
using CodeLooper.Control;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Session;

namespace CodeLooper.App.ViewModels;

/// <summary>One checked take in the "Timing" tab.</summary>
public sealed partial class TimingItemViewModel : ObservableObject
{
    public TimingItemViewModel(TimingEntry entry)
    {
        Entry = entry;
        RefreshTexts();
    }

    public TimingEntry Entry { get; }
    public TimingReport Report => Entry.Report;
    public IReadOnlyList<TimingNote> Notes => Report.NoteList;
    public double Seconds => Report.Seconds;
    public bool HasGrid => Report.Result == TimingResult.Ok;

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _spreadText = "";
    [ObservableProperty] private string _verdict = "";
    [ObservableProperty] private Brush _verdictBrush = Brushes.Gray;
    [ObservableProperty] private IReadOnlyList<string> _lines = [];

    internal void RefreshTexts()
    {
        var r = Report;
        var take = Entry.Take;
        Title = L.F("timing.title", take.Track + 1, Entry.When.ToString("T", L.Culture));
        string kind = L.T(take.Initial ? "timing.first" : "timing.overdub");
        if (!HasGrid)
        {
            Subtitle = L.F("timing.subtitleNoGrid", kind, r.Seconds, L.P("unit.notes", r.Notes));
            SpreadText = "—";
            Verdict = "";
            VerdictBrush = (Brush)Application.Current.Resources["MutedBrush"];
            Lines = [L.T("timing.noGrid")];
            return;
        }
        Subtitle = L.F("timing.subtitle", kind, r.Seconds, L.P("unit.notes", r.Notes), L.T($"timing.grid{r.Subdivision}"));
        SpreadText = L.F("timing.spread", r.SpreadMs);
        int level = Level(r.SpreadMs);
        Verdict = L.T($"timing.v{level}");
        VerdictBrush = (Brush)Application.Current.Resources[level <= 2 ? "PlayBrush" : level == 3 ? "AccentBrush" : level == 4 ? "DubBrush" : "RecBrush"];
        Lines = Describe(r);
    }

    /// <summary>1 very even … 5 very uneven, by the typical distance of a note from the beat.</summary>
    internal static int Level(double spreadMs) => spreadMs switch
    {
        <= 8 => 1,
        <= 15 => 2,
        <= 25 => 3,
        <= 40 => 4,
        _ => 5,
    };

    /// <summary>What the report says, in a few plain sentences.</summary>
    internal static List<string> Describe(TimingReport r)
    {
        var lines = new List<string> { L.F("timing.spreadLine", r.SpreadMs, L.T($"timing.v{Level(r.SpreadMs)}")) };
        if (!r.Referenced) lines.Add(L.T("timing.ownTempo"));
        else if (Math.Abs(r.MeanMs) < 6) lines.Add(L.T("timing.onBeat"));
        else lines.Add(L.F(r.MeanMs < 0 ? "timing.ahead" : "timing.behind", Math.Abs(r.MeanMs)));
        if (Math.Abs(r.DriftPercent) >= 0.8 && Math.Abs(r.DriftMs) >= 25)
            lines.Add(L.F(r.DriftPercent > 0 ? "timing.faster" : "timing.slower", Math.Abs(r.DriftPercent)));
        else
            lines.Add(L.T("timing.steady"));
        if (!double.IsNaN(r.DownbeatShiftMs) && Math.Abs(r.DownbeatShiftMs) >= 8)
            lines.Add(L.F(r.DownbeatShiftMs < 0 ? "timing.downEarly" : "timing.downLate", Math.Abs(r.DownbeatShiftMs)));
        if (!double.IsNaN(r.BetweenShiftMs) && Math.Abs(r.BetweenShiftMs) >= 8)
            lines.Add(L.F(r.BetweenShiftMs < 0 ? "timing.betweenEarly" : "timing.betweenLate", Math.Abs(r.BetweenShiftMs)));
        return lines;
    }
}

/// <summary>Drum grooves, the performance recording and the timing of takes.</summary>
public sealed partial class MainViewModel
{
    // ------------------------------------------------------------------ metronome sound

    private static readonly MetronomeSound[] Sounds = Enum.GetValues<MetronomeSound>();

    public IReadOnlyList<TextOption> MetronomeSoundOptions { get; } =
        Sounds.Select(s => new TextOption(() => L.T("metro." + s.ToString().ToLowerInvariant()))).ToList();

    /// <summary>Clicks or a drum groove: index into <see cref="MetronomeSound"/>.</summary>
    public int MetronomeSoundIndex
    {
        get => Enum.TryParse<MetronomeSound>(Host.Settings.MetronomeSound, out var s) ? Array.IndexOf(Sounds, s) : 0;
        set
        {
            if (value < 0 || value >= Sounds.Length) return;
            Host.Settings.MetronomeSound = Sounds[value].ToString();
            if (Host.Engine is { } e) e.Metronome.Sound = Sounds[value];
            OnPropertyChanged();
            Host.SaveSettings();
        }
    }

    // ------------------------------------------------------------------ performance

    [ObservableProperty] private bool _performanceRecording;
    [ObservableProperty] private string _performanceText = L.T("perf.start");

    [RelayCommand]
    private void TogglePerformance() => Host.Execute(LooperAction.RecordPerformance);

    [RelayCommand]
    private void OpenRecordings()
    {
        try
        {
            string folder = PerformanceRecorder.DefaultFolder;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AddLog(ex.Message);
        }
    }

    private void UpdatePerformance()
    {
        var rec = Host.Performance;
        bool on = rec?.IsRecording == true;
        if (rec is not null && !on && rec.LimitReached) Host.StopPerformance(); // stopped by itself at the size limit
        PerformanceRecording = on;
        PerformanceText = on ? L.F("perf.stop", LooperHost.Duration(rec!.Elapsed.TotalSeconds)) : L.T("perf.start");
    }

    // ------------------------------------------------------------------ timing

    public ObservableCollection<TimingItemViewModel> TimingItems { get; } = new();

    [ObservableProperty] private TimingItemViewModel? _selectedTiming;

    public bool HasTimingItems => TimingItems.Count > 0;

    private void OnTimingAnalyzed(TimingEntry entry)
    {
        var item = new TimingItemViewModel(entry);
        TimingItems.Insert(0, item);
        while (TimingItems.Count > 30) TimingItems.RemoveAt(TimingItems.Count - 1);
        SelectedTiming = item;
        OnPropertyChanged(nameof(HasTimingItems));
        if (item.HasGrid)
            Host.RaiseNotice(L.F("timing.notice", entry.Take.Track + 1, entry.Report.SpreadMs, item.Verdict));
    }

    [RelayCommand]
    private void ClearTiming()
    {
        TimingItems.Clear();
        SelectedTiming = null;
        OnPropertyChanged(nameof(HasTimingItems));
    }

    // ------------------------------------------------------------------ wiring

    private void InitPractice()
    {
        Host.Takes.Analyzed += e => Post(() => OnTimingAnalyzed(e));
        Host.PerformanceChanged += () => Post(UpdatePerformance);
    }

    private double _lastPerformanceTick;

    private void PracticeTick(LooperEngine engine, double now)
    {
        Host.Takes.Poll(engine, now);
        if (now - _lastPerformanceTick >= 0.25)
        {
            _lastPerformanceTick = now;
            UpdatePerformance();
        }
    }

    private void RefreshPracticeTexts()
    {
        foreach (var o in MetronomeSoundOptions) o.Refresh();
        foreach (var t in TimingItems) t.RefreshTexts();
        UpdatePerformance();
    }

    /// <summary>Developer check of the "Timing" tab's look (snapshot runs): a made-up take, nothing analysed.</summary>
    internal void ShowTimingDemo()
    {
        var rng = new Random(3);
        var notes = new List<TimingNote>();
        double drift = 0;
        for (int i = 0; i < 48; i++)
        {
            drift += (rng.NextDouble() - 0.45) * 2;
            double dev = (rng.NextDouble() - 0.5) * 30 + (i % 2 == 1 ? 6 : 0);
            var kind = i % 2 == 1 ? BeatKind.Between : i % 8 == 0 ? BeatKind.Downbeat : BeatKind.Beat;
            notes.Add(new TimingNote(0.1 + i * 0.3, drift + dev, dev, kind));
        }
        var report = new TimingReport(TimingResult.Ok, notes.Count, 14.6, 2, 13.7, -9.4, true, 1.3, -38, -4, 11.5, notes);
        var take = new FinishedTake(1, 0, 14 * 48000, true, true, 0, 24000);
        OnTimingAnalyzed(new TimingEntry(take, report, new DateTime(2026, 12, 14, 20, 15, 3), 48000));
        var noGrid = TimingReport.Nothing(TimingResult.NoGrid, 31, 9.2, false);
        TimingItems.Insert(1, new TimingItemViewModel(new TimingEntry(new FinishedTake(0, 0, 9 * 48000, false, true), noGrid,
                                                                       new DateTime(2026, 12, 14, 20, 12, 41), 48000)));
    }
}
