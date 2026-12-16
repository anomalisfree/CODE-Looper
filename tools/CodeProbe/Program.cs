// CodeProbe — diagnostics for the Marshall CODE USB connection.
//   CodeProbe devices            list MIDI and audio devices
//   CodeProbe status             read the amp's live settings (read-only)
//   CodeProbe presets            read the names of all 100 presets (read-only)
//   CodeProbe monitor [sec]      print every MIDI message the amp sends (press footswitch / turn knobs)
//   CodeProbe input [sec]        measure the USB audio input level from the amp
using System.Diagnostics;
using CodeLooper.Audio;
using CodeLooper.Marshall;
using CodeLooper.Midi;

Console.OutputEncoding = System.Text.Encoding.UTF8;
string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "status";
int seconds = args.Length > 1 && int.TryParse(args[1], out var s) ? s : 10;

switch (cmd)
{
    case "devices": Devices(); break;
    case "status": await Status(); break;
    case "presets": await Presets(); break;
    case "monitor": Monitor(seconds); break;
    case "input": Input(seconds); break;
    case "raw": Raw(args.Skip(1).ToArray()); break;
    case "duplex": Duplex(seconds, args.Contains("exclusive"), args.Contains("ms3") ? 3 : args.Contains("ms5") ? 5 : args.Contains("ms10") ? 10 : 20); break;
    default: Console.WriteLine("Commands: devices | status | presets | monitor [sec] | input [sec]"); break;
}

static void Devices()
{
    Console.WriteLine("MIDI inputs:");
    foreach (var (n, i) in MidiDevices.Inputs().Select((n, i) => (n, i))) Console.WriteLine($"  [{i}] {n}");
    Console.WriteLine("MIDI outputs:");
    foreach (var (n, i) in MidiDevices.Outputs().Select((n, i) => (n, i))) Console.WriteLine($"  [{i}] {n}");
    Console.WriteLine("Audio capture (WASAPI):");
    foreach (var d in AudioDevices.Capture()) Console.WriteLine($"  {d}");
    Console.WriteLine("Audio render (WASAPI):");
    foreach (var d in AudioDevices.Render()) Console.WriteLine($"  {d}");

}

static CodeAmp? Open()
{
    var amp = new CodeAmp(new WindowsMidiPorts());
    amp.Log += m => Console.WriteLine("[log] " + m);
    return amp.TryConnect() ? amp : null;
}

static void PrintPreset(CodePreset p)
{
    Console.WriteLine($"  Name     : '{p.Name}'");
    Console.WriteLine($"  Amp      : {(p.IsEnabled(FxBlock.Amp) ? "on " : "off")} {p.TypeName(FxBlock.Amp)}  gain {p.Gain} bass {p.Bass} mid {p.Middle} treble {p.Treble} vol {p.Volume} gate {p.GateThreshold}");
    foreach (var b in new[] { FxBlock.Pedal, FxBlock.Modulation, FxBlock.Delay, FxBlock.Reverb, FxBlock.PowerAmp, FxBlock.Cabinet })
    {
        string extra = b == FxBlock.Delay ? $" time {p.DelayTimeMs} ms" : string.Empty;
        Console.WriteLine($"  {CodeCatalog.BlockName(b),-9}: {(p.IsEnabled(b) ? "on " : "off")} {p.TypeName(b)}{extra}  P:{p.Param(b, 1)},{p.Param(b, 2)},{p.Param(b, 3)},{p.Param(b, 4)}");
    }
    Console.WriteLine($"  Presence {p.Presence}  Resonance {p.Resonance}");
    Console.WriteLine($"  Raw      : {MidiMessage.Hex(p.ToArray())}");
}

static async Task Status()
{
    using var amp = Open();
    if (amp is null) return;
    amp.MessageReceived += (m, echo) => Console.WriteLine($"  <- {m.Kind} {(m.SysEx is null ? m.ToString() : MidiMessage.Hex(m.SysEx))}");
    var cur = await amp.RequestCurrentSettingsAsync(1500);
    if (cur is null) { Console.WriteLine("No reply to 'recall current settings'."); return; }
    Console.WriteLine("Current settings:");
    PrintPreset(cur);
}

static async Task Presets()
{
    using var amp = Open();
    if (amp is null) return;
    var sw = Stopwatch.StartNew();
    int ok = await amp.ReadAllPresetsAsync();
    Console.WriteLine($"Read {ok}/100 presets in {sw.ElapsedMilliseconds} ms");
    for (int i = 0; i < 100; i++) Console.WriteLine($"  {i + 1,3}: {amp.PresetNames[i] ?? "<no reply>"}");
}

static void Monitor(int seconds)
{
    using var amp = Open();
    if (amp is null) return;
    var sw = Stopwatch.StartNew();
    amp.MessageReceived += (m, echo) => Console.WriteLine($"{sw.ElapsedMilliseconds,7} ms  {m}{(echo ? "  (echo)" : "")}");
    Console.WriteLine($"Listening {seconds} s — press footswitch buttons, turn knobs, change presets...");
    Thread.Sleep(seconds * 1000);
}

// Sends read-only SysEx requests given as hex strings ("F0 00 21 ... F7") and prints replies.
static void Raw(string[] messages)
{
    using var amp = Open();
    if (amp is null) return;
    var (_, outIdx) = amp.FindDevice();
    amp.Disconnect();
    var (inIdx, _) = amp.FindDevice();
    using var input = new MidiInputPort(inIdx);
    using var output = new MidiOutputPort(outIdx);
    var sw = Stopwatch.StartNew();
    input.MessageReceived += m => Console.WriteLine($"  {sw.ElapsedMilliseconds,6} ms <- {(m.SysEx is null ? m.ToString() : $"[{m.SysEx.Length}] " + MidiMessage.Hex(m.SysEx))}");
    foreach (var hex in messages)
    {
        var bytes = hex.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(h => Convert.ToByte(h, 16)).ToArray();
        if (bytes.Length < 2 || bytes[0] != 0xF0 || bytes[^1] != 0xF7 || (bytes.Length > 8 && bytes[8] == 0x02))
        {
            Console.WriteLine($"skip (not a read request): {hex}");
            continue;
        }
        Console.WriteLine($"  {sw.ElapsedMilliseconds,6} ms -> {hex}");
        output.SendSysEx(bytes);
        Thread.Sleep(1200);
    }
}

// Runs the full duplex engine with the output muted (MasterGain = 0) and prints the measured latencies.
static void Duplex(int seconds, bool exclusive, int bufferMs)
{
    using var dev = new WasapiDuplex(new AudioOptions { Exclusive = exclusive, BufferMs = bufferMs });
    using var engine = new CodeLooper.Looper.LooperEngine(dev.SampleRate) { MasterGain = 0f };
    dev.Error += e => Console.WriteLine("[error] " + e);
    Console.WriteLine($"Capture: {dev.CaptureName}  Render: {dev.RenderName}  {(exclusive ? "EXCLUSIVE" : "shared")} {bufferMs} ms");
    dev.Start(engine);
    for (int t = 0; t < seconds; t++)
    {
        Thread.Sleep(1000);
        var s = dev.Stats;
        Console.WriteLine($"  {t + 1,2}s in {s.InputLatencyMs,6:F2} ms  out {s.OutputLatencyMs,6:F2} ms  engine in/out {engine.InputLatencyFrames}/{engine.OutputLatencyFrames} fr  buf {s.BufferFrames}  cpu {s.CpuLoad * 100,5:F2}%  under {s.Underruns} over {s.Overruns} drops {s.Drops}  now {engine.Now}");
        Console.WriteLine($"      formats: {s.CaptureFormat} -> {s.RenderFormat}");
    }
    dev.Stop();
}

static void Input(int seconds)
{
    var dev = AudioDevices.Capture().FirstOrDefault(d => d.Name.Contains("CODE", StringComparison.OrdinalIgnoreCase));
    if (dev is null) { Console.WriteLine("CODE capture device not found."); return; }
    Console.WriteLine($"Capturing from {dev} for {seconds} s ...");
    using var cap = new NAudio.CoreAudioApi.WasapiCapture(AudioDevices.GetMMDevice(dev.Id), true, 10);
    Console.WriteLine($"Format: {cap.WaveFormat}");
    double sumSq = 0; long n = 0; float peak = 0;
    var conv = new InputConverter(cap.WaveFormat, -1);
    var buf = new float[48000];
    cap.DataAvailable += (_, e) =>
    {
        int frames = conv.Convert(e.Buffer.AsSpan(0, e.BytesRecorded), buf);
        for (int i = 0; i < frames; i++) { float v = buf[i]; sumSq += v * v; n++; peak = Math.Max(peak, Math.Abs(v)); }
    };
    cap.StartRecording();
    for (int t = 0; t < seconds; t++)
    {
        Thread.Sleep(1000);
        double rms = n > 0 ? Math.Sqrt(sumSq / n) : 0;
        Console.WriteLine($"  {t + 1,2}s  RMS {20 * Math.Log10(rms + 1e-9),6:F1} dBFS  peak {20 * Math.Log10(peak + 1e-9),6:F1} dBFS  frames {n}");
        sumSq = 0; n = 0; peak = 0;
    }
    cap.StopRecording();
}
