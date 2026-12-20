using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Looper;
using static CodeLooper.Desktop.Tests.TestWindow;

namespace CodeLooper.Desktop.Tests;

/// <summary>The settings and the latency calibration, on fake devices: no click reaches an amp.</summary>
public sealed class DialogsTests : IDisposable
{
    private readonly string _language = L.Language;

    public void Dispose() => L.SetLanguage(_language);

    public static TheoryData<string> Languages => [.. L.Languages.Select(l => l.Code)];

    private static (SettingsWindow Window, SettingsViewModel Vm) OpenSettings(Looper looper, string button = "Settings")
    {
        looper.Click(Find<Button>(looper.Window, button));
        var window = looper.Dialog<SettingsWindow>();
        return (window, (SettingsViewModel)window.DataContext!);
    }

    private static (CalibrationWindow Window, CalibrationViewModel Vm) OpenCalibration(Looper looper, string button = "Calibrate")
    {
        looper.Click(Find<Button>(looper.Window, button));
        var window = looper.Dialog<CalibrationWindow>();
        return (window, (CalibrationViewModel)window.DataContext!);
    }

    private static void LoadLoop(Looper looper)
    {
        var engine = looper.Vm.Host.Engine!;
        engine.Post(CommandType.LoadTrack, 0, new TrackLoad(new float[engine.SampleRate], engine.SampleRate, true, 1f, 0f, false));
        engine.Post(CommandType.Play, 0);
        looper.Run();
    }

    // ------------------------------------------------------------------ settings

    [AvaloniaFact]
    public void Settings_open_from_the_header_and_the_audio_tab_and_Cancel_changes_nothing()
    {
        using var looper = new Looper("en");
        var s = looper.Vm.Host.Settings;
        string before = System.Text.Json.JsonSerializer.Serialize(s);
        int opened = looper.Platform.Opened;

        var (window, vm) = OpenSettings(looper);
        Assert.True(window.IsVisible);
        Assert.Equal("Test input", vm.Capture?.Name);   // the device the audio runs on
        Assert.Equal("Test output", vm.Render?.Name);
        vm.Buffer = vm.Buffers.First(b => b.Value == 5);
        vm.TrackCount = vm.TrackCounts.First(c => c.Value == 2);
        looper.Click(Find<Button>(window, "SettingsCancel"));
        Assert.False(window.IsVisible);
        Assert.Empty(looper.Window.OwnedWindows);
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(s));
        Assert.Equal(opened, looper.Platform.Opened);

        // the same window from the Audio tab
        looper.Click(looper.Window.Tabs.Items.OfType<TabItem>().ElementAt(3));
        var (again, _) = OpenSettings(looper, "AudioSettings");
        looper.Click(Find<Button>(again, "SettingsCancel"));
        Assert.Empty(looper.Window.OwnedWindows);
    }

    [AvaloniaFact]
    public void A_new_buffer_restarts_the_audio_and_an_untouched_device_stays_unsaved()
    {
        using var looper = new Looper("en");
        var s = looper.Vm.Host.Settings;
        Assert.Null(s.CaptureDeviceId);
        int opened = looper.Platform.Opened;

        var (window, vm) = OpenSettings(looper);
        Find<ComboBox>(window, "SettingsBuffer").SelectedItem = vm.Buffers.First(b => b.Value == 10);
        looper.Click(Find<Button>(window, "SettingsApply"));
        Assert.False(window.IsVisible);
        Assert.Equal(10, s.BufferMs);
        Assert.Equal(opened + 1, looper.Platform.Opened);
        Assert.Equal(10, looper.Platform.Options!.BufferMs);
        Assert.True(looper.Audio.IsRunning);
        // the device found is not pinned: a CODE plugged in later is still found
        Assert.Null(s.CaptureDeviceId);
        Assert.Null(s.RenderDeviceId);
    }

    [AvaloniaFact]
    public void Another_input_device_has_its_own_channels()
    {
        using var looper = new Looper("en");
        var (window, vm) = OpenSettings(looper);
        Assert.Single(vm.Channels); // a mono input: its one channel
        var channels = Find<ComboBox>(window, "SettingsChannel");
        Find<ComboBox>(window, "SettingsCapture").SelectedItem = vm.Captures.Single(d => d.Id == "in-2");
        looper.Run();
        Assert.Equal(5, vm.Channels.Count); // the sum of all, then each of 4
        Assert.Equal(5, channels.ItemCount);
        channels.SelectedItem = vm.Channels[3];
        looper.Click(Find<Button>(window, "SettingsApply"));
        var s = looper.Vm.Host.Settings;
        Assert.Equal("in-2", s.CaptureDeviceId);
        Assert.Equal(2, s.InputChannel);
        Assert.Equal("in-2", looper.Platform.Options!.CaptureDeviceId);
        Assert.Equal(2, looper.Platform.Options.InputChannel);
    }

    [AvaloniaFact]
    public void The_WASAPI_mode_is_offered_only_where_there_is_one()
    {
        using var looper = new Looper("en");
        var (window, vm) = OpenSettings(looper);
        Assert.False(Find<RadioButton>(window, "SettingsExclusive").IsEffectivelyVisible);
        Assert.Equal(L.T("settings.bufferNote"), Find<TextBlock>(window, "SettingsAudioNote").Text);
        looper.Click(Find<Button>(window, "SettingsCancel"));

        looper.Platform.HasExclusiveMode = true;
        (window, vm) = OpenSettings(looper);
        var exclusive = Find<RadioButton>(window, "SettingsExclusive");
        Assert.True(exclusive.IsEffectivelyVisible);
        Assert.True(Find<RadioButton>(window, "SettingsShared").IsChecked);
        Assert.Equal(L.T("settings.exclusiveNote"), Find<TextBlock>(window, "SettingsAudioNote").Text);
        looper.Click(exclusive);
        Assert.True(vm.Exclusive);
        looper.Click(Find<Button>(window, "SettingsApply"));
        Assert.True(looper.Vm.Host.Settings.Exclusive);
        Assert.True(looper.Platform.Options!.Exclusive);
    }

    [AvaloniaFact]
    public void Fewer_tracks_ask_first_and_No_keeps_the_loops()
    {
        using var looper = new Looper("en");
        LoadLoop(looper);
        var (window, vm) = OpenSettings(looper);
        vm.TrackCount = vm.TrackCounts.First(c => c.Value == 2);

        looper.Dialogs.Answer = false;
        looper.Click(Find<Button>(window, "SettingsApply"));
        Assert.Equal(new[] { L.T("settings.resetWarning") }, looper.Dialogs.Questions);
        Assert.True(window.IsVisible);
        Assert.Equal(4, looper.Vm.Host.Settings.TrackCount);
        Assert.True(looper.Vm.Host.Engine!.Tracks[0].Length > 0);

        looper.Dialogs.Answer = true;
        looper.Click(Find<Button>(window, "SettingsApply"));
        Assert.False(window.IsVisible);
        Assert.Equal(2, looper.Vm.Host.Settings.TrackCount);
        Assert.Equal(2, looper.Vm.Host.Engine!.Tracks.Count);
        Assert.Equal(2, looper.Vm.Tracks.Count);
    }

    [AvaloniaFact]
    public void Switches_and_numbers_reach_the_looper_without_a_restart()
    {
        using var looper = new Looper("en");
        int opened = looper.Platform.Opened;
        var (window, vm) = OpenSettings(looper);
        Find<TextBox>(window, "SettingsOffset").Text = "12,5";
        Find<TextBox>(window, "SettingsFootLatency").Text = "9";
        looper.Click(Find<CheckBox>(window, "SettingsMonitor"));
        looper.Click(Find<CheckBox>(window, "SettingsDoubleStop"));
        looper.Click(Find<Button>(window, "SettingsApply"));

        var s = looper.Vm.Host.Settings;
        Assert.Equal(12.5, s.CurrentLatencyOffsetMs);
        Assert.Equal(600, looper.Audio.ExtraInputLatencyFrames);
        Assert.Equal(9, s.ControllerLatencyMs);
        Assert.True(s.SoftwareMonitoring);
        Assert.Equal(1f, looper.Vm.Host.Engine!.MonitorGain);
        Assert.False(s.DoubleStopClears);
        Assert.Equal(opened, looper.Platform.Opened);
    }

    [AvaloniaFact]
    public void The_language_chosen_in_the_settings_switches_the_app()
    {
        using var looper = new Looper("en");
        var (window, vm) = OpenSettings(looper);
        Find<ComboBox>(window, "SettingsLanguage").SelectedItem = vm.Languages.Single(l => l.Code == "ru");
        looper.Click(Find<Button>(window, "SettingsApply"));
        Assert.Equal("ru", L.Language);
        Assert.Equal("ru", looper.Vm.Host.Settings.Language);
        Assert.Equal(L.T("main.settings"), Find<Button>(looper.Window, "Settings").Content);
    }

    // ------------------------------------------------------------------ calibration

    /// <summary>Runs the calibration's clicks through the fake audio, following it as the window does.</summary>
    private static void RunCalibration(Looper looper, CalibrationViewModel vm)
    {
        for (int i = 0; i < 400 && vm.IsRunning; i++)
        {
            looper.Run(5);
            vm.Poll();
        }
        Assert.False(vm.IsRunning);
    }

    /// <summary>
    /// The clicks come back into the input 25 ms late (a loop from the output to the input, as through the amp and a
    /// muted string): the calibration finds the 25 ms, Apply corrects them, a second run finds the loops aligned.
    /// </summary>
    [AvaloniaFact]
    public void Calibration_finds_a_known_delay_and_Apply_corrects_it()
    {
        using var looper = new Looper("en");
        looper.Audio.LoopbackFrames = 1200; // 25 ms at 48 kHz
        var (window, vm) = OpenCalibration(looper);
        Assert.Equal(L.T("cal.ready"), Find<TextBlock>(window, "CalibrationStatus").Text);
        Assert.Contains(OperatingSystem.IsWindows() ? "Windows" : "macOS", Find<TextBlock>(window, "CalibrationIntro").Text);

        looper.Click(Find<Button>(window, "CalibrationStart"));
        Assert.True(vm.IsRunning);
        Assert.False(Find<Button>(window, "CalibrationStart").IsEffectivelyEnabled);
        RunCalibration(looper, vm);
        var result = looper.Vm.Host.Engine!.Calibrator.Result!;
        Assert.Equal(CalibrationState.Done, looper.Vm.Host.Engine.Calibrator.State);
        Assert.Equal(result.Expected, result.Matched);
        Assert.InRange(result.OffsetMs, 23.5, 26.5);
        Assert.Equal(L.F("cal.offset", result.OffsetMs), Find<TextBlock>(window, "CalibrationResult").Text);
        Assert.Equal(1, vm.Progress);
        Assert.Equal(L.T("cal.again"), Find<Button>(window, "CalibrationStart").Content);

        var apply = Find<Button>(window, "CalibrationApply");
        Assert.True(apply.IsEffectivelyEnabled);
        looper.Click(apply);
        Assert.Equal(result.OffsetMs, looper.Vm.Host.Settings.CurrentLatencyOffsetMs, 3);
        Assert.InRange(looper.Audio.ExtraInputLatencyFrames, 1130, 1270);
        Assert.False(apply.IsEffectivelyEnabled);
        Assert.Equal(L.F("cal.current", looper.Vm.Host.Settings.CurrentLatencyOffsetMs), Find<TextBlock>(window, "CalibrationCurrent").Text);

        // again: now aligned
        looper.Click(Find<Button>(window, "CalibrationStart"));
        RunCalibration(looper, vm);
        var second = looper.Vm.Host.Engine.Calibrator.Result!;
        Assert.InRange(second.OffsetMs, -1.5, 1.5);

        looper.Click(Find<Button>(window, "CalibrationReset"));
        Assert.Equal(0, looper.Vm.Host.Settings.CurrentLatencyOffsetMs);
        Assert.Equal(0, looper.Audio.ExtraInputLatencyFrames);
        looper.Click(Find<Button>(window, "CalibrationClose"));
        Assert.Empty(looper.Window.OwnedWindows);
    }

    [AvaloniaFact]
    public void Calibration_needs_running_audio_and_no_recording()
    {
        using var looper = new Looper("en");
        var engine = looper.Vm.Host.Engine!;
        engine.Post(CommandType.RecPlay, 0);
        looper.Run();
        Assert.Equal(TrackState.Recording, engine.Tracks[0].State);
        var (window, vm) = OpenCalibration(looper);
        looper.Click(Find<Button>(window, "CalibrationStart"));
        Assert.False(vm.IsRunning);
        Assert.Equal(L.T("cal.stopRecording"), vm.Status);

        looper.Audio.Fail(L.T("audio.deviceLost"));
        looper.Click(Find<Button>(window, "CalibrationStart"));
        Assert.False(vm.IsRunning);
        Assert.Equal(L.T("cal.noAudio"), vm.Status);
    }

    [AvaloniaFact]
    public void Silence_is_not_a_result_and_closing_calls_a_run_off()
    {
        using var looper = new Looper("en");
        var (window, vm) = OpenCalibration(looper, "Calibrate");
        looper.Click(Find<Button>(window, "CalibrationStart"));
        RunCalibration(looper, vm);
        Assert.Equal(L.F("cal.notRecognized", 0, looper.Vm.Host.Engine!.Calibrator.Result?.Expected ?? 0), vm.Status);
        Assert.False(vm.CanApply);

        looper.Click(Find<Button>(window, "CalibrationStart"));
        looper.Run(20);
        vm.Poll();
        Assert.Equal(CalibrationState.Running, looper.Vm.Host.Engine.Calibrator.State);
        looper.Click(Find<Button>(window, "CalibrationClose"));
        looper.Run();
        Assert.NotEqual(CalibrationState.Running, looper.Vm.Host.Engine.Calibrator.State);
    }

    // ------------------------------------------------------------------ languages

    /// <summary>Both windows in every language, the settings also with the WASAPI row (Windows): no text cut, nothing out of the window.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void The_dialogs_fit_in_every_language(string code)
    {
        using var looper = new Looper(code);
        var problems = new List<string>();
        foreach (bool exclusive in new[] { false, true })
        {
            looper.Platform.HasExclusiveMode = exclusive;
            var (settings, _) = OpenSettings(looper);
            problems.AddRange(Fit(settings).Select(p => $"settings{(exclusive ? " (WASAPI)" : "")}: {p}"));
            looper.Click(Find<Button>(settings, "SettingsCancel"));
        }

        var (calibration, vm) = OpenCalibration(looper);
        vm.ShowDemo();
        looper.Run();
        calibration.UpdateLayout();
        problems.AddRange(Fit(calibration).Select(p => $"calibration: {p}"));
        Assert.True(problems.Count == 0, $"{code}:\n" + string.Join("\n", problems.Distinct()));
    }

    /// <summary>The texts of <paramref name="window"/> whole, and every control inside it.</summary>
    private static List<string> Fit(Window window)
    {
        var problems = TextProblems(window, window);
        var inside = new Rect(window.ClientSize).Deflate(4);
        foreach (var c in window.GetVisualDescendants().OfType<Avalonia.Controls.Control>()
                     .Where(c => c is Button or ComboBox or TextBox or CheckBox or RadioButton && c.IsEffectivelyVisible))
        {
            if (!inside.Contains(InWindow(window, c)))
                problems.Add($"{c.GetType().Name} {Avalonia.Automation.AutomationProperties.GetAutomationId(c)} sticks out of the window");
        }
        return problems;
    }
}
