using CodeLooper.Midi;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;

namespace CodeLooper.Mac.Midi;

/// <summary>The Mac's MIDI ports (CoreMIDI through DryWetMIDI), for <see cref="Marshall.CodeAmp"/>.</summary>
public sealed class MacMidiPorts : IMidiPorts
{
    public IReadOnlyList<string> Inputs()
    {
        var all = InputDevice.GetAll();
        try { return all.Select(d => d.Name).ToList(); }
        finally { foreach (var d in all) d.Dispose(); }
    }

    public IReadOnlyList<string> Outputs()
    {
        var all = OutputDevice.GetAll();
        try { return all.Select(d => d.Name).ToList(); }
        finally { foreach (var d in all) d.Dispose(); }
    }

    public IMidiInput OpenInput(int index) => new MacMidiInput(InputDevice.GetByIndex(index));
    public IMidiOutput OpenOutput(int index) => new MacMidiOutput(OutputDevice.GetByIndex(index));

    /// <summary>
    /// A received event as the looper sees it (the same as <see cref="MidiMessage.FromShort"/> gives on Windows);
    /// null for active sensing, clock and what the looper has no use for.
    /// SysEx: DryWetMIDI keeps the bytes after F0, the looper the whole message, F0 to F7.
    /// </summary>
    public static MidiMessage? ToMessage(MidiEvent e) => e switch
    {
        NoteOnEvent n when n.Velocity == 0 => new MidiMessage(MidiKind.NoteOff, n.Channel + 1, n.NoteNumber, 0),
        NoteOnEvent n => new MidiMessage(MidiKind.NoteOn, n.Channel + 1, n.NoteNumber, n.Velocity),
        NoteOffEvent n => new MidiMessage(MidiKind.NoteOff, n.Channel + 1, n.NoteNumber, n.Velocity),
        NoteAftertouchEvent a => new MidiMessage(MidiKind.PolyPressure, a.Channel + 1, a.NoteNumber, a.AftertouchValue),
        ControlChangeEvent cc => new MidiMessage(MidiKind.ControlChange, cc.Channel + 1, cc.ControlNumber, cc.ControlValue),
        ProgramChangeEvent pc => new MidiMessage(MidiKind.ProgramChange, pc.Channel + 1, pc.ProgramNumber, 0),
        ChannelAftertouchEvent a => new MidiMessage(MidiKind.ChannelPressure, a.Channel + 1, a.AftertouchValue, 0),
        PitchBendEvent pb => new MidiMessage(MidiKind.PitchBend, pb.Channel + 1, pb.PitchValue & 0x7F, (pb.PitchValue >> 7) & 0x7F),
        NormalSysExEvent sx => new MidiMessage(MidiKind.SysEx, 0, 0, 0, [0xF0, .. sx.Data ?? []]),
        StartEvent => new MidiMessage(MidiKind.System, 0, 0xFA, 0),
        ContinueEvent => new MidiMessage(MidiKind.System, 0, 0xFB, 0),
        StopEvent => new MidiMessage(MidiKind.System, 0, 0xFC, 0),
        ResetEvent => new MidiMessage(MidiKind.System, 0, 0xFF, 0),
        TuneRequestEvent => new MidiMessage(MidiKind.System, 0, 0xF6, 0),
        SongSelectEvent s => new MidiMessage(MidiKind.System, 0, 0xF3, s.Number),
        SongPositionPointerEvent p => new MidiMessage(MidiKind.System, 0, 0xF2, p.PointerValue & 0x7F),
        _ => null, // active sensing, clock, MIDI time code, escape SysEx
    };

    /// <summary>A message to send; null for system messages, which the looper never sends.</summary>
    public static MidiEvent? ToEvent(MidiMessage m)
    {
        var ch = (FourBitNumber)(byte)(Math.Clamp(m.Channel, 1, 16) - 1);
        var d1 = (SevenBitNumber)(byte)(m.Data1 & 0x7F);
        var d2 = (SevenBitNumber)(byte)(m.Data2 & 0x7F);
        return m.Kind switch
        {
            MidiKind.NoteOff => new NoteOffEvent(d1, d2) { Channel = ch },
            MidiKind.NoteOn => new NoteOnEvent(d1, d2) { Channel = ch },
            MidiKind.PolyPressure => new NoteAftertouchEvent(d1, d2) { Channel = ch },
            MidiKind.ControlChange => new ControlChangeEvent(d1, d2) { Channel = ch },
            MidiKind.ProgramChange => new ProgramChangeEvent(d1) { Channel = ch },
            MidiKind.ChannelPressure => new ChannelAftertouchEvent(d1) { Channel = ch },
            MidiKind.PitchBend => new PitchBendEvent((ushort)((m.Data1 & 0x7F) | ((m.Data2 & 0x7F) << 7))) { Channel = ch },
            MidiKind.SysEx when m.SysEx is { Length: > 0 } bytes => SysExEvent(bytes),
            _ => null,
        };
    }

    /// <summary>A complete SysEx message (F0 ... F7) as DryWetMIDI sends it: the bytes after F0, ending with F7.</summary>
    public static NormalSysExEvent SysExEvent(byte[] bytes)
    {
        var data = bytes.Length > 0 && bytes[0] == 0xF0 ? bytes[1..] : bytes;
        if (data.Length == 0 || data[^1] != 0xF7) data = [.. data, 0xF7];
        return new NormalSysExEvent(data);
    }
}

/// <summary>A CoreMIDI input. Events fire on DryWetMIDI's thread.</summary>
internal sealed class MacMidiInput : IMidiInput
{
    private InputDevice? _device;

    public MacMidiInput(InputDevice device)
    {
        _device = device;
        Name = device.Name;
        device.EventReceived += OnEvent;
        device.ErrorOccurred += OnError;
        try
        {
            device.StartEventsListening();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string Name { get; }

    public event Action<MidiMessage>? MessageReceived;
    public event Action<string>? Error;

    private void OnEvent(object? sender, MidiEventReceivedEventArgs e)
    {
        if (MacMidiPorts.ToMessage(e.Event) is { } msg) MessageReceived?.Invoke(msg);
    }

    private void OnError(object? sender, ErrorOccurredEventArgs e) => Error?.Invoke($"MIDI input error: {e.Exception.Message}");

    public void Dispose()
    {
        var d = Interlocked.Exchange(ref _device, null);
        if (d is null) return;
        d.EventReceived -= OnEvent;
        d.ErrorOccurred -= OnError;
        try { d.StopEventsListening(); } catch { /* device may be gone */ }
        try { d.Dispose(); } catch { }
    }
}

/// <summary>A CoreMIDI output.</summary>
internal sealed class MacMidiOutput : IMidiOutput
{
    private readonly object _lock = new();
    private OutputDevice? _device;

    public MacMidiOutput(OutputDevice device)
    {
        _device = device;
        Name = device.Name;
    }

    public string Name { get; }

    public void Send(MidiMessage message)
    {
        if (MacMidiPorts.ToEvent(message) is not { } e) return;
        lock (_lock) _device?.SendEvent(e);
    }

    public void SendSysEx(byte[] bytes)
    {
        if (bytes.Length == 0) return;
        var e = MacMidiPorts.SysExEvent(bytes);
        lock (_lock) _device?.SendEvent(e);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            try { _device?.Dispose(); } catch { }
            _device = null;
        }
    }
}
