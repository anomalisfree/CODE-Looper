using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using CodeLooper.Marshall;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;

namespace CodeLooper.MacProbe;

/// <summary>
/// Checks whether this Mac can run CODE Looper with a Marshall CODE: the audio devices and MIDI ports, the current
/// preset (a read request), the footswitch, a short recording and its playback through the amp.
/// It never writes to the amp: the only message it sends is the CODE's "send me your current settings" request.
/// Everything is printed and kept in probe-report.txt for sending back.
/// <code>CodeLooperMacCheck [folder for the report and the recording]</code>
/// </summary>
internal static class Program
{
    private const int Version = 2;
    private const double RecordSeconds = 8;
    /// <summary>How the amp's devices are recognised; CODE_LOOPER_DEVICE (a regular expression) overrides it.</summary>
    private static readonly string NamePattern =
        Environment.GetEnvironmentVariable("CODE_LOOPER_DEVICE") is { Length: > 0 } custom ? custom : @"\bCODE\b";

    private static readonly Regex CodeName = new(NamePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Report _report = null!;
    private static readonly List<(bool? Ok, string Text)> Summary = [];
    private static readonly ConcurrentQueue<(TimeSpan At, MidiEvent Event)> Midi = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static volatile bool _printMidi;

    private static int Main(string[] args)
    {
        string folder = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        using var report = new Report(Path.Combine(folder, "probe-report.txt"));
        _report = report;
        try
        {
            SystemInfo();
            var (codeIn, codeOut) = AudioDevices();
            MidiCheck();
            AudioCheck(codeIn, codeOut, folder);
        }
        catch (Exception ex)
        {
            Line();
            Line("ОШИБКА: " + ex);
            Summary.Add((false, "Проверка прервалась с ошибкой, подробности выше"));
        }
        Line();
        Line("==================== ИТОГ ====================");
        foreach (var (ok, text) in Summary)
            Line($"  {(ok is null ? "[ ? ]" : ok.Value ? "[OK ]" : "[НЕТ]")} {text}");
        Line();
        Line("Готово. Пришлите, пожалуйста, файл probe-report.txt из этой папки.");
        return 0;
    }

    // ------------------------------------------------------------------ system

    private static void SystemInfo()
    {
        Section($"CODE Looper: проверка Mac (версия {Version})");
        Line($"Дата:      {DateTime.Now:yyyy-MM-dd HH:mm}");
        Line($"Система:   {RuntimeInformation.OSDescription}");
        Line($"Процессор: {RuntimeInformation.OSArchitecture}, программа: {RuntimeInformation.ProcessArchitecture}");
        Line($".NET:      {RuntimeInformation.FrameworkDescription}");
        if (NamePattern != @"\bCODE\b") Line($"Имя устройства: {NamePattern}");
        if (RuntimeInformation.OSArchitecture == Architecture.Arm64 && RuntimeInformation.ProcessArchitecture == Architecture.X64)
            Line("Внимание: программа для Intel идёт через Rosetta. Для проверки задержки лучше версия для Apple Silicon.");
    }

    // ------------------------------------------------------------------ audio devices

    private static unsafe (int In, int Out) AudioDevices()
    {
        Section("1. Звуковые устройства");
        int err = Pa.Pa_Initialize();
        if (err != 0)
        {
            Line("PortAudio не запустился: " + Pa.Error(err));
            Summary.Add((false, "Звук: не удалось открыть звуковую систему macOS"));
            return (-1, -1);
        }
        Line($"PortAudio: {Pa.Text(Pa.Pa_GetVersionText())}");
        int count = Pa.Pa_GetDeviceCount();
        // The CODE's USB audio has both an input and an output. Its Bluetooth audio, when the amp is paired with the
        // Mac ("CODE" and a serial number), is output only, also matches the name and may come first in the list.
        // So a matching device with both is taken for both: one device, one clock, the lowest latency.
        int codeIn = -1, codeOut = -1, codeDuplex = -1;
        for (int i = 0; i < count; i++)
        {
            var d = Pa.Pa_GetDeviceInfo(i);
            if (d == null) continue;
            string name = Pa.Text(d->Name);
            var host = Pa.Pa_GetHostApiInfo(d->HostApi);
            string hostName = host == null ? "?" : Pa.Text(host->Name);
            Line($"  [{i}] {name}: вход {d->MaxInputChannels} кан., выход {d->MaxOutputChannels} кан., {d->DefaultSampleRate:0} Гц, " +
                 $"задержка вход {d->DefaultLowInputLatency * 1000:0.0} мс / выход {d->DefaultLowOutputLatency * 1000:0.0} мс ({hostName})");
            if (CodeName.IsMatch(name))
            {
                if (d->MaxInputChannels > 0 && d->MaxOutputChannels > 0 && codeDuplex < 0) codeDuplex = i;
                if (d->MaxInputChannels > 0 && codeIn < 0) codeIn = i;
                if (d->MaxOutputChannels > 0 && codeOut < 0) codeOut = i;
            }
        }
        if (codeDuplex >= 0) codeIn = codeOut = codeDuplex;
        Line($"Выбрано: вход {DeviceName(codeIn)}, выход {DeviceName(codeOut)}");
        if (codeIn >= 0 && codeOut >= 0 && codeIn != codeOut)
        {
            Line("Внимание: вход и выход на разных устройствах (выход может быть Bluetooth комбика), задержка будет больше.");
            Summary.Add((null, "Звук: вход и выход CODE на разных устройствах"));
        }
        if (codeIn >= 0)
        {
            var d = Pa.Pa_GetDeviceInfo(codeIn);
            Summary.Add((true, $"Звук: CODE виден как вход ({d->MaxInputChannels} кан., {d->DefaultSampleRate:0} Гц)"));
        }
        else Summary.Add((false, "Звук: CODE не найден среди входов"));
        Summary.Add(codeOut >= 0 ? (true, "Звук: CODE виден как выход") : (false, "Звук: CODE не найден среди выходов"));
        return (codeIn, codeOut);

        static string DeviceName(int index)
        {
            if (index < 0) return "не найден";
            var d = Pa.Pa_GetDeviceInfo(index);
            return d == null ? $"[{index}]" : $"[{index}] «{Pa.Text(d->Name)}»";
        }
    }

    // ------------------------------------------------------------------ MIDI

    private static void MidiCheck()
    {
        Section("2. MIDI");
        List<InputDevice> inputs;
        List<OutputDevice> outputs;
        try
        {
            inputs = InputDevice.GetAll().ToList();
            outputs = OutputDevice.GetAll().ToList();
        }
        catch (Exception ex)
        {
            Line("MIDI недоступен: " + ex.Message);
            Summary.Add((false, "MIDI: не удалось открыть MIDI macOS"));
            return;
        }
        Line("Входы:  " + (inputs.Count == 0 ? "нет" : string.Join(", ", inputs.Select(d => $"«{d.Name}»"))));
        Line("Выходы: " + (outputs.Count == 0 ? "нет" : string.Join(", ", outputs.Select(d => $"«{d.Name}»"))));
        var input = inputs.FirstOrDefault(d => CodeName.IsMatch(d.Name));
        var output = outputs.FirstOrDefault(d => CodeName.IsMatch(d.Name));
        foreach (var d in inputs.Where(d => !ReferenceEquals(d, input))) d.Dispose();
        foreach (var d in outputs.Where(d => !ReferenceEquals(d, output))) d.Dispose();
        if (input is null || output is null)
        {
            Summary.Add((false, $"MIDI: CODE не найден ({(input is null ? "нет входа" : "")}{(input is null && output is null ? ", " : "")}{(output is null ? "нет выхода" : "")})"));
            input?.Dispose();
            output?.Dispose();
            return;
        }
        Summary.Add((true, $"MIDI: CODE найден («{input.Name}» / «{output.Name}»)"));

        using (input)
        using (output)
        {
            input.EventReceived += (_, e) =>
            {
                Midi.Enqueue((Clock.Elapsed, e.Event));
                if (_printMidi) Line($"    {Clock.Elapsed.TotalSeconds,6:0.00} с  {Describe(e.Event)}");
            };
            input.StartEventsListening();
            ReadPreset(output);
            Footswitch();
            input.StopEventsListening();
        }
    }

    /// <summary>Asks the amp for its live settings (a read request, nothing is changed) and shows the preset.</summary>
    private static void ReadPreset(OutputDevice output)
    {
        Line();
        Line("Запрашиваю у комбика текущий пресет (только чтение)...");
        byte[] request = CodeSysEx.RecallCurrentSettings();
        Line("  отправлено: " + Hex(request, request.Length));
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            while (Midi.TryDequeue(out _)) { }
            output.SendEvent(new NormalSysExEvent(request[1..])); // the library adds F0 itself; F7 stays in the data
            var until = Clock.Elapsed + TimeSpan.FromSeconds(2);
            while (Clock.Elapsed < until)
            {
                while (Midi.TryDequeue(out var item))
                {
                    if (item.Event is not NormalSysExEvent sx) continue;
                    byte[] msg = [0xF0, .. sx.Data];
                    Line($"  получено за {(item.At - (until - TimeSpan.FromSeconds(2))).TotalMilliseconds:0} мс: {msg.Length} байт, {Hex(msg, 16)}");
                    if (CodeSysEx.TryParseData(msg, out var reply))
                    {
                        Line($"  пресет на комбике: {reply.PresetNumber + 1:00} «{reply.Preset.Name}» " +
                             $"(семейство 0x{reply.FamilyId:X2}, модель 0x{reply.ModelId:X2}, данных {reply.Preset.Length} байт)");
                        Summary.Add((true, $"MIDI: комбик ответил, текущий пресет {reply.PresetNumber + 1:00} «{reply.Preset.Name}»"));
                        return;
                    }
                }
                Thread.Sleep(20);
            }
            Line($"  попытка {attempt}: ответа нет");
        }
        Summary.Add((false, "MIDI: комбик не ответил на запрос пресета"));
    }

    private static void Footswitch()
    {
        Line();
        Line("Нажмите по очереди кнопки футсвича 1, 2, 3 и 4.");
        Line("Каждая кнопка включает или выключает эффект на комбике, поэтому нажмите её ещё раз, чтобы вернуть как было.");
        Line("Когда закончите, нажмите Enter (или подождите 30 секунд).");
        while (Midi.TryDequeue(out _)) { }
        _printMidi = true;
        WaitForEnter(TimeSpan.FromSeconds(30));
        _printMidi = false;
        var events = Midi.ToArray();
        int cc = events.Count(e => e.Event is ControlChangeEvent);
        _report.FileOnly($"  (получено сообщений: {events.Length}, из них CC: {cc})");
        Summary.Add(events.Length > 0
            ? (true, $"Футсвич: получено {events.Length} сообщений ({cc} CC)")
            : (false, "Футсвич: сообщений не пришло (футсвич в режиме SWITCH?)"));
    }

    private static string Describe(MidiEvent e) => e switch
    {
        ControlChangeEvent cc => $"CC {cc.ControlNumber} = {cc.ControlValue}, канал {cc.Channel + 1}",
        ProgramChangeEvent pc => $"Program Change {pc.ProgramNumber}, канал {pc.Channel + 1}",
        NormalSysExEvent sx => $"SysEx {sx.Data.Length + 1} байт: {Hex([0xF0, .. sx.Data], 12)}",
        _ => e.EventType.ToString(),
    };

    // ------------------------------------------------------------------ audio

    private static unsafe void AudioCheck(int codeIn, int codeOut, string folder)
    {
        Section("3. Запись и воспроизведение");
        if (codeIn < 0)
        {
            Line("Пропускаю: CODE не найден среди звуковых входов.");
            Summary.Add((null, "Запись: не проверялась"));
            return;
        }
        var din = Pa.Pa_GetDeviceInfo(codeIn);
        var dout = codeOut >= 0 ? Pa.Pa_GetDeviceInfo(codeOut) : null;
        double rate = din->DefaultSampleRate;
        Duplex.InChannels = Math.Min(2, din->MaxInputChannels);
        Duplex.OutChannels = dout == null ? 0 : Math.Min(2, dout->MaxOutputChannels);
        Duplex.TakeFrames = (int)(rate * RecordSeconds);
        Duplex.Take = new float[Duplex.TakeFrames * Duplex.InChannels];

        var inParams = new Pa.StreamParameters
        {
            Device = codeIn, ChannelCount = Duplex.InChannels, SampleFormat = Pa.Float32,
            SuggestedLatency = din->DefaultLowInputLatency,
        };
        var outParams = dout == null ? default : new Pa.StreamParameters
        {
            Device = codeOut, ChannelCount = Duplex.OutChannels, SampleFormat = Pa.Float32,
            SuggestedLatency = dout->DefaultLowOutputLatency,
        };

        // As small a buffer as the looper would like first, then whatever the system prefers.
        IntPtr stream = IntPtr.Zero;
        int err = 0;
        uint usedFrames = 0;
        foreach (uint frames in new uint[] { 128, 256, 0 })
        {
            err = Pa.Pa_OpenStream(out stream, &inParams, dout == null ? null : &outParams, rate, frames, Pa.ClipOff,
                                   &Duplex.Callback, null);
            Line($"Открываю поток: {rate:0} Гц, вход {Duplex.InChannels} кан., выход {Duplex.OutChannels} кан., " +
                 $"буфер {(frames == 0 ? "на выбор системы" : frames + " сэмплов")}: {(err == 0 ? "OK" : Pa.Error(err))}");
            if (err == 0) { usedFrames = frames; break; }
        }
        if (err != 0)
        {
            Summary.Add((false, "Запись: поток с CODE не открылся"));
            return;
        }
        try
        {
            var info = Pa.Pa_GetStreamInfo(stream);
            if (info != null)
                Line($"Задержка по данным системы: вход {info->InputLatency * 1000:0.0} мс, выход {info->OutputLatency * 1000:0.0} мс, " +
                     $"частота {info->SampleRate:0} Гц");
            err = Pa.Pa_StartStream(stream);
            if (err != 0)
            {
                Line("Поток не запустился: " + Pa.Error(err));
                Summary.Add((false, "Запись: поток с CODE не запустился"));
                return;
            }
            Thread.Sleep(300);
            Record(rate, usedFrames, folder);
            if (dout != null) Playback();
            else Summary.Add((null, "Воспроизведение: не проверялось, у CODE нет выхода"));
        }
        finally
        {
            Pa.Pa_StopStream(stream);
            Pa.Pa_CloseStream(stream);
            Pa.Pa_Terminate();
        }
    }

    private static void Record(double rate, uint frames, string folder)
    {
        Line();
        Line($"Сейчас будет запись {RecordSeconds:0} секунд. Возьмите гитару и нажмите Enter, затем играйте.");
        Line("(Если macOS спросит доступ к микрофону для Терминала, разрешите и запустите проверку ещё раз.)");
        WaitForEnter(TimeSpan.FromMinutes(5));
        Duplex.ResetCounters();
        Duplex.TakeMeter();
        Duplex.RecordPos = 0;
        Duplex.Phase = Duplex.Recording;
        Line("Запись идёт...");
        var start = Clock.Elapsed;
        while (Duplex.Phase == Duplex.Recording && Clock.Elapsed - start < TimeSpan.FromSeconds(RecordSeconds + 3))
        {
            Thread.Sleep(500);
            float peak = Duplex.TakeMeter();
            double db = Db(peak);
            int bar = Math.Clamp((int)((db + 60) / 2), 0, 30);
            Line($"  {(Clock.Elapsed - start).TotalSeconds,4:0.0} с  {(peak <= 0 ? "  тишина" : $"{db,6:0.0} dBFS")}  {new string('#', bar)}");
        }
        Duplex.Phase = Duplex.Idle;

        int got = Duplex.RecordPos;
        float max = 0;
        double sum = 0;
        for (int i = 0; i < got * Duplex.InChannels; i++)
        {
            float a = Math.Abs(Duplex.Take[i]);
            if (a > max) max = a;
            sum += (double)Duplex.Take[i] * Duplex.Take[i];
        }
        double rms = got == 0 ? 0 : Math.Sqrt(sum / (got * Duplex.InChannels));
        double expectedMs = (frames == 0 ? Duplex.MinFrames : frames) / rate * 1000;
        Line();
        Line($"Записано {got / rate:0.00} с; пик {Db(max):0.0} dBFS, средний уровень {Db((float)rms):0.0} dBFS");
        Line($"Вызовов звука: {Duplex.Callbacks}, буфер {Duplex.MinFrames}–{Duplex.MaxFrames} сэмплов (~{expectedMs:0.0} мс), " +
             $"самая длинная пауза между вызовами {Duplex.MaxGapTicks * 1000.0 / Stopwatch.Frequency:0.0} мс");
        Line($"Сбои: вход переполнен {Duplex.InputOverflows}, вход пуст {Duplex.InputUnderflows}, " +
             $"выход опоздал {Duplex.OutputUnderflows}, выход переполнен {Duplex.OutputOverflows}");

        string wav = Path.Combine(folder, "probe-recording.wav");
        WriteWav(wav, Duplex.Take, got, Duplex.InChannels, (int)rate);
        Line($"Запись сохранена: {Path.GetFileName(wav)}");

        long glitches = Duplex.InputOverflows + Duplex.InputUnderflows + Duplex.OutputUnderflows;
        if (max == 0)
            Summary.Add((false, "Запись: со входа пришла полная тишина. Проверьте доступ к микрофону: " +
                                "Системные настройки → Конфиденциальность и безопасность → Микрофон → Терминал"));
        else if (Db(max) < -60)
            Summary.Add((false, $"Запись: очень тихо (пик {Db(max):0} dBFS). Играли ли вы во время записи?"));
        else
            Summary.Add((glitches == 0, $"Запись: пик {Db(max):0.0} dBFS, буфер {Duplex.MaxFrames} сэмплов, сбоев {glitches}"));
    }

    private static void Playback()
    {
        Line();
        Line("Нажмите Enter, чтобы услышать запись через комбик (или введите n и Enter, чтобы пропустить).");
        if (WaitForEnter(TimeSpan.FromMinutes(5)).Trim().Equals("n", StringComparison.OrdinalIgnoreCase))
        {
            Summary.Add((null, "Воспроизведение: пропущено"));
            return;
        }
        long underflowsBefore = Duplex.OutputUnderflows;
        Duplex.PlayPos = 0;
        Duplex.Phase = Duplex.Playing;
        Line("Играет запись...");
        var start = Clock.Elapsed;
        while (Duplex.Phase == Duplex.Playing && Clock.Elapsed - start < TimeSpan.FromSeconds(RecordSeconds + 3)) Thread.Sleep(100);
        Duplex.Phase = Duplex.Idle;
        long underflows = Duplex.OutputUnderflows - underflowsBefore;
        Line($"Выход опоздал во время воспроизведения: {underflows} раз");
        Line("Вы услышали свою запись из комбика? Введите y (да) или n (нет) и нажмите Enter.");
        string answer = WaitForEnter(TimeSpan.FromMinutes(5)).Trim().ToLowerInvariant();
        bool heard = answer is "y" or "yes" or "д" or "да";
        _report.FileOnly($"  ответ: «{answer}»");
        Summary.Add((heard && underflows == 0, heard
            ? $"Воспроизведение: запись слышна из комбика, сбоев {underflows}"
            : "Воспроизведение: записи из комбика не слышно"));
    }

    // ------------------------------------------------------------------ helpers

    private static double Db(float x) => x <= 0 ? -120 : 20 * Math.Log10(x);

    private static string Hex(byte[] bytes, int max) =>
        string.Join(" ", bytes.Take(max).Select(b => b.ToString("X2"))) + (bytes.Length > max ? " ..." : "");

    private static Task<string?>? _keyboard;

    /// <summary>
    /// Waits for a line from the keyboard; an empty string when the time runs out. A read that timed out stays pending
    /// and serves the next wait, so no Enter is lost.
    /// </summary>
    private static string WaitForEnter(TimeSpan timeout)
    {
        _keyboard ??= Task.Run(Console.ReadLine);
        if (!_keyboard.Wait(timeout)) return "";
        string line = _keyboard.Result ?? "";
        _keyboard = null;
        return line;
    }

    private static void WriteWav(string path, float[] samples, int frames, int channels, int rate)
    {
        using var w = new BinaryWriter(File.Create(path));
        int dataBytes = frames * channels * 4;
        w.Write("RIFF"u8); w.Write(36 + dataBytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)3); w.Write((short)channels);
        w.Write(rate); w.Write(rate * channels * 4); w.Write((short)(channels * 4)); w.Write((short)32);
        w.Write("data"u8); w.Write(dataBytes);
        for (int i = 0; i < frames * channels; i++) w.Write(samples[i]);
    }

    private static void Section(string title)
    {
        Line();
        Line($"---------- {title} ----------");
    }

    private static void Line(string text = "") => _report.Line(text);
}

/// <summary>Prints to the terminal and keeps the same lines in the report file.</summary>
internal sealed class Report : IDisposable
{
    private readonly StreamWriter _file;
    private readonly object _lock = new();

    public Report(string path) => _file = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true };

    public void Line(string text)
    {
        lock (_lock)
        {
            Console.WriteLine(text);
            _file.WriteLine(text);
        }
    }

    public void FileOnly(string text)
    {
        lock (_lock) _file.WriteLine(text);
    }

    public void Dispose() => _file.Dispose();
}
