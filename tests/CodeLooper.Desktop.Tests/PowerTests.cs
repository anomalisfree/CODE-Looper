using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Looper;
using CodeLooper.Settings;
using static CodeLooper.Desktop.Tests.TestWindow;

namespace CodeLooper.Desktop.Tests;

/// <summary>The screen kept on, the audio brought back after the computer slept, and one looper at a time.</summary>
public sealed class PowerTests : IDisposable
{
    private readonly string _language = L.Language;

    public void Dispose() => L.SetLanguage(_language);

    /// <summary>The lines the journal gets from now on (none reach a file in a test).</summary>
    private static List<string> Journal(MainViewModel vm)
    {
        var lines = new List<string>();
        vm.Host.Journaled += line => { lock (lines) lines.Add(line); };
        return lines;
    }

    private static List<string> SleepLines(List<string> journal)
    {
        lock (journal) return journal.Where(l => l.StartsWith("Sleep:", StringComparison.Ordinal)).ToList();
    }

    // ------------------------------------------------------------------ the screen

    [AvaloniaFact]
    public void The_screen_stays_on_while_the_looper_is_open_and_the_switch_lets_it_go()
    {
        var looper = new Looper("en");
        var journal = Journal(looper.Vm);
        Assert.True(looper.Vm.Host.Settings.KeepScreenOn); // on by default, as the owner asked
        Assert.Equal(1, looper.Platform.ScreenHeld);

        // off in the settings: the screen is let go at once; on again: taken again
        looper.Click(Find<Button>(looper.Window, "Settings"));
        var settings = looper.Dialog<SettingsWindow>();
        var box = Find<CheckBox>(settings, "SettingsScreenOn");
        Assert.True(box.IsChecked);
        box.IsChecked = false;
        looper.Click(Find<Button>(settings, "SettingsApply"));
        Assert.False(looper.Vm.Host.Settings.KeepScreenOn);
        Assert.Equal(0, looper.Platform.ScreenHeld);

        looper.Vm.Host.Settings.KeepScreenOn = true;
        looper.Vm.ApplyScreenOn();
        looper.Vm.ApplyScreenOn(); // once is enough
        Assert.Equal(1, looper.Platform.ScreenHeld);
        Assert.Equal(2, looper.Platform.ScreenReasons.Count);
        Assert.Equal(["Screen: let go (the switch is off).", "Screen: kept on while the looper is open."],
                     journal.Where(l => l.StartsWith("Screen:", StringComparison.Ordinal)));

        // closing the looper lets it go
        looper.Dispose();
        Assert.Equal(0, looper.Platform.ScreenHeld);
    }

    [AvaloniaFact]
    public void A_silent_run_leaves_the_screen_alone()
    {
        var platform = new FakePlatform();
        using var vm = new MainViewModel(platform, new AvaloniaUi(), new FakeDialogs(), AppSettings.Fresh());
        vm.Host.Silent = true; // the developer runs that take pictures
        vm.Start();
        Assert.Equal(0, platform.ScreenHeld);
        Assert.Empty(platform.ScreenReasons);
    }

    [AvaloniaFact]
    public void The_journal_says_what_the_system_offers()
    {
        // as on Windows: no word before a sleep; and a system with no way to keep the screen on
        var platform = new FakePlatform { SaysBeforeSleep = false, OffersScreen = false };
        using var vm = new MainViewModel(platform, new AvaloniaUi(), new FakeDialogs(), AppSettings.Fresh());
        var journal = Journal(vm);
        vm.Start();
        Assert.Contains("Screen: the system offers no way to keep it on.", journal);
        Assert.Contains("Sleep: the system does not say before it sleeps; the looper finds out after.", journal);

        var mac = new FakePlatform();
        using var other = new MainViewModel(mac, new AvaloniaUi(), new FakeDialogs(), AppSettings.Fresh());
        var lines = Journal(other);
        other.Start();
        Assert.Contains("Screen: kept on while the looper is open.", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Sleep:", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ after sleep

    /// <summary>A loop on track 2 playing, the metronome on, and track 1 recording a take.</summary>
    private static Looper Playing()
    {
        var looper = new Looper("en");
        var engine = looper.Vm.Host.Engine!;
        int length = engine.SampleRate * 2;
        engine.Post(CommandType.LoadTrack, 1, new TrackLoad(new float[length], length, true, 1f, 0f, false));
        engine.Post(CommandType.Play, 1);
        looper.Vm.Metronome = true;
        looper.Press(Key.Space, PhysicalKey.Space);
        looper.Run(25);
        Assert.Equal(TrackState.Recording, engine.Tracks[0].State);
        Assert.Equal(TrackState.Playing, engine.Tracks[1].State);
        return looper;
    }

    /// <summary>The computer sleeps <paramref name="time"/>; the view model looks <c>at</c> its time.</summary>
    private static void Sleep(Looper looper, double at, TimeSpan time)
    {
        looper.Vm.WatchSleep(at - 0.5); // how long it had slept before
        looper.Platform.Asleep += time;
        looper.Vm.WatchSleep(at);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void After_sleep_the_audio_comes_back_by_itself_with_the_loops_kept_but_stopped()
    {
        using var looper = Playing();
        var vm = looper.Vm;
        var engine = vm.Host.Engine!;
        int loop = engine.Tracks[1].Length;
        int opened = looper.Platform.Opened;
        var journal = Journal(vm);

        Sleep(looper, 1000, TimeSpan.FromMinutes(25));
        Assert.True(vm.RecoveringAfterSleep);
        string slept = L.F("log.slept", L.F("unit.min", 25));
        Assert.Equal(slept, vm.Notice);
        Assert.Contains(vm.AppLog, line => line.EndsWith(slept, StringComparison.Ordinal));
        Assert.False(vm.Metronome); // it would click through the amp on its own

        // the driver finds the stream dead (the CODE went away with the USB), and the CODE is not back yet
        var dead = looper.Audio;
        dead.Fail(L.T("audio.deviceLost"));
        Dispatcher.UIThread.RunJobs();
        var captures = looper.Platform.Captures.ToList();
        looper.Platform.Captures.Clear();
        vm.WatchSleep(1001);
        Assert.Equal(opened, looper.Platform.Opened); // a moment for the USB first
        vm.WatchSleep(1002.6);
        Assert.Equal(opened, looper.Platform.Opened); // not on another device instead
        Assert.Null(vm.Host.Audio);
        Assert.True(vm.RecoveringAfterSleep);

        // the CODE is back: the same engine on a new stream, and the stop is the first thing it does
        looper.Platform.Captures.AddRange(captures);
        vm.WatchSleep(1004.7);
        Assert.Equal(opened + 1, looper.Platform.Opened);
        Assert.NotSame(dead, looper.Audio);
        Assert.True(looper.Audio.IsRunning);
        Assert.Same(engine, vm.Host.Engine);
        looper.Run();
        Assert.Equal(TrackState.Stopped, engine.Tracks[0].State); // the take ends where the sleep found it
        Assert.True(engine.Tracks[0].Length > 0);
        Assert.Equal(TrackState.Stopped, engine.Tracks[1].State);
        Assert.Equal(loop, engine.Tracks[1].Length);
        Assert.Equal(vm.Tracks.Count, engine.Tracks.Count);

        // it has run a while: back, and the player starts the loops again
        vm.WatchSleep(1006.8);
        Assert.False(vm.RecoveringAfterSleep);
        Assert.Equal(L.T("log.audioBack"), vm.Notice);
        Assert.Equal(StatusLevel.Ok, vm.AudioLevel);
        engine.Post(CommandType.PlayAll);
        looper.Run();
        Assert.Equal(TrackState.Playing, engine.Tracks[1].State);

        // the journal tells it afterwards: the sleep, the lost device, each try, the audio back
        Assert.Equal([
            "Sleep: the computer slept 1500 s; loops stopped, metronome off; the audio comes back on “Test input” → “Test output”.",
            "Sleep: try 1, “Test input” or “Test output” is not listed yet.",
            "Sleep: try 2, the audio opened; it must run two seconds.",
            "Sleep: the audio is back, 6.8 s after the wake, try 2.",
        ], SleepLines(journal));
        Assert.Contains(L.T("audio.deviceLost"), journal);
        Assert.Contains(journal, l => l.StartsWith("Audio: “Test input” → “Test output”", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void Before_the_computer_sleeps_everything_stops_while_the_audio_still_runs()
    {
        using var looper = Playing();
        var vm = looper.Vm;
        var engine = vm.Host.Engine!;
        Assert.NotNull(looper.Platform.WillSleep);
        var journal = Journal(vm);

        // the system says so on a thread of its own, and waits for the answer
        var said = Task.Run(() => looper.Platform.WillSleep!());
        Assert.True(said.Wait(TimeSpan.FromSeconds(5)));
        Assert.False(engine.Metronome.Enabled); // quiet at once
        looper.Audio.Pump(1);                   // the audio thread's next block
        Assert.Equal(TrackState.Stopped, engine.Tracks[0].State);
        Assert.Equal(TrackState.Stopped, engine.Tracks[1].State);
        Assert.True(engine.Tracks[0].Length > 0);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.Metronome);
        Assert.Equal(["Sleep: the computer goes to sleep; all loops and the metronome stopped."], SleepLines(journal));

        // after the sleep the audio comes back as usual
        Sleep(looper, 1000, TimeSpan.FromMinutes(10));
        looper.Audio.Fail(L.T("audio.deviceLost"));
        vm.WatchSleep(1002.6);
        vm.WatchSleep(1004.7);
        Assert.False(vm.RecoveringAfterSleep);
        Assert.True(looper.Audio.IsRunning);
    }

    [AvaloniaFact]
    public void Closing_the_looper_or_a_silent_run_asks_the_system_nothing()
    {
        var looper = new Looper("en");
        Assert.NotNull(looper.Platform.WillSleep);
        looper.Dispose();
        Assert.Null(looper.Platform.WillSleep);

        var platform = new FakePlatform();
        using var vm = new MainViewModel(platform, new AvaloniaUi(), new FakeDialogs(), AppSettings.Fresh());
        vm.Host.Silent = true;
        vm.Start();
        Assert.Null(platform.WillSleep);
    }

    [AvaloniaFact]
    public void A_stream_that_dies_again_is_opened_again_until_it_holds()
    {
        using var looper = Playing();
        var vm = looper.Vm;
        int opened = looper.Platform.Opened;
        Sleep(looper, 1000, TimeSpan.FromSeconds(45));
        Assert.Equal(L.F("log.slept", L.F("unit.secInt", 45)), vm.Notice);
        looper.Audio.Fail(L.T("audio.deviceLost"));

        vm.WatchSleep(1002.6);
        Assert.Equal(opened + 1, looper.Platform.Opened);
        looper.Audio.Fail(L.T("audio.deviceLost")); // opened too early: the device went away once more
        Dispatcher.UIThread.RunJobs();
        vm.WatchSleep(1004.7);
        Assert.Equal(opened + 2, looper.Platform.Opened);
        Assert.True(vm.RecoveringAfterSleep);
        vm.WatchSleep(1006.8);
        Assert.False(vm.RecoveringAfterSleep);
        Assert.True(looper.Audio.IsRunning);
    }

    [AvaloniaFact]
    public void Without_its_devices_the_looper_gives_up_after_half_a_minute_and_Restart_audio_still_works()
    {
        using var looper = Playing();
        var vm = looper.Vm;
        var engine = vm.Host.Engine!;
        int opened = looper.Platform.Opened;
        var journal = Journal(vm);
        Sleep(looper, 1000, TimeSpan.FromMinutes(60));
        looper.Audio.Fail(L.T("audio.deviceLost"));
        var renders = looper.Platform.Renders.ToList();
        looper.Platform.Renders.Clear();

        for (double t = 1001; t < 1032; t += 0.5) vm.WatchSleep(t);
        Assert.False(vm.RecoveringAfterSleep);
        Assert.Equal(L.T("log.audioNotBack"), vm.Notice);
        Assert.Equal(opened, looper.Platform.Opened);
        Assert.Null(vm.Host.Audio);
        Assert.Equal(StatusLevel.Error, vm.AudioLevel);

        var lines = SleepLines(journal);
        Assert.Equal(16, lines.Count); // slept, 14 tries every two seconds, gave up
        Assert.Matches(@"^Sleep: try 14, “Test input” or “Test output” is not listed yet\.$", lines[^2]);
        Assert.Equal("Sleep: the audio did not come back within 30 s (14 tries); waiting for Restart audio.", lines[^1]);

        looper.Platform.Renders.AddRange(renders);
        vm.RestartAudioCommand.Execute(null);
        looper.Run();
        Assert.Contains("Restart audio (the player).", journal);
        Assert.True(looper.Audio.IsRunning);
        Assert.Equal(TrackState.Stopped, engine.Tracks[1].State);
        Assert.True(engine.Tracks[1].Length > 0);
    }

    [AvaloniaFact]
    public void With_the_switch_off_a_sleep_changes_nothing()
    {
        using var looper = Playing();
        var vm = looper.Vm;
        vm.Host.Settings.RecoverAfterSleep = false;
        int opened = looper.Platform.Opened;
        var journal = Journal(vm);

        looper.Platform.WillSleep!();
        Sleep(looper, 1000, TimeSpan.FromMinutes(25));
        for (double t = 1001; t < 1010; t += 0.5) vm.WatchSleep(t);
        looper.Run();
        Assert.False(vm.RecoveringAfterSleep);
        Assert.True(vm.Metronome);
        Assert.Equal(opened, looper.Platform.Opened);
        Assert.Equal(TrackState.Playing, vm.Host.Engine!.Tracks[1].State);
        Assert.Equal([
            "Sleep: the computer goes to sleep; bringing the audio back is off, nothing stopped.",
            "Sleep: the computer slept 1500 s; bringing the audio back is off.",
        ], SleepLines(journal));
    }

    [AvaloniaFact]
    public void The_sleep_switch_is_in_the_settings()
    {
        using var looper = new Looper("en");
        Assert.True(looper.Vm.Host.Settings.RecoverAfterSleep);
        looper.Click(Find<Button>(looper.Window, "Settings"));
        var settings = looper.Dialog<SettingsWindow>();
        var box = Find<CheckBox>(settings, "SettingsAfterSleep");
        Assert.True(box.IsChecked);
        box.IsChecked = false;
        looper.Click(Find<Button>(settings, "SettingsApply"));
        Assert.False(looper.Vm.Host.Settings.RecoverAfterSleep);
        Assert.True(looper.Vm.Host.Settings.KeepScreenOn); // the other switch untouched
    }

    [Fact]
    public void Only_a_sleep_of_two_seconds_or_more_counts()
    {
        TimeSpan? asleep = TimeSpan.FromHours(3); // slept before the looper started: not counted
        var watch = new SleepWatch(() => asleep);
        Assert.Null(watch.Check());
        asleep += TimeSpan.FromSeconds(1.5);
        Assert.Null(watch.Check());
        asleep += TimeSpan.FromSeconds(40);
        Assert.Equal(TimeSpan.FromSeconds(40), watch.Check());
        Assert.Null(watch.Check()); // counted once

        asleep = null; // a system that cannot tell
        Assert.Null(watch.Check());
        asleep = TimeSpan.FromHours(5);
        Assert.Null(watch.Check());
    }

    // ------------------------------------------------------------------ one looper at a time

    [Fact]
    public void A_second_looper_finds_the_first_one_holding_the_lock()
    {
        string name = $@"Local\CodeLooper.Test.{Guid.NewGuid():N}";
        var first = SingleInstance.TryTake(name);
        Assert.NotNull(first);
        Assert.Null(OnAnotherThread(() => SingleInstance.TryTake(name), keep: false));

        first!.Dispose();
        Assert.NotNull(OnAnotherThread(() => SingleInstance.TryTake(name), keep: false));
    }

    [Fact]
    public void A_looper_that_ended_without_letting_go_leaves_the_lock_free()
    {
        string name = $@"Local\CodeLooper.Test.{Guid.NewGuid():N}";
        Assert.NotNull(OnAnotherThread(() => SingleInstance.TryTake(name), keep: true)); // the thread ends holding it
        var next = SingleInstance.TryTake(name);
        Assert.NotNull(next);
        next!.Dispose();
    }

    /// <summary>Takes the lock on a thread of its own, as another looper would; lets go there unless <paramref name="keep"/>.</summary>
    private static IDisposable? OnAnotherThread(Func<IDisposable?> take, bool keep)
    {
        IDisposable? taken = null;
        var thread = new Thread(() =>
        {
            taken = take();
            if (!keep) taken?.Dispose();
        });
        thread.Start();
        thread.Join();
        return taken;
    }

    [AvaloniaFact]
    public void The_second_looper_says_so_in_a_window_of_its_own_and_ends_when_it_closes()
    {
        L.SetLanguage("ru");
        bool ended = false;
        var window = MessageWindow.ShowAlone(L.T("app.alreadyRunning"), () => ended = true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);
        Assert.Null(window.Owner);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "CODE Looper уже запущен.");

        var ok = Find<Button>(window, "MessageOk");
        ok.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);
        Assert.True(ended);
    }
}
