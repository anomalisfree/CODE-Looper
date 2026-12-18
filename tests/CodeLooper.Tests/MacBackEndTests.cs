using System.Diagnostics;
using CodeLooper.Mac;
using CodeLooper.Mac.Audio;
using CodeLooper.Mac.Midi;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;

namespace CodeLooper.Tests;

/// <summary>The device-free parts of the macOS back end: choosing the CODE's devices and translating MIDI.</summary>
public class MacBackEndTests
{
    // As CoreAudio listed them on a Mac with the CODE on USB and also paired over Bluetooth (serial number made up).
    private static readonly MacAudioDevice[] MacWithCode =
    [
        new(0, "Микрофон (iPhone)", 1, 0, 48000, false, false),
        new(1, "CODE V0123456789", 0, 2, 44100, false, false), // the amp's Bluetooth audio
        new(2, "CODE", 1, 2, 48000, false, false),             // the amp's USB audio
        new(3, "Микрофон MacBook Pro", 1, 0, 48000, true, false),
        new(4, "Динамики MacBook Pro", 0, 2, 48000, false, true),
    ];

    private static long Seconds(double s) => (long)(s * System.Diagnostics.Stopwatch.Frequency);

    [Fact]
    public void A_stream_whose_callbacks_stop_for_a_second_counts_as_lost()
    {
        var watch = new CallbackWatch(960, 48000); // 20 ms buffers
        Assert.Equal(Seconds(1), watch.Limit);
        Assert.False(watch.Stalled(0, Seconds(0)));    // the first look only starts the watch
        Assert.False(watch.Stalled(0, Seconds(0.9)));  // CoreAudio may take a moment before the first callback
        Assert.False(watch.Stalled(12, Seconds(1.2))); // calling back
        Assert.False(watch.Stalled(50, Seconds(2.0)));
        Assert.False(watch.Stalled(50, Seconds(2.9)));
        Assert.True(watch.Stalled(50, Seconds(3.1)));  // nothing for 1.1 s: unplugged, or the Mac slept
    }

    [Fact]
    public void Callbacks_that_come_back_in_time_restart_the_watch()
    {
        var watch = new CallbackWatch(960, 48000);
        watch.Stalled(10, Seconds(0));
        Assert.False(watch.Stalled(10, Seconds(0.8)));
        Assert.False(watch.Stalled(11, Seconds(0.95)));
        Assert.False(watch.Stalled(11, Seconds(1.9)));
        Assert.True(watch.Stalled(11, Seconds(2.0)));
    }

    [Fact]
    public void Long_buffers_get_ten_buffers_before_the_stream_counts_as_lost()
    {
        var watch = new CallbackWatch(8192, 48000); // 170.7 ms buffers
        Assert.Equal(10L * 8192 * System.Diagnostics.Stopwatch.Frequency / 48000, watch.Limit);
        watch.Stalled(3, Seconds(0));
        Assert.False(watch.Stalled(3, Seconds(1.5)));
        Assert.True(watch.Stalled(3, Seconds(1.8)));
    }

    private static byte[] Bytes(string hex) => hex.Split(' ').Select(h => Convert.ToByte(h, 16)).ToArray();

    [Fact]
    public void Records_and_plays_through_the_USB_CODE_even_when_its_Bluetooth_output_comes_first()
    {
        var (capture, render) = MacAudioDevices.Choose(MacWithCode, null, null);
        Assert.Equal(2, capture?.Index);
        Assert.Equal(2, render?.Index);
    }

    [Fact]
    public void Devices_named_in_the_settings_win_and_unknown_names_fall_back_to_the_CODE()
    {
        var (capture, render) = MacAudioDevices.Choose(MacWithCode, "Микрофон MacBook Pro", "Динамики MacBook Pro");
        Assert.Equal(3, capture?.Index);
        Assert.Equal(4, render?.Index);

        // a Windows device id from settings carried over, or a device that is gone
        (capture, render) = MacAudioDevices.Choose(MacWithCode, "{0.0.1.00000000}.{guid}", "gone");
        Assert.Equal(2, capture?.Index);
        Assert.Equal(2, render?.Index);
    }

    [Fact]
    public void Without_the_CODE_the_system_defaults_are_used()
    {
        var withoutCode = MacWithCode.Where(d => !MacAudioDevices.IsCode(d)).ToArray();
        var (capture, render) = MacAudioDevices.Choose(withoutCode, null, null);
        Assert.Equal(3, capture?.Index);
        Assert.Equal(4, render?.Index);
        Assert.False(MacAudioDevices.IsCode(new MacAudioDevice(9, "Encoder", 2, 2, 48000, false, false)));
    }

    [Theory]
    [InlineData(20, 48000, 960)]
    [InlineData(3, 44100, 132)]
    [InlineData(0, 48000, 32)]
    public void Buffer_length_follows_the_setting_in_milliseconds(int ms, int rate, int frames) =>
        Assert.Equal(frames, PortAudioDuplex.FramesFor(ms, rate));

    [Fact]
    public void Received_channel_messages_read_as_on_Windows()
    {
        // the footswitch in SWITCH mode: buttons 1-3 as the CODE sent them on the Mac
        Assert.Equal(MidiMessage.FromShort(0xB0 | 75 << 8 | 0 << 16), MacMidiPorts.ToMessage(new ControlChangeEvent((SevenBitNumber)75, (SevenBitNumber)0)));
        Assert.Equal(MidiMessage.FromShort(0xB0 | 85 << 8 | 1 << 16), MacMidiPorts.ToMessage(new ControlChangeEvent((SevenBitNumber)85, (SevenBitNumber)1)));
        Assert.Equal(MidiMessage.FromShort(0xC5 | 32 << 8), MacMidiPorts.ToMessage(new ProgramChangeEvent((SevenBitNumber)32) { Channel = (FourBitNumber)5 }));
        Assert.Equal(MidiMessage.FromShort(0x93 | 60 << 8 | 100 << 16), MacMidiPorts.ToMessage(new NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100) { Channel = (FourBitNumber)3 }));
        Assert.Equal(MidiMessage.FromShort(0x90 | 60 << 8), MacMidiPorts.ToMessage(new NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)0))); // note off
        Assert.Equal(MidiMessage.FromShort(0xE0 | 0x11 << 8 | 0x45 << 16), MacMidiPorts.ToMessage(new PitchBendEvent(0x45 << 7 | 0x11)));
        Assert.Null(MacMidiPorts.ToMessage(new TimingClockEvent()));
        Assert.Null(MacMidiPorts.ToMessage(new ActiveSensingEvent()));
    }

    [Fact]
    public void Sent_messages_survive_the_round_trip()
    {
        MidiMessage[] messages =
        [
            MidiMessage.ControlChange(1, CodeCC.DelayOn, 1),
            MidiMessage.ProgramChange(16, 99),
            new(MidiKind.NoteOn, 10, 36, 127),
            new(MidiKind.NoteOff, 2, 36, 64),
            new(MidiKind.PitchBend, 1, 0x7F, 0x7F),
            new(MidiKind.ChannelPressure, 4, 90, 0),
            new(MidiKind.PolyPressure, 4, 60, 30),
        ];
        foreach (var m in messages)
            Assert.Equal(m, MacMidiPorts.ToMessage(MacMidiPorts.ToEvent(m)!));
        Assert.Null(MacMidiPorts.ToEvent(new MidiMessage(MidiKind.System, 0, 0xFA, 0)));
    }

    [Fact]
    public void SysEx_is_framed_for_DryWetMidi_and_back_for_the_looper()
    {
        // the read request the looper sends on connect: DryWetMIDI adds F0 itself and wants F7 in the data
        byte[] request = CodeSysEx.RecallCurrentSettings();
        Assert.Equal(request[1..], MacMidiPorts.SysExEvent(request).Data);
        Assert.Equal(request[1..], MacMidiPorts.SysExEvent(request[..^1]).Data); // F7 added when missing
        var sent = (NormalSysExEvent)MacMidiPorts.ToEvent(new MidiMessage(MidiKind.SysEx, 0, 0, 0, request))!;
        Assert.Equal(request[1..], sent.Data);

        // the amp's reply arrives without F0; the looper gets the whole message and parses it
        byte[] reply = Bytes("F0 00 21 15 30 10 03 73 03 1D 44 53 4C 20 43 6C 65 61 6E 20 20 20 20 20 20 20 20 20 00 23 3E 22 52 07 00 00 2D 38 3F 30 01 01 19 00 01 15 34 00 47 00 00 07 68 14 64 32 00 00 30 26 2B 25 01 00 01 06 0A 0B 0C 0D 1A 1B 1C 1D F7");
        var received = MacMidiPorts.ToMessage(new NormalSysExEvent(reply[1..]));
        Assert.Equal(MidiKind.SysEx, received?.Kind);
        Assert.Equal(reply, received?.SysEx);
        Assert.True(CodeSysEx.TryParseData(received!.Value.SysEx!, out var parsed));
        Assert.Equal("DSL Clean", parsed.Preset.Name);
    }

    [Fact]
    public void The_screen_is_kept_on_until_the_handle_is_disposed()
    {
        if (!OperatingSystem.IsMacOS()) return;
        string reason = $"CODE Looper test {Guid.NewGuid():N}";
        using (var screen = MacPower.KeepScreenOn(reason))
        {
            Assert.NotNull(screen);
            Assert.Contains(reason, Assertions()); // macOS lists it for this process
        }
        Assert.DoesNotContain(reason, Assertions());
    }

    [Fact]
    public void The_time_asleep_stands_still_while_the_Mac_is_awake()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var before = MacPower.TimeAsleep();
        Thread.Sleep(200);
        var after = MacPower.TimeAsleep();
        Assert.True(after >= before);
        Assert.True(after - before < TimeSpan.FromMilliseconds(50), $"grew by {(after - before).TotalMilliseconds} ms awake");
    }

    [Fact]
    public void The_Mac_is_listened_to_for_its_sleep_until_the_handle_is_disposed()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var notice = MacSleepNotice.Start(() => { });
        Assert.NotNull(notice);
        Assert.True(notice.Listening);
        Assert.Equal(0, notice.Notices);
        var stopped = Stopwatch.StartNew();
        notice.Dispose();
        notice.Dispose(); // twice is harmless
        Assert.False(notice.Listening);
        Assert.True(stopped.Elapsed < TimeSpan.FromSeconds(1), $"stopped in {stopped.ElapsedMilliseconds} ms");
    }

    private static string Assertions()
    {
        using var pmset = Process.Start(new ProcessStartInfo("/usr/bin/pmset", "-g assertions") { RedirectStandardOutput = true })!;
        string text = pmset.StandardOutput.ReadToEnd();
        pmset.WaitForExit();
        return text;
    }
}
