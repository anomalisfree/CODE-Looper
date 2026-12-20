// A silent check of CODE Looper on a Mac with the CODE: the Mac back end (CoreAudio through PortAudio, CoreMIDI
// through DryWetMIDI) driving the real LooperEngine and CodeAmp. The looper's output is muted (master gain 0, as in
// the app's snapshot runs), so the amp plays nothing; the amp is only read (live settings, the preset names), as
// the looper does on connect. Track 1 records a 4-second loop from the amp's input, which then plays muted.
//   CodeLooperMacLooperCheck [seconds, 12 by default] [--buffer-ms 20] [--gc-load MB/s] [--gc-churn objects/s]
// --gc-load allocates short-lived objects on another thread the whole time at that rate, next to a long-lived object
// graph of 200,000 objects of which --gc-churn per second (200 by default) are replaced, mid-sized buffers and now and
// then a large array (MemoryLoad), so the garbage collector runs while the audio thread works.
// Every run logs the collector's pauses next to the audio thread's longest callback and longest gap between callbacks.
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using CodeLooper.Audio;
using CodeLooper.Looper;
using CodeLooper.Mac.Audio;
using CodeLooper.Mac.Midi;
using CodeLooper.Marshall;
using CodeLooper.Midi;
using MacLooperCheck;

Console.OutputEncoding = System.Text.Encoding.UTF8;
int seconds = 12, bufferMs = 20;
double gcLoad = 0, gcChurn = 200;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--buffer-ms" && i + 1 < args.Length) bufferMs = int.Parse(args[++i]);
    else if (args[i] == "--gc-load" && i + 1 < args.Length) gcLoad = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
    else if (args[i] == "--gc-churn" && i + 1 < args.Length) gcChurn = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
    else if (int.TryParse(args[i], out int s)) seconds = Math.Max(9, s);
}
int every = seconds <= 120 ? 1 : 60;   // a line per second, or per minute in a long run
var problems = new List<string>();

// as in the app: LooperHost sets this mode
GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
using var pauses = new GcPauses();

Console.WriteLine("---------- CODE Looper: беззвучная проверка лупера на Маке ----------");
Console.WriteLine($"Система: {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}");
Console.WriteLine($"Сборщик мусора: {(GCSettings.IsServerGC ? "серверный" : "рабочей станции")}, " +
                  $"фоновый {(AppContext.GetData("System.GC.Concurrent") as bool? ?? true ? "включён" : "выключен")}, режим {GCSettings.LatencyMode}" +
                  (gcLoad > 0 ? $"; нагрузка на память {gcLoad:0.#} МБ/с, замена {gcChurn:0} долгоживущих объектов в секунду" : ""));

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
double bufferTime = audio.Stats.BufferFrames * 1000.0 / audio.SampleRate;
Console.WriteLine($"  запись: «{audio.CaptureName}», воспроизведение: «{audio.RenderName}», {audio.SampleRate} Гц, " +
                  $"буфер {audio.Stats.BufferFrames} сэмплов ({bufferTime:0.0} мс)");
Console.WriteLine($"  задержка потока по данным PortAudio: вход {paIn * 1000:0.0} мс, выход {paOut * 1000:0.0} мс");
if (audio.CaptureName != audio.RenderName) problems.Add("запись и воспроизведение идут через разные устройства");

using var engine = new LooperEngine(audio.SampleRate);
engine.MasterGain = 0f;           // nothing of the looper reaches the amp
engine.MonitorGain = 0f;
engine.Metronome.Enabled = false;
engine.Flow = RecordFlow.RecordPlayDub;
using var load = new CancellationTokenSource();
var loadThread = gcLoad > 0 ? MemoryLoad.Start(gcLoad, gcChurn, load.Token) : null;
if (loadThread is not null) Thread.Sleep(3000);   // the load builds its long-lived objects first
audio.Start(engine);

float outMax = 0, inMax = 0;
double Ms(int frames) => frames * 1000.0 / audio.SampleRate;
static string Db(float x) => x <= 0 ? "  тишина" : $"{20 * Math.Log10(x),6:0.0} dBFS";
double longestGap = 0, longestCallback = 0, longestEntry = 0, shortestSlack = double.MaxValue;
double periodGap = 0, periodCallback = 0, periodEntry = 0, periodSlack = double.MaxValue;
long jumpsBefore = 0;
long glitchesBefore = 0, allocatedBefore = GC.GetTotalAllocatedBytes(), periodStart = Stopwatch.GetTimestamp();
var gcBefore = pauses.Snapshot();
var started = Stopwatch.StartNew();
for (int t = 1; t <= seconds; t++)
{
    var wait = TimeSpan.FromSeconds(t) - started.Elapsed;
    if (wait > TimeSpan.Zero) Thread.Sleep(wait);
    string action = "";
    if (t == 3) { engine.Post(CommandType.RecPlay, 0); action = "  ← запись дорожки 1"; }
    if (t == 7) { engine.Post(CommandType.RecPlay, 0); action = "  ← петля замкнута, играет без звука"; }
    float pin = engine.TakeInputPeak(), pout = engine.TakeOutputPeak();
    inMax = Math.Max(inMax, pin);
    outMax = Math.Max(outMax, pout);
    var times = audio.TakeCallbackTimes();
    if (t > 1)   // the first second holds the stream's start
    {
        periodGap = Math.Max(periodGap, times.Gap.TotalMilliseconds);
        periodCallback = Math.Max(periodCallback, times.Callback.TotalMilliseconds);
        periodEntry = Math.Max(periodEntry, times.EntryDelay.TotalMilliseconds);
        if (times.Count > 0) periodSlack = Math.Min(periodSlack, times.Slack.TotalMilliseconds);
    }
    var s = audio.Stats;
    long glitches = s.Underruns + s.Overruns + times.TimeJumps;
    if (glitches != glitchesBefore && t > 1)
        Console.WriteLine($"  {Clock(t)}  СБОЙ: флаги PortAudio {s.Underruns}/{s.Overruns}, скачки времени {times.TimeJumps}; в эту секунду " +
                          $"промежуток ≤{times.Gap.TotalMilliseconds:0.0} мс, вызов ≤{times.Callback.TotalMilliseconds:0.00} мс, " +
                          $"ожидание входа ≤{times.EntryDelay.TotalMilliseconds:0.00} мс, запас ≥{times.Slack.TotalMilliseconds:0.0} мс; " +
                          $"паузы сборщика за 2 с: {pauses.Recent(TimeSpan.FromSeconds(2))}");
    glitchesBefore = glitches;
    jumpsBefore = times.TimeJumps;
    if (t % every != 0 && t != seconds && action == "") continue;

    var gc = pauses.Snapshot();
    double periodSeconds = Stopwatch.GetElapsedTime(periodStart).TotalSeconds;
    long allocated = GC.GetTotalAllocatedBytes();
    Console.WriteLine($"  {Clock(t)}  вход {Db(pin)}  выход {(pout == 0 ? "0 (тишина)" : pout.ToString("0.000000"))}  " +
                      $"задержка {Ms(engine.InputLatencyFrames),5:0.0} / {Ms(engine.OutputLatencyFrames),5:0.0} мс  " +
                      $"CPU {s.CpuLoad * 100,4:0.0}%  сбои {s.Underruns}/{s.Overruns}/{jumpsBefore}  " +
                      $"промежуток ≤{periodGap:0.0} мс, вызов ≤{periodCallback:0.00} мс, вход ≤{periodEntry:0.00} мс, " +
                      $"запас ≥{(periodSlack == double.MaxValue ? 0 : periodSlack):0.0} мс  " +
                      $"паузы сборщика {gc.Count - gcBefore.Count}, ≤{gc.MaxSince(gcBefore):0.00} мс, " +
                      $"{(allocated - allocatedBefore) / periodSeconds / 1e6:0} МБ/с  дорожка 1: {engine.Tracks[0].State}{action}");
    longestGap = Math.Max(longestGap, periodGap);
    longestCallback = Math.Max(longestCallback, periodCallback);
    longestEntry = Math.Max(longestEntry, periodEntry);
    shortestSlack = Math.Min(shortestSlack, periodSlack);
    periodGap = periodCallback = periodEntry = 0;
    periodSlack = double.MaxValue;
    allocatedBefore = allocated;
    periodStart = Stopwatch.GetTimestamp();
    gcBefore = gc;
}
audio.Stop();
load.Cancel();
loadThread?.Join();

var stats = audio.Stats;
var track = engine.Tracks[0];
double loopSeconds = track.Length / (double)audio.SampleRate;
float loopPeak = 0;
foreach (float x in track.Samples) loopPeak = Math.Max(loopPeak, Math.Abs(x));
var all = pauses.Snapshot();

Console.WriteLine();
Console.WriteLine("==================== ИТОГ ====================");
Console.WriteLine($"  выход лупера: {(outMax == 0 ? "только нули, комбик ничего не играл" : $"НЕ ТИШИНА, пик {outMax}")}");
Console.WriteLine($"  вход с комбика: пик {Db(inMax).Trim()}{(inMax == 0 ? " (полная тишина: доступ к микрофону?)" : "")}");
Console.WriteLine($"  задержка в движке: вход {Ms(engine.InputLatencyFrames):0.0} мс, выход {Ms(engine.OutputLatencyFrames):0.0} мс " +
                  $"(PortAudio: {paIn * 1000:0.0} / {paOut * 1000:0.0} мс)");
Console.WriteLine($"  сбои: {stats.Underruns} опозданий, {stats.Overruns} переполнений (флаги PortAudio), " +
                  $"{jumpsBefore} скачков времени вывода; CPU {stats.CpuLoad * 100:0.0}%");
Console.WriteLine($"  звуковой поток (без первой секунды): буфер {bufferTime:0.0} мс, самый большой промежуток между вызовами " +
                  $"{longestGap:0.0} мс, самый долгий вызов {longestCallback:0.00} мс, самое долгое ожидание входа в код " +
                  $"{longestEntry:0.00} мс, самый малый запас до звучания {(shortestSlack == double.MaxValue ? 0 : shortestSlack):0.0} мс");
Console.WriteLine($"  сборщик мусора: {all.Count} пауз (сборок поколений 0/1/2: {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}), " +
                  $"всего {all.TotalMs:0} мс, самая долгая {all.MaxMs:0.00} мс; {all.Histogram()}");
Console.WriteLine($"  дорожка 1: {track.State}, петля {loopSeconds:0.000} с, пик {Db(loopPeak).Trim()}");
if (outMax != 0) problems.Add("выход лупера не был тишиной");
if (stats.Underruns + stats.Overruns + jumpsBefore > 0) problems.Add("были сбои звука");
if (track.State != TrackState.Playing || Math.Abs(loopSeconds - 4) > 0.2) problems.Add("петля на дорожке 1 не получилась около 4 с");
Console.WriteLine(problems.Count == 0 ? "  всё в порядке" : "  замечания: " + string.Join("; ", problems.Distinct()));
return problems.Count == 0 ? 0 : 1;

static string Clock(int t) => t < 60 ? $"{t,3} с" : $"{t / 60,3}:{t % 60:00}";
