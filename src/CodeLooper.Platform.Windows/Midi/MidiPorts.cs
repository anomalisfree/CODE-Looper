using NAudio.Midi;

namespace CodeLooper.Midi;

public static class MidiDevices
{
    public static IReadOnlyList<string> Inputs()
    {
        var list = new List<string>();
        for (int i = 0; i < MidiIn.NumberOfDevices; i++)
            list.Add(MidiIn.DeviceInfo(i).ProductName);
        return list;
    }

    public static IReadOnlyList<string> Outputs()
    {
        var list = new List<string>();
        for (int i = 0; i < MidiOut.NumberOfDevices; i++)
            list.Add(MidiOut.DeviceInfo(i).ProductName);
        return list;
    }

    /// <summary>Finds a device index whose name equals, or else contains, <paramref name="name"/>.</summary>
    public static int Find(IReadOnlyList<string> names, string name) => MidiNames.Find(names, name);
}

/// <summary>The WinMM MIDI ports, for <see cref="Marshall.CodeAmp"/>.</summary>
public sealed class WindowsMidiPorts : IMidiPorts
{
    public IReadOnlyList<string> Inputs() => MidiDevices.Inputs();
    public IReadOnlyList<string> Outputs() => MidiDevices.Outputs();
    public IMidiInput OpenInput(int index) => new MidiInputPort(index);
    public IMidiOutput OpenOutput(int index) => new MidiOutputPort(index);
}

/// <summary>Thin wrapper over a WinMM MIDI input with SysEx support. Events fire on a driver thread.</summary>
public sealed class MidiInputPort : IMidiInput
{
    private MidiIn? _in;

    public MidiInputPort(int deviceIndex)
    {
        Name = MidiIn.DeviceInfo(deviceIndex).ProductName;
        _in = new MidiIn(deviceIndex);
        _in.MessageReceived += OnMessage;
        _in.SysexMessageReceived += OnSysex;
        _in.ErrorReceived += OnError;
        _in.CreateSysexBuffers(4096, 16);
        _in.Start();
    }

    public string Name { get; }

    public event Action<MidiMessage>? MessageReceived;
    public event Action<string>? Error;

    private void OnMessage(object? sender, MidiInMessageEventArgs e)
    {
        var msg = MidiMessage.FromShort(e.RawMessage);
        if (msg.Kind == MidiKind.System && (msg.Data1 == 0xFE || msg.Data1 == 0xF8)) return; // active sensing / clock
        MessageReceived?.Invoke(msg);
    }

    private void OnSysex(object? sender, MidiInSysexMessageEventArgs e)
    {
        if (e.SysexBytes is null || e.SysexBytes.Length == 0) return;
        MessageReceived?.Invoke(new MidiMessage(MidiKind.SysEx, 0, 0, 0, e.SysexBytes));
    }

    private void OnError(object? sender, MidiInMessageEventArgs e) => Error?.Invoke($"MIDI input error 0x{e.RawMessage:X}");

    public void Dispose()
    {
        var m = Interlocked.Exchange(ref _in, null);
        if (m is null) return;
        // Detach handlers first: NAudio re-queues SysEx buffers only while a handler is attached,
        // and re-queueing during midiInReset can dead-lock the WinMM driver.
        m.MessageReceived -= OnMessage;
        m.SysexMessageReceived -= OnSysex;
        m.ErrorReceived -= OnError;
        try { m.Stop(); } catch { /* device may be gone */ }
        try { m.Dispose(); } catch { }
    }
}

public sealed class MidiOutputPort : IMidiOutput
{
    private readonly object _lock = new();
    private MidiOut? _out;

    public MidiOutputPort(int deviceIndex)
    {
        Name = MidiOut.DeviceInfo(deviceIndex).ProductName;
        _out = new MidiOut(deviceIndex);
    }

    public string Name { get; }

    public void Send(MidiMessage message)
    {
        lock (_lock)
        {
            if (_out is null) return;
            if (message.Kind == MidiKind.SysEx)
            {
                if (message.SysEx is { Length: > 0 } bytes) _out.SendBuffer(bytes);
            }
            else
            {
                _out.Send(message.ToShort());
            }
        }
    }

    public void SendSysEx(byte[] bytes)
    {
        lock (_lock) _out?.SendBuffer(bytes);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            try { _out?.Dispose(); } catch { }
            _out = null;
        }
    }
}
