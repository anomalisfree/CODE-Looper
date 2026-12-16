using System.Collections.Concurrent;
using System.Diagnostics;
using CodeLooper.Localization;
using CodeLooper.Midi;

namespace CodeLooper.Marshall;

/// <summary>
/// Live connection to a Marshall CODE amp over its USB MIDI port.
/// Tracks the amp state (selected preset + live settings) from everything sent and received.
/// All events are raised on MIDI driver / thread-pool threads; marshal to the UI yourself.
/// </summary>
public sealed class CodeAmp : IDisposable
{
    public const string DefaultDeviceName = "CODE";

    private readonly object _stateLock = new();
    private readonly SemaphoreSlim _requestGate = new(1, 1);
    private readonly ConcurrentDictionary<(bool current, int preset), TaskCompletionSource<CodeSysExReply>> _pending = new();
    private readonly ConcurrentQueue<(MidiMessage msg, long ticks)> _sentRecently = new();
    private readonly IMidiPorts _ports;
    private IMidiInput? _in;
    private IMidiOutput? _out;
    private CodePreset? _current;
    private int _program = -1;
    private int _channel = 1;

    /// <param name="ports">The system's MIDI ports (WinMM on Windows, CoreMIDI on macOS).</param>
    public CodeAmp(IMidiPorts ports) => _ports = ports;

    public bool IsConnected => _in is not null && _out is not null;
    public string? InputName => _in?.Name;
    public string? OutputName => _out?.Name;

    /// <summary>MIDI channel used for PC/CC sent to the amp (CODE listens on 1..16).</summary>
    public int Channel { get => _channel; set => _channel = Math.Clamp(value, 1, 16); }

    /// <summary>Currently selected preset (0..99) or -1 when unknown.</summary>
    public int CurrentProgram { get { lock (_stateLock) return _program; } }

    /// <summary>Preset that was active before the last Program Change received from the amp.</summary>
    public int PreviousProgram { get; private set; } = -1;

    /// <summary>Copy of the live settings, or null until the amp answered a recall.</summary>
    public CodePreset? Current { get { lock (_stateLock) return _current?.Clone(); } }

    public string?[] PresetNames { get; } = new string?[CodeCatalog.PresetCount];

    /// <summary>The stored presets as last read from the amp (null: not read yet).</summary>
    public CodePreset?[] Presets { get; } = new CodePreset?[CodeCatalog.PresetCount];

    /// <summary>Every message received from the amp. <c>isEcho</c> is true when it repeats something we just sent.</summary>
    public event Action<MidiMessage, bool>? MessageReceived;
    public event Action<MidiMessage>? MessageSent;
    public event Action<int>? ProgramChanged;
    public event Action<CodePreset>? CurrentSettingsChanged;
    public event Action<int, CodePreset>? PresetReceived;
    public event Action<int>? TunerNote;
    public event Action<string>? Log;
    public event Action? ConnectionChanged;

    public (int input, int output) FindDevice(string name = DefaultDeviceName)
        => (MidiNames.Find(_ports.Inputs(), name), MidiNames.Find(_ports.Outputs(), name));

    public bool TryConnect(string deviceName = DefaultDeviceName)
    {
        var (i, o) = FindDevice(deviceName);
        if (i < 0 || o < 0)
        {
            Log?.Invoke(L.F("amp.notFound", deviceName, i, o));
            return false;
        }
        return Connect(i, o);
    }

    public bool Connect(int inputIndex, int outputIndex)
    {
        Disconnect();
        try
        {
            _out = _ports.OpenOutput(outputIndex);
            _in = _ports.OpenInput(inputIndex);
            _in.MessageReceived += OnMessage;
            _in.Error += e => Log?.Invoke(e);
            Log?.Invoke(L.F("amp.connected", _in.Name, _out.Name));
            ConnectionChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            Log?.Invoke(L.F("amp.openFailed", ex.Message));
            Disconnect();
            return false;
        }
    }

    public void Disconnect()
    {
        bool was = IsConnected;
        var i = Interlocked.Exchange(ref _in, null);
        var o = Interlocked.Exchange(ref _out, null);
        if (i is not null) { i.MessageReceived -= OnMessage; i.Dispose(); }
        o?.Dispose();
        foreach (var kv in _pending)
            kv.Value.TrySetCanceled();
        _pending.Clear();
        if (was) ConnectionChanged?.Invoke();
    }

    // ---------------------------------------------------------------- commands

    public void SelectPreset(int preset)
    {
        preset = Math.Clamp(preset, 0, CodeCatalog.PresetCount - 1);
        Send(MidiMessage.ProgramChange(_channel, preset));
        lock (_stateLock) _program = preset;
        ProgramChanged?.Invoke(preset);
        _ = RefreshAfterPresetChangeAsync();
    }

    public void SendControlChange(int cc, int value)
    {
        Send(MidiMessage.ControlChange(_channel, cc, value));
        CodePreset? snapshot = null;
        lock (_stateLock)
        {
            if (_current is not null && _current.ApplyControlChange(cc, value))
                snapshot = _current.Clone();
        }
        if (snapshot is not null) CurrentSettingsChanged?.Invoke(snapshot);
    }

    public void SetFxEnabled(FxBlock block, bool on) => SendControlChange(CodeCC.OnOffCc(block), on ? 1 : 0);

    public void SetFxType(FxBlock block, int type) => SendControlChange(CodeCC.TypeCc(block), type);

    public void SetDelayTimeMs(int ms)
    {
        ms = Math.Clamp(ms, 0, CodeCC.MaxDelayMs);
        Send(MidiMessage.ControlChange(_channel, CodeCC.DelayTimeMsb, ms >> 7));
        Send(MidiMessage.ControlChange(_channel, CodeCC.DelayTimeLsb, ms & 0x7F));
        CodePreset? snapshot = null;
        lock (_stateLock)
        {
            if (_current is not null) { _current.DelayTimeMs = ms; snapshot = _current.Clone(); }
        }
        if (snapshot is not null) CurrentSettingsChanged?.Invoke(snapshot);
    }


    /// <summary>
    /// Makes the amp sound like <paramref name="preset"/> without storing anything: every setting is sent as a
    /// Control Change (types first, then the controls, then the on/off switches). The name is not sent.
    /// </summary>
    public void SendPresetLive(CodePreset preset)
    {
        var p = preset;
        var cc = new List<(int cc, int value)>();
        foreach (FxBlock b in Enum.GetValues<FxBlock>()) cc.Add((CodeCC.TypeCc(b), p.TypeOf(b)));
        cc.Add((CodeCC.Gain, p.Gain));
        cc.Add((CodeCC.Bass, p.Bass));
        cc.Add((CodeCC.Middle, p.Middle));
        cc.Add((CodeCC.Treble, p.Treble));
        cc.Add((CodeCC.Volume, p.Volume));
        cc.Add((CodeCC.Presence, p.Presence));
        cc.Add((CodeCC.Resonance, p.Resonance));
        cc.Add((CodeCC.GateThreshold, p.GateThreshold));
        foreach (var b in new[] { FxBlock.Pedal, FxBlock.Modulation, FxBlock.Delay, FxBlock.Reverb })
            for (int n = 1; n <= 4; n++)
            {
                int c = CodeParams.ParamCc(b, n);
                if (c >= 0) cc.Add((c, p.Param(b, n)));
            }
        cc.Add((CodeCC.DelayTimeMsb, p.DelayTimeMs >> 7));
        cc.Add((CodeCC.DelayTimeLsb, p.DelayTimeMs & 0x7F));
        foreach (FxBlock b in Enum.GetValues<FxBlock>()) cc.Add((CodeCC.OnOffCc(b), p.IsEnabled(b) ? 1 : 0));

        foreach (var (c, v) in cc) Send(MidiMessage.ControlChange(_channel, c, v));
        CodePreset snapshot;
        lock (_stateLock)
        {
            var name = _current?.Name;
            _current = p.Clone();
            if (name is not null) _current.Name = name; // the amp keeps the stored name
            snapshot = _current.Clone();
        }
        CurrentSettingsChanged?.Invoke(snapshot);
    }

    /// <summary>
    /// Stores <paramref name="preset"/> into slot <paramref name="slot"/> (0..99), replacing what it held, and
    /// switches the amp to it. Then reads the slot back and compares. The caller backs the slot up first.
    /// </summary>
    public async Task<StoreResult> StorePresetAsync(int slot, CodePreset preset, CancellationToken ct = default)
    {
        if (!IsConnected) return new StoreResult(StoreOutcome.NotConnected, null, []);
        var data = preset.ForStore();
        byte[] msg = CodeSysEx.StorePreset(slot, data);
        await _requestGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            SendSysEx(msg);
        }
        finally
        {
            _requestGate.Release();
        }
        Log?.Invoke(L.F("amp.stored", data.Name, slot + 1));
        await Task.Delay(120, ct).ConfigureAwait(false);
        SelectPreset(slot);                    // the editors commit a store with a Program Change to the slot
        await Task.Delay(300, ct).ConfigureAwait(false);

        var back = await RequestPresetAsync(slot, 1500, ct).ConfigureAwait(false)
                   ?? await RequestPresetAsync(slot, 2000, ct).ConfigureAwait(false);
        if (back is null) return new StoreResult(StoreOutcome.NoReply, null, []);
        return back.SameSettings(data)
            ? new StoreResult(StoreOutcome.Verified, back, [])
            : new StoreResult(StoreOutcome.Mismatch, back, back.Differences(data));
    }

    public Task<CodePreset?> RequestCurrentSettingsAsync(int timeoutMs = 1000, CancellationToken ct = default)
        => RequestAsync(true, 0, CodeSysEx.RecallCurrentSettings(), timeoutMs, ct);

    public Task<CodePreset?> RequestPresetAsync(int preset, int timeoutMs = 1000, CancellationToken ct = default)
        => RequestAsync(false, preset, CodeSysEx.RecallPreset(preset), timeoutMs, ct);

    /// <summary>Reads all 100 stored presets (read-only), filling <see cref="PresetNames"/>.</summary>
    public async Task<int> ReadAllPresetsAsync(IProgress<int>? progress = null, CancellationToken ct = default)
    {
        int ok = 0;
        for (int p = 0; p < CodeCatalog.PresetCount; p++)
        {
            ct.ThrowIfCancellationRequested();
            var preset = await RequestPresetAsync(p, 700, ct).ConfigureAwait(false);
            if (preset is null)
                preset = await RequestPresetAsync(p, 1200, ct).ConfigureAwait(false); // one retry
            if (preset is not null) ok++;
            progress?.Report(p + 1);
        }
        return ok;
    }

    private async Task<CodePreset?> RequestAsync(bool current, int preset, byte[] request, int timeoutMs, CancellationToken ct)
    {
        if (!IsConnected) return null;
        await _requestGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var key = (current, current ? 0 : preset);
            var tcs = new TaskCompletionSource<CodeSysExReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[key] = tcs;
            SendSysEx(request);
            var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs, ct)).ConfigureAwait(false);
            _pending.TryRemove(key, out _);
            if (done != tcs.Task || !tcs.Task.IsCompletedSuccessfully) return null;
            return tcs.Task.Result.Preset.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _requestGate.Release();
        }
    }

    private async Task RefreshAfterPresetChangeAsync()
    {
        await Task.Delay(80).ConfigureAwait(false);
        await RequestCurrentSettingsAsync(800).ConfigureAwait(false);
    }

    // ---------------------------------------------------------------- I/O

    private void Send(MidiMessage msg)
    {
        var o = _out;
        if (o is null) return;
        try
        {
            o.Send(msg);
            RememberSent(msg);
            MessageSent?.Invoke(msg);
        }
        catch (Exception ex)
        {
            Log?.Invoke(L.F("amp.midiSendFailed", ex.Message));
        }
    }

    private void SendSysEx(byte[] bytes)
    {
        var o = _out;
        if (o is null) return;
        try
        {
            o.SendSysEx(bytes);
            MessageSent?.Invoke(new MidiMessage(MidiKind.SysEx, 0, 0, 0, bytes));
        }
        catch (Exception ex)
        {
            Log?.Invoke(L.F("amp.sysexSendFailed", ex.Message));
        }
    }

    private void RememberSent(MidiMessage msg)
    {
        long now = Stopwatch.GetTimestamp();
        _sentRecently.Enqueue((msg, now));
        while (_sentRecently.Count > 64 && _sentRecently.TryDequeue(out _)) { }
    }

    private bool IsEcho(MidiMessage msg)
    {
        long limit = Stopwatch.GetTimestamp() - Stopwatch.Frequency / 3; // 333 ms
        foreach (var (m, t) in _sentRecently)
            if (t >= limit && m.Kind == msg.Kind && m.Data1 == msg.Data1 && (m.Kind == MidiKind.ProgramChange || m.Data2 == msg.Data2))
                return true;
        return false;
    }

    private void OnMessage(MidiMessage msg)
    {
        bool echo = (msg.Kind is MidiKind.ControlChange or MidiKind.ProgramChange) && IsEcho(msg);
        try
        {
            switch (msg.Kind)
            {
                case MidiKind.ProgramChange:
                    lock (_stateLock)
                    {
                        if (!echo) PreviousProgram = _program;
                        _program = msg.Data1;
                    }
                    ProgramChanged?.Invoke(msg.Data1);
                    _ = RefreshAfterPresetChangeAsync();
                    break;

                case MidiKind.ControlChange:
                    CodePreset? snapshot = null;
                    lock (_stateLock)
                    {
                        if (_current is not null && _current.ApplyControlChange(msg.Data1, msg.Data2))
                            snapshot = _current.Clone();
                    }
                    if (snapshot is not null) CurrentSettingsChanged?.Invoke(snapshot);
                    break;

                case MidiKind.NoteOn:
                    TunerNote?.Invoke(msg.Data1);
                    break;

                case MidiKind.SysEx when msg.SysEx is not null:
                    if (CodeSysEx.TryParseData(msg.SysEx, out var reply))
                    {
                        if (reply.IsCurrentSettings)
                        {
                            bool programChanged = false;
                            lock (_stateLock)
                            {
                                _current = reply.Preset.Clone();
                                if (reply.PresetNumber is >= 0 and < CodeCatalog.PresetCount && reply.PresetNumber != _program)
                                {
                                    _program = reply.PresetNumber;
                                    programChanged = true;
                                }
                            }
                            if (programChanged) ProgramChanged?.Invoke(reply.PresetNumber);
                            CurrentSettingsChanged?.Invoke(reply.Preset.Clone());
                        }
                        else if (reply.PresetNumber is >= 0 and < CodeCatalog.PresetCount)
                        {
                            PresetNames[reply.PresetNumber] = reply.Preset.Name;
                            Presets[reply.PresetNumber] = reply.Preset.Clone();
                            PresetReceived?.Invoke(reply.PresetNumber, reply.Preset.Clone());
                        }
                        var key = (reply.IsCurrentSettings, reply.IsCurrentSettings ? 0 : reply.PresetNumber);
                        if (_pending.TryRemove(key, out var tcs)) tcs.TrySetResult(reply);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            Log?.Invoke(L.F("log.midiError", ex.Message));
        }
        MessageReceived?.Invoke(msg, echo);
    }

    public void Dispose() => Disconnect();
}

public enum StoreOutcome { Verified, Mismatch, NoReply, NotConnected }

/// <summary>What a store did: the slot as read back, and which controls differ from what was sent.</summary>
public sealed record StoreResult(StoreOutcome Outcome, CodePreset? ReadBack, IReadOnlyList<string> Differences);
