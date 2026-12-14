using System.Windows;
using System.Windows.Threading;
using CodeLooper.Localization;
using CodeLooper.App.ViewModels;
using CodeLooper.Looper;

namespace CodeLooper.App;

public partial class CalibrationWindow : Window
{
    private const int Clicks = 16;
    private const int CountIn = 2;
    private const double Interval = 0.6; // 100 BPM

    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;
    private DateTime _startedAt;
    private bool _running;
    private bool _sawRunning;
    private CalibrationResult? _result;

    public CalibrationWindow(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) => Poll(), Dispatcher);
        _timer.Stop();
        Closed += (_, _) =>
        {
            _timer.Stop();
            if (_running) _vm.Host.Engine?.Post(CommandType.CancelCalibration);
        };
        StatusText.Text = L.T("cal.ready");
        ShowCurrent();
    }

    private void ShowCurrent() =>
        CurrentText.Text = L.F("cal.current", _vm.Host.Settings.CurrentLatencyOffsetMs);

    private void OnStart(object sender, RoutedEventArgs e)
    {
        var engine = _vm.Host.Engine;
        if (engine is null || _vm.Host.Audio?.IsRunning != true)
        {
            StatusText.Text = L.T("cal.noAudio");
            return;
        }
        if (engine.Tracks.Any(t => t.State is TrackState.Recording or TrackState.Overdubbing or TrackState.Armed))
        {
            StatusText.Text = L.T("cal.stopRecording");
            return;
        }
        _result = null;
        ApplyButton.IsEnabled = false;
        ResultText.Text = "";
        engine.Post(CommandType.StartCalibration, -1, new CalibrationSetup(Clicks, Interval, CountIn));
        _running = true;
        _sawRunning = false;
        _startedAt = DateTime.UtcNow;
        StartButton.IsEnabled = false;
        StatusText.Text = L.T("cal.getReady");
        _timer.Start();
    }

    private void Poll()
    {
        var engine = _vm.Host.Engine;
        if (engine is null) { _timer.Stop(); return; }
        var cal = engine.Calibrator;
        var state = cal.State;
        if (state == CalibrationState.Running)
        {
            _sawRunning = true;
            int played = cal.ClicksPlayed(engine.EstimateNow());
            ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth * played / Math.Max(1, cal.TotalClicks);
            StatusText.Text = played <= cal.CountInClicks
                ? L.F("cal.countIn", played, cal.CountInClicks)
                : L.F("cal.playing", played - cal.CountInClicks, cal.TotalClicks - cal.CountInClicks);
            return;
        }
        if (_sawRunning && state is CalibrationState.Done or CalibrationState.Failed)
        {
            Finish(cal.Result);
            return;
        }
        if (DateTime.UtcNow - _startedAt > TimeSpan.FromSeconds(_sawRunning ? 30 : 2))
        {
            _running = false;
            _timer.Stop();
            StartButton.IsEnabled = true;
            StatusText.Text = L.T("cal.notStarted");
        }
    }

    private void Finish(CalibrationResult? r)
    {
        _running = false;
        _timer.Stop();
        StartButton.IsEnabled = true;
        StartButton.Content = L.T("cal.again");
        ProgressFill.Width = ((FrameworkElement)ProgressFill.Parent).ActualWidth;
        _result = r;
        if (r is null || _vm.Host.Engine?.Calibrator.State != CalibrationState.Done || r.Matched == 0)
        {
            StatusText.Text = L.F("cal.notRecognized", r?.Matched ?? 0, r?.Expected ?? 0);
            ResultText.Text = "";
            return;
        }
        bool reliable = r.SpreadMs < 15 && r.Matched >= r.Expected / 2;
        StatusText.Text = L.F("cal.recognized", r.Matched, r.Expected, r.SpreadMs);
        ResultText.Text = Math.Abs(r.OffsetMs) < 1
            ? L.F("cal.aligned", r.OffsetMs)
            : L.F("cal.offset", r.OffsetMs);
        if (!reliable) ResultText.Text += L.T("cal.unreliable");
        ApplyButton.IsEnabled = Math.Abs(r.OffsetMs) >= 0.5;
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        if (_result is null) return;
        double next = Math.Clamp(_vm.Host.Settings.CurrentLatencyOffsetMs + _result.OffsetMs, -200, 500);
        _vm.Host.ApplyLatencyOffset(next);
        ApplyButton.IsEnabled = false;
        ResultText.Text = L.F("cal.applied", next);
        ShowCurrent();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        _vm.Host.ApplyLatencyOffset(0);
        ShowCurrent();
    }
}
