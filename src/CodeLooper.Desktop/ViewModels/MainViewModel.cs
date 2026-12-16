using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CodeLooper.Localization;
using CodeLooper.Services;

namespace CodeLooper.Desktop.ViewModels;

/// <summary>
/// The main window's view model, a copy of the WPF one (CodeLooper.App/ViewModels/MainViewModel.cs) that knows no UI
/// framework: states instead of brushes, <see cref="IUiThread"/> instead of WPF's dispatcher. It grows part by part
/// as the window moves over (docs/dev/mac-port.md, step 3); so far the language and the status of the audio and the
/// amp. Keep the texts and the logic the same as in the WPF one.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IUiThread _ui;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastStats;
    private long _lastGlitches = -1;
    private double _lastGlitchAt = double.NegativeInfinity;

    /// <param name="platform">The audio and MIDI devices.</param>
    /// <param name="ui">The UI thread.</param>
    /// <param name="sandbox">Settings for a developer run that saves nothing and leaves the amp alone (see <see cref="LooperHost"/>).</param>
    public MainViewModel(IPlatform platform, IUiThread ui, Settings.AppSettings? sandbox = null)
    {
        _ui = ui;
        Host = new LooperHost(platform, sandbox);
        Host.AudioStateChanged += () => Post(OnAudioStateChanged);
        Host.Amp.ConnectionChanged += () => Post(UpdateAmpStatus);
        L.Changed += OnLanguageChanged;
    }

    public LooperHost Host { get; }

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

    /// <summary>Texts made in code follow the language too: every text property is re-read.</summary>
    private void OnLanguageChanged()
    {
        UpdateAmpStatus();
        UpdateAudioStats();
        OnPropertyChanged(string.Empty);
    }

    // ------------------------------------------------------------------ run

    public void Start()
    {
        Host.StartAudio();
        if (!Host.IsSandbox)
        {
            Host.ConnectAmp();
            Host.ConnectExtraMidi();
        }
        UpdateAmpStatus();
    }

    /// <summary>Called by the window once per frame.</summary>
    public void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (now - _lastStats > 0.5)
        {
            _lastStats = now;
            UpdateAudioStats();
        }
    }

    // ------------------------------------------------------------------ status

    [ObservableProperty] private string _audioStatus = L.T("audio.notStarted");
    [ObservableProperty] private StatusLevel _audioLevel;
    [ObservableProperty] private string _audioDetails = "";
    [ObservableProperty] private string _ampStatus = L.T("code.notConnected");
    [ObservableProperty] private StatusLevel _ampLevel;
    [ObservableProperty] private bool _ampConnected;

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
    }

    private void UpdateAmpStatus()
    {
        AmpConnected = Host.Amp.IsConnected;
        AmpStatus = AmpConnected ? L.F("code.connected", Host.Amp.InputName) : L.T("code.notConnected");
        AmpLevel = AmpConnected ? StatusLevel.Ok : StatusLevel.Error;
    }

    // ------------------------------------------------------------------

    private void Post(Action a)
    {
        if (_ui.CheckAccess()) a();
        else _ui.Post(a);
    }

    public void Dispose()
    {
        L.Changed -= OnLanguageChanged;
        Host.SaveSettings();
        Host.Dispose();
    }
}
