using CodeLooper.Localization;
using CodeLooper.Looper;

namespace CodeLooper.Desktop.ViewModels;

/// <summary>
/// The screen kept on while the looper is open, and the audio brought back after the computer slept: the stream dies
/// in the sleep (the driver reports a lost device), and the owner chose that the looper opens it again by itself, on
/// the same devices, with the loops kept but stopped and the metronome off, so nothing sounds through the amp when the
/// lid opens. Where the system says it is about to sleep (the Mac), everything stops before the sleep; the check after
/// it (<see cref="WatchSleep"/>) does it again and brings the audio back. A lost device without a sleep (the CODE
/// unplugged) still waits for Restart audio.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The first try comes a moment after the wake: USB devices come back after the computer.</summary>
    internal const double FirstTrySeconds = 2;

    /// <summary>Between tries, and how long a stream must run before it counts as back.</summary>
    internal const double RetrySeconds = 2;

    /// <summary>Awake time after the wake before the looper stops trying.</summary>
    internal const double GiveUpSeconds = 30;

    /// <summary>How long the audio thread is given, before the computer sleeps, to stop (a few buffers).</summary>
    internal const int StopBeforeSleepMs = 100;

    private IDisposable? _screenOn;
    private IDisposable? _sleepNotice;
    private SleepWatch? _sleepWatch;
    private double _nextSleepCheck;
    private AfterSleep? _afterSleep;

    /// <summary>The audio is being brought back after a sleep.</summary>
    internal bool RecoveringAfterSleep => _afterSleep is not null;

    /// <summary>Takes or lets go of the screen as the setting says; not in a silent developer run.</summary>
    internal void ApplyScreenOn()
    {
        bool want = Host.Settings.KeepScreenOn && !Host.Silent;
        if (want == (_screenOn is not null)) return;
        if (want)
        {
            try { _screenOn = Platform.KeepScreenOn("CODE Looper is open"); }
            catch (Exception ex) { AddLog(ex.Message); }
        }
        else
        {
            _screenOn!.Dispose();
            _screenOn = null;
        }
    }

    /// <summary>Screen and sleep: taken when the looper starts (not in a silent developer run).</summary>
    private void StartPower()
    {
        ApplyScreenOn();
        if (Host.Silent) return;
        try { _sleepNotice = Platform.OnWillSleep(BeforeSleep); }
        catch (Exception ex) { AddLog(ex.Message); }
    }

    private void StopPower()
    {
        _sleepNotice?.Dispose();
        _sleepNotice = null;
        _screenOn?.Dispose();
        _screenOn = null;
    }

    /// <summary>
    /// On the system's thread, as the computer goes to sleep: the loops stop and the metronome goes quiet now, while
    /// the audio still runs, and the sleep waits until the audio thread has done it.
    /// </summary>
    internal void BeforeSleep()
    {
        if (!Host.Settings.RecoverAfterSleep || Host.Engine is not { } engine) return;
        engine.Post(CommandType.StopAll);
        engine.Metronome.Enabled = false; // the audio thread reads it; the switch follows on the UI thread
        Post(() => { if (Metronome) Metronome = false; });
        Thread.Sleep(StopBeforeSleepMs);
    }

    /// <summary>
    /// On the window's frames, four times a second: did the computer sleep, and is the audio back after it.
    /// <paramref name="now"/> is the view model's clock in seconds (tests give their own).
    /// </summary>
    internal void WatchSleep(double now)
    {
        if (now < _nextSleepCheck) return;
        _nextSleepCheck = now + 0.25;
        _sleepWatch ??= new SleepWatch(Platform.TimeAsleep);
        if (_sleepWatch.Check() is { } slept) OnSlept(slept, now);
        if (_afterSleep is { } after) BringAudioBack(after, now);
    }

    private void OnSlept(TimeSpan slept, double now)
    {
        if (!Host.Settings.RecoverAfterSleep || Host.Audio is not { } audio) return;
        // stopped before anything is heard: the new stream handles this first; a take being recorded ends where the
        // sleep found it (nothing was recorded while the computer slept)
        Host.Engine?.Post(CommandType.StopAll);
        if (Metronome) Metronome = false; // it runs on its own; the player turns it on again
        _afterSleep = new AfterSleep(audio.CaptureName, audio.RenderName, Host.Amp.IsConnected, now);
        Say(L.F("log.slept", Duration(slept)));
    }

    private void BringAudioBack(AfterSleep after, double now)
    {
        if (now < after.Next) return;
        if (after.Opened && Host.Audio is not null && Host.AudioError is null)
        {
            // the stream has run for a while: it calls back (the driver reports one that does not within a second)
            _afterSleep = null;
            Say(L.T("log.audioBack"));
            // the USB MIDI ports came back too: the CODE's (the footswitch is on it) and an extra input; reads only
            if (after.AmpWasConnected) ReconnectAmp();
            if (!Host.IsSandbox && !string.IsNullOrWhiteSpace(Host.Settings.ExtraMidiInput)) Host.ConnectExtraMidi();
            return;
        }
        if (now >= after.Until)
        {
            _afterSleep = null;
            Host.StopAudio();
            Say(L.T("log.audioNotBack"));
            return;
        }
        // the dead stream goes first: the device list is read again only when no stream holds the driver
        Host.StopAudio();
        after.Opened = false;
        if (Present(after))
        {
            Host.StartAudio();
            RebuildTracks();
            after.Opened = Host.Audio is not null && Host.AudioError is null;
        }
        after.Next = now + RetrySeconds;
    }

    /// <summary>
    /// The devices the audio ran on before the sleep are there again. Without them the driver would open the
    /// computer's own instead, maybe at another rate, and a new rate would cost the loops.
    /// </summary>
    private bool Present(AfterSleep after)
    {
        try
        {
            return Platform.CaptureDevices().Any(d => d.Name == after.Capture) && Platform.RenderDevices().Any(d => d.Name == after.Render);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>In the log and as the notice beside the tabs.</summary>
    private void Say(string text)
    {
        AddLog(text);
        Notice = text;
        _noticeUntil = _clock.Elapsed.TotalSeconds + 12;
    }

    private static string Duration(TimeSpan time) =>
        time.TotalSeconds < 90 ? L.F("unit.secInt", (int)Math.Round(time.TotalSeconds)) : L.F("unit.min", (int)Math.Round(time.TotalMinutes));

    private sealed class AfterSleep(string capture, string render, bool ampWasConnected, double now)
    {
        public string Capture { get; } = capture;
        public string Render { get; } = render;
        public bool AmpWasConnected { get; } = ampWasConnected;
        public double Until { get; } = now + GiveUpSeconds;
        public double Next { get; set; } = now + FirstTrySeconds;

        /// <summary>A stream was opened on the devices and is being given time to show it calls back.</summary>
        public bool Opened { get; set; }
    }
}
