using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Marshall;
using CodeLooper.Midi;

namespace CodeLooper.Desktop.Tests;

/// <summary>
/// A CODE amp in memory, on a MIDI port named "CODE": it answers the recalls of a stored preset (<c>72 01 nn</c>) and
/// of the live settings (<c>73 01</c>) as the real amp does, follows Program and Control Changes, and keeps every
/// store (<c>72 02 nn</c> + 64 bytes) it gets, so a test sees exactly what would have been written. Answers come at
/// once, on the sender's thread (the real amp answers on a MIDI thread a few milliseconds later).
/// </summary>
internal sealed class FakeCode : IMidiPorts
{
    private readonly object _lock = new();
    private Input? _input;

    public FakeCode()
    {
        var demo = DemoData.Presets();
        for (int i = 0; i < Slots.Length; i++)
        {
            var p = demo[i % demo.Count].Clone();
            p.Name = $"Slot {i + 1:00}";
            Slots[i] = p;
        }
        Current = Slots[0].Clone();
    }

    /// <summary>The 100 stored presets.</summary>
    public CodePreset[] Slots { get; } = new CodePreset[CodeCatalog.PresetCount];

    /// <summary>The live settings (what the amp sounds like now).</summary>
    public CodePreset Current { get; private set; }

    public int Program { get; private set; }

    /// <summary>Program and Control Changes the looper sent, in order.</summary>
    public List<MidiMessage> Sent { get; } = [];

    /// <summary>Every SysEx message the looper sent, in order.</summary>
    public List<byte[]> SysEx { get; } = [];

    /// <summary>Every store the amp got: the slot and what was written into it.</summary>
    public List<(int Slot, CodePreset Preset)> Stores { get; } = [];

    /// <summary>The slots the amp does not answer for (a lost reply).</summary>
    public HashSet<int> Mute { get; } = [];

    /// <summary>Changes what a store keeps, to make the read-back differ (null: kept as sent).</summary>
    public Action<CodePreset>? SpoilStores { get; set; }

    public IReadOnlyList<string> Inputs() => ["CODE"];
    public IReadOnlyList<string> Outputs() => ["CODE"];
    public IMidiInput OpenInput(int index) => _input = new Input();
    public IMidiOutput OpenOutput(int index) => new Output(this);

    /// <summary>The recalls sent so far: 0x01 after the location byte.</summary>
    public int Recalls => SysExCopy().Count(m => m[8] == CodeSysEx.CmdRecall);

    public List<byte[]> SysExCopy()
    {
        lock (_lock) return [.. SysEx];
    }

    public List<MidiMessage> SentCopy()
    {
        lock (_lock) return [.. Sent];
    }

    /// <summary>A knob turned on the amp itself: it changes its sound and says so over MIDI.</summary>
    public void TurnOnAmp(int cc, int value)
    {
        lock (_lock) Current.ApplyControlChange(cc, value);
        _input?.Raise(MidiMessage.ControlChange(1, cc, value));
    }

    private void OnSend(MidiMessage m)
    {
        lock (_lock)
        {
            Sent.Add(m);
            if (m.Kind == MidiKind.ProgramChange && m.Data1 is >= 0 and < CodeCatalog.PresetCount)
            {
                Program = m.Data1;
                Current = Slots[m.Data1].Clone();
            }
            else if (m.Kind == MidiKind.ControlChange)
            {
                Current.ApplyControlChange(m.Data1, m.Data2);
            }
        }
    }

    private void OnSysEx(byte[] bytes)
    {
        byte[]? reply = null;
        lock (_lock)
        {
            SysEx.Add(bytes);
            byte location = bytes[7], command = bytes[8];
            int slot = bytes[9];
            if (location == CodeSysEx.LocationPreset && command == CodeSysEx.CmdRecall && !Mute.Contains(slot))
                reply = Reply(CodeSysEx.LocationPreset, slot, Slots[slot]);
            else if (location == CodeSysEx.LocationCurrent && command == CodeSysEx.CmdRecall)
                reply = Reply(CodeSysEx.LocationCurrent, Program, Current);
            else if (location == CodeSysEx.LocationPreset && command == CodeSysEx.CmdSet)
            {
                var stored = new CodePreset(bytes.AsSpan(10, bytes.Length - 11));
                SpoilStores?.Invoke(stored);
                Stores.Add((slot, stored.Clone()));
                Slots[slot] = stored;
            }
        }
        if (reply is not null) _input?.Raise(new MidiMessage(MidiKind.SysEx, 0, 0, 0, reply));
    }

    /// <summary>A data reply (<c>.. 03 nn</c> + 64 bytes): the store layout with the data command.</summary>
    private static byte[] Reply(byte location, int number, CodePreset preset)
    {
        var m = CodeSysEx.StorePreset(number, preset.ForStore());
        m[7] = location;
        m[8] = CodeSysEx.CmdData;
        return m;
    }

    private sealed class Input : IMidiInput
    {
        public string Name => "CODE";
        public event Action<MidiMessage>? MessageReceived;
        public event Action<string>? Error { add { } remove { } }
        public void Raise(MidiMessage m) => MessageReceived?.Invoke(m);
        public void Dispose() { }
    }

    private sealed class Output(FakeCode amp) : IMidiOutput
    {
        public string Name => "CODE";
        public void Send(MidiMessage message) => amp.OnSend(message);
        public void SendSysEx(byte[] bytes) => amp.OnSysEx(bytes);
        public void Dispose() { }
    }
}
