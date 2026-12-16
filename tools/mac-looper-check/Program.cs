// A silent check of CODE Looper on a Mac with the CODE: the Mac back end (CoreAudio through PortAudio, CoreMIDI
// through DryWetMIDI) driving the real LooperEngine and CodeAmp. The looper's output is muted (master gain 0, as in
// the app's snapshot runs), so the amp plays nothing; the amp is only read (live settings, the preset names), as
// the looper does on connect. Track 1 records a 4-second loop from the amp's input, which then plays muted.
//   CodeLooperMacLooperCheck [seconds, 12 by default] [--buffer-ms 20]
using System.Runtime.InteropServices;
using CodeLooper.Audio;
using CodeLooper.Looper;
using CodeLooper.Mac.Audio;
using CodeLooper.Mac.Midi;
using CodeLooper.Marshall;
using CodeLooper.Midi;

Console.OutputEncoding = System.Text.Encoding.UTF8;
int seconds = 12, bufferMs = 20;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--buffer-ms" && i + 1 < args.Length) bufferMs = int.Parse(args[++i]);
    else if (int.TryParse(args[i], out int s)) seconds = Math.Max(9, s);
}
var problems = new List<string>();

Console.WriteLine("---------- CODE Looper: беззвучная проверка лупера на Маке ----------");
Console.WriteLine($"Система: {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}");

Console.WriteLine();
Console.WriteLine("Звуковые устройства (запись / воспроизведение):");
foreach (var d in MacAudioDevices.Capture()) Console.WriteLine($"  запись:         {d}");
foreach (var d in MacAudioDevices.Render()) Console.WriteLine($"  воспроизведение: {d}");

// ------------------------------------------------------------------ the amp over MIDI (reads only)

Console.WriteLine();
Console.WriteLine("---------- MIDI: CodeAmp через CoreMIDI ----------");
using var amp = new CodeAmp(new MacMidiPorts());
amp.Log += m => Console.WriteLine("  " + m);
amp.MessageReceived += (m, echo) =>
{
    if (m.Kind != MidiKind.SysEx && !echo) Console.WriteLine($"  от комбика: {m}");
};
if (amp.TryConnect())
{
    var current = await amp.RequestCurrentSettingsAsync(1000);
    if (current is null) problems.Add("комбик не ответил на запрос текущих настроек");
    else Console.WriteLine($"  текущий пресет: {amp.CurrentProgram + 1:00} «{current.Name}»");
    int names = await amp.ReadAllPresetsAsync();
    Console.WriteLine($"  прочитано пресетов: {names} из {CodeCatalog.PresetCount}");
    if (names < CodeCatalog.PresetCount) problems.Add($"прочитано только {names} пресетов из {CodeCatalog.PresetCount}");
}
else
{
    problems.Add("CODE не найден среди MIDI-портов");
}

// ------------------------------------------------------------------ the looper through CoreAudio, muted

Console.WriteLine();
Console.WriteLine("---------- Звук: LooperEngine через PortAudio (выход лупера заглушён) ----------");
using var audio = new PortAudioDuplex(new AudioOptions { BufferMs = bufferMs });
audio.Error += m => { Console.WriteLine("  ОШИБКА ЗВУКА: " + m); problems.Add(m); };
var (paIn, paOut) = audio.StreamLatency;
Console.WriteLine($"  запись: «{audio.CaptureName}», воспроизведение: «{audio.RenderName}», {audio.SampleRate} Гц, " +
                  $"буфер {audio.Stats.BufferFrames} сэмплов ({audio.Stats.BufferFrames * 1000.0 / audio.SampleRate:0.0} мс)");
Console.WriteLine($"  задержка потока по данным PortAudio: вход {paIn * 1000:0.0} мс, выход {paOut * 1000:0.0} мс");
if (audio.CaptureName != audio.RenderName) problems.Add("запись и воспроизведение идут через разные устройства");

using var engine = new LooperEngine(audio.SampleRate);
engine.MasterGain = 0f;           // nothing of the looper reaches the amp
engine.MonitorGain = 0f;
engine.Metronome.Enabled = false;
engine.Flow = RecordFlow.RecordPlayDub;
audio.Start(engine);

float outMax = 0, inMax = 0;
double Ms(int frames) => frames * 1000.0 / audio.SampleRate;
static string Db(float x) => x <= 0 ? "  тишина" : $"{20 * Math.Log10(x),6:0.0} dBFS";
for (int t = 1; t <= seconds; t++)
{
    Thread.Sleep(1000);
    string action = "";
    if (t == 3) { engine.Post(CommandType.RecPlay, 0); action = "  ← запись дорожки 1"; }
    if (t == 7) { engine.Post(CommandType.RecPlay, 0); action = "  ← петля замкнута, играет без звука"; }
    float pin = engine.TakeInputPeak(), pout = engine.TakeOutputPeak();
    inMax = Math.Max(inMax, pin);
    outMax = Math.Max(outMax, pout);
    var s = audio.Stats;
    Console.WriteLine($"  {t,3} с  вход {Db(pin)}  выход {(pout == 0 ? "0 (тишина)" : pout.ToString("0.000000"))}  " +
                      $"задержка {Ms(engine.InputLatencyFrames),5:0.0} / {Ms(engine.OutputLatencyFrames),5:0.0} мс  " +
                      $"CPU {s.CpuLoad * 100,4:0.0}%  сбои {s.Underruns}/{s.Overruns}  дорожка 1: {engine.Tracks[0].State}{action}");
}
audio.Stop();

var stats = audio.Stats;
var track = engine.Tracks[0];
double loopSeconds = track.Length / (double)audio.SampleRate;
float loopPeak = 0;
foreach (float x in track.Samples) loopPeak = Math.Max(loopPeak, Math.Abs(x));

Console.WriteLine();
Console.WriteLine("==================== ИТОГ ====================");
Console.WriteLine($"  выход лупера: {(outMax == 0 ? "только нули, комбик ничего не играл" : $"НЕ ТИШИНА, пик {outMax}")}");
Console.WriteLine($"  вход с комбика: пик {Db(inMax).Trim()}{(inMax == 0 ? " (полная тишина: доступ к микрофону?)" : "")}");
Console.WriteLine($"  задержка в движке: вход {Ms(engine.InputLatencyFrames):0.0} мс, выход {Ms(engine.OutputLatencyFrames):0.0} мс " +
                  $"(PortAudio: {paIn * 1000:0.0} / {paOut * 1000:0.0} мс)");
Console.WriteLine($"  сбои: {stats.Underruns} опозданий, {stats.Overruns} переполнений; CPU {stats.CpuLoad * 100:0.0}%");
Console.WriteLine($"  дорожка 1: {track.State}, петля {loopSeconds:0.000} с, пик {Db(loopPeak).Trim()}");
if (outMax != 0) problems.Add("выход лупера не был тишиной");
if (stats.Underruns + stats.Overruns > 0) problems.Add("были сбои звука");
if (track.State != TrackState.Playing || Math.Abs(loopSeconds - 4) > 0.2) problems.Add("петля на дорожке 1 не получилась около 4 с");
Console.WriteLine(problems.Count == 0 ? "  всё в порядке" : "  замечания: " + string.Join("; ", problems.Distinct()));
return problems.Count == 0 ? 0 : 1;
