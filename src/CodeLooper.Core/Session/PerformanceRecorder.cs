using CodeLooper.Audio;
using CodeLooper.Looper;
using NAudio.Wave;

namespace CodeLooper.Session;

/// <summary>
/// Records the whole performance to a WAV file: the guitar together with the loops and drums that sounded with it
/// (as the listener heard them; the metronome clicks are left out). 24-bit stereo, written by a background thread
/// from what the audio thread hands over, so nothing on the audio side waits for the disk.
/// </summary>
public sealed class PerformanceRecorder : IDisposable
{
    /// <summary>A WAV file cannot be larger than 4 GB: the recording stops a little before (about 4 hours).</summary>
    public const long MaxDataBytes = 4_000_000_000L - 1_000_000;

    private readonly LooperEngine _engine;
    private readonly object _lock = new();
    private SpscRing? _ring;
    private WaveFileWriter? _writer;
    private Thread? _thread;
    private volatile bool _running;
    private long _frames;
    private long _droppedAtStart;
    private int _clipped;

    public PerformanceRecorder(LooperEngine engine) => _engine = engine;

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CODE Looper", "Recordings");

    public bool IsRecording => _running;
    public string? FilePath { get; private set; }
    public int SampleRate => _engine.SampleRate;
    public TimeSpan Elapsed => TimeSpan.FromSeconds(Interlocked.Read(ref _frames) / (double)_engine.SampleRate);

    /// <summary>The file got close to the WAV size limit and the recording stopped by itself.</summary>
    public bool LimitReached { get; private set; }

    /// <summary>A file name for a recording started now: date and time, never one that exists.</summary>
    public static string NewPath(string folder, DateTime now)
    {
        Directory.CreateDirectory(folder);
        string name = now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
        string path = Path.Combine(folder, name + ".wav");
        for (int k = 2; File.Exists(path); k++) path = Path.Combine(folder, $"{name} ({k}).wav");
        return path;
    }

    public void Start(string path)
    {
        lock (_lock)
        {
            if (_running) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            int sr = _engine.SampleRate;
            _writer = new WaveFileWriter(path, new WaveFormat(sr, 24, 2));
            _ring = new SpscRing(sr * 2 * 8); // 8 s of stereo: room for any disk hiccup
            FilePath = path;
            LimitReached = false;
            Interlocked.Exchange(ref _frames, 0);
            _clipped = 0;
            _droppedAtStart = _engine.PerformanceFramesDropped;
            _running = true;
            _thread = new Thread(WriteLoop) { IsBackground = true, Name = "Performance recorder", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
            _engine.SetPerformanceTap(_ring);
        }
    }

    /// <summary>Stops and closes the file. Returns what was recorded, or null if nothing was going on.</summary>
    public RecordingResult? Stop()
    {
        Thread? thread;
        lock (_lock)
        {
            if (_thread is null) return null;
            _engine.SetPerformanceTap(null);
            _running = false;
            thread = _thread;
            _thread = null;
        }
        thread.Join();
        lock (_lock)
        {
            var path = FilePath!;
            double seconds = Interlocked.Read(ref _frames) / (double)_engine.SampleRate;
            long dropped = _engine.PerformanceFramesDropped - _droppedAtStart;
            return new RecordingResult(path, seconds, dropped, _clipped, LimitReached);
        }
    }

    private void WriteLoop()
    {
        var floats = new float[16384];
        var bytes = new byte[floats.Length / 2 * 6];
        try
        {
            while (true)
            {
                bool running = _running;
                if (!running) Thread.Sleep(30); // the audio thread may still be handing over its last block
                int n;
                while ((n = _ring!.Read(floats)) > 0)
                {
                    n &= ~1;
                    if (n == 0) break;
                    int b = 0;
                    for (int i = 0; i < n; i++)
                    {
                        float v = floats[i];
                        if (v > 1f || v < -1f) { v = Math.Clamp(v, -1f, 1f); _clipped++; }
                        int s = (int)Math.Round(v * 8388607.0);
                        bytes[b++] = (byte)s;
                        bytes[b++] = (byte)(s >> 8);
                        bytes[b++] = (byte)(s >> 16);
                    }
                    if (_writer!.Length + b > MaxDataBytes)
                    {
                        LimitReached = true;
                        _engine.SetPerformanceTap(null);
                        _running = false;
                        running = false;
                        break;
                    }
                    _writer.Write(bytes, 0, b);
                    Interlocked.Add(ref _frames, n / 2);
                }
                if (!running) break;
                Thread.Sleep(40);
            }
        }
        finally
        {
            lock (_lock)
            {
                _writer?.Dispose();
                _writer = null;
            }
        }
    }

    public void Dispose() => Stop();
}

/// <param name="Dropped">Frames lost because the disk could not keep up (normally 0).</param>
/// <param name="Clipped">Samples beyond full scale (guitar and loops together were too loud).</param>
public sealed record RecordingResult(string Path, double Seconds, long Dropped, int Clipped, bool LimitReached);
