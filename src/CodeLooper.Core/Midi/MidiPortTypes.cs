namespace CodeLooper.Midi;

/// <summary>
/// The MIDI ports of one system, by index in the lists it returns.
/// Windows: <c>WindowsMidiPorts</c> (WinMM); macOS: <c>MacMidiPorts</c> (CoreMIDI).
/// </summary>
public interface IMidiPorts
{
    IReadOnlyList<string> Inputs();
    IReadOnlyList<string> Outputs();
    IMidiInput OpenInput(int index);
    IMidiOutput OpenOutput(int index);
}

/// <summary>An open MIDI input. Events fire on a driver thread; active sensing and clock are left out.</summary>
public interface IMidiInput : IDisposable
{
    string Name { get; }
    event Action<MidiMessage>? MessageReceived;
    event Action<string>? Error;
}

/// <summary>An open MIDI output; safe to call from any thread.</summary>
public interface IMidiOutput : IDisposable
{
    string Name { get; }
    void Send(MidiMessage message);

    /// <summary>Sends a complete SysEx message, F0 to F7.</summary>
    void SendSysEx(byte[] bytes);
}

public static class MidiNames
{
    /// <summary>Finds a device index whose name equals, or else contains, <paramref name="name"/>.</summary>
    public static int Find(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
            if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
        for (int i = 0; i < names.Count; i++)
            if (names[i].Contains(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
