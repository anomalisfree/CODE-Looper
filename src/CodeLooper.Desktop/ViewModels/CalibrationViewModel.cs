using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Services;

namespace CodeLooper.Desktop.ViewModels;

/// <summary>
/// The latency calibration window: the looper plays clicks through the amp, the player hits a muted string on each,
/// and the offset of the hits is the part of the delay the system cannot see. Start sends the clicks (only the player
/// starts it); <see cref="Poll"/>, about 20 times a second while the window is open, follows the run; Apply adds the
/// offset found to the correction. The logic of the WPF window (CodeLooper.App/CalibrationWindow.xaml.cs).
/// </summary>
public sealed partial class CalibrationViewModel : ObservableObject
{
    private const int Clicks = 16;
    private const int CountIn = 2;
    private const double Interval = 0.6; // 100 BPM

    private readonly LooperHost _host;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _startedAt;
    private bool _sawRunning;
    private CalibrationResult? _result;

    internal CalibrationViewModel(LooperHost host)
    {
        _host = host;
        _status = L.T("cal.ready");
        _current = CurrentText();
    }

    /// <summary>What the system cannot see: "Windows" or "macOS".</summary>
    public static string Intro => L.T(OperatingSystem.IsWindows() ? "cal.intro" : "cal.introMac");

    [ObservableProperty] private string _status;
    [ObservableProperty] private string _resultText = "";
    [ObservableProperty] private string _current;
    /// <summary>The clicks played so far, 0 to 1.</summary>
    [ObservableProperty] private double _progress;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(StartCommand))] private bool _isRunning;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ApplyCommand))] private bool _canApply;
    [ObservableProperty] private string _startText = L.T("cal.start");

    private bool CanStart => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start()
    {
        var engine = _host.Engine;
        if (engine is null || _host.Audio?.IsRunning != true)
        {
            Status = L.T("cal.noAudio");
            return;
        }
        if (engine.Tracks.Any(t => t.State is TrackState.Recording or TrackState.Overdubbing or TrackState.Armed))
        {
            Status = L.T("cal.stopRecording");
            return;
        }
        _result = null;
        CanApply = false;
        ResultText = "";
        Progress = 0;
        engine.Post(CommandType.StartCalibration, -1, new CalibrationSetup(Clicks, Interval, CountIn));
        IsRunning = true;
        _sawRunning = false;
        _startedAt = _clock.Elapsed.TotalSeconds;
        Status = L.T("cal.getReady");
    }

    /// <summary>Follows a run: the count-in, the clicks, the result; gives up when the run did not start or stalled.</summary>
    public void Poll()
    {
        if (!IsRunning) return;
        var engine = _host.Engine;
        if (engine is null)
        {
            Stop(L.T("cal.notStarted"));
            return;
        }
        var cal = engine.Calibrator;
        var state = cal.State;
        if (state == CalibrationState.Running)
        {
            _sawRunning = true;
            int played = cal.ClicksPlayed(engine.EstimateNow());
            Progress = (double)played / Math.Max(1, cal.TotalClicks);
            Status = played <= cal.CountInClicks
                ? L.F("cal.countIn", played, cal.CountInClicks)
                : L.F("cal.playing", played - cal.CountInClicks, cal.TotalClicks - cal.CountInClicks);
            return;
        }
        if (_sawRunning && state is CalibrationState.Done or CalibrationState.Failed)
        {
            Finish(cal.Result, state);
            return;
        }
        if (_clock.Elapsed.TotalSeconds - _startedAt > (_sawRunning ? 30 : 2)) Stop(L.T("cal.notStarted"));
    }

    /// <summary>The window closes: a run still going is called off (the clicks stop).</summary>
    public void Cancel()
    {
        if (IsRunning) _host.Engine?.Post(CommandType.CancelCalibration);
        IsRunning = false;
    }

    private void Stop(string status)
    {
        IsRunning = false;
        Status = status;
    }

    private void Finish(CalibrationResult? r, CalibrationState state)
    {
        IsRunning = false;
        StartText = L.T("cal.again");
        Progress = 1;
        _result = r;
        if (r is null || state != CalibrationState.Done || r.Matched == 0)
        {
            Status = L.F("cal.notRecognized", r?.Matched ?? 0, r?.Expected ?? 0);
            ResultText = "";
            return;
        }
        bool reliable = r.SpreadMs < 15 && r.Matched >= r.Expected / 2;
        Status = L.F("cal.recognized", r.Matched, r.Expected, r.SpreadMs);
        ResultText = Math.Abs(r.OffsetMs) < 1 ? L.F("cal.aligned", r.OffsetMs) : L.F("cal.offset", r.OffsetMs);
        if (!reliable) ResultText += L.T("cal.unreliable");
        CanApply = Math.Abs(r.OffsetMs) >= 0.5;
    }

    /// <summary>The window after a made-up run (pictures): 14 hits of 14, 6.4 ms late. Nothing is played or applied.</summary>
    internal void ShowDemo()
    {
        _result = new CalibrationResult(6.4, 2.1, 14, 14);
        Finish(_result, CalibrationState.Done);
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        if (_result is null) return;
        double next = Math.Clamp(_host.Settings.CurrentLatencyOffsetMs + _result.OffsetMs, -200, 500);
        _host.ApplyLatencyOffset(next);
        CanApply = false;
        ResultText = L.F("cal.applied", next);
        Current = CurrentText();
    }

    [RelayCommand]
    private void Reset()
    {
        _host.ApplyLatencyOffset(0);
        Current = CurrentText();
    }

    private string CurrentText() => L.F("cal.current", _host.Settings.CurrentLatencyOffsetMs);
}
