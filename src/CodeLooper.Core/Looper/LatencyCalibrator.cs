namespace CodeLooper.Looper;

public enum CalibrationState
{
    Idle,
    Running,
    Done,
    Failed,
}

/// <param name="OffsetMs">How late the guitar was recorded relative to the clicks: add to the round-trip compensation.</param>
public sealed record CalibrationResult(double OffsetMs, double SpreadMs, int Matched, int Expected);

/// <summary>
/// Measures the real round-trip latency: clicks are played through the amp, the player hits a muted
/// string on every click, and the onsets found in the recorded input are compared with the click times
/// on the looper timeline. The median offset is the error of the current latency compensation.
/// </summary>
public sealed class LatencyCalibrator
{
    private const int MaxOnsets = 256;
    private readonly int _sampleRate;
    private readonly float[] _click;
    private readonly long[] _onsets = new long[MaxOnsets];
    private int _onsetCount;
    private long _firstClick;
    private long _interval;
    private int _clicks;
    private int _countIn;
    private long _lastOnset = long.MinValue / 2;
    private float _noise = 0.001f;
    private float _prevAbs;
    private volatile CalibrationState _state;

    public LatencyCalibrator(int sampleRate)
    {
        _sampleRate = sampleRate;
        _click = Metronome.MakeClick(sampleRate, 1500, 0.03);
    }

    public CalibrationState State => _state;
    public CalibrationResult? Result { get; private set; }

    /// <summary>Clicks already played (for progress display), given the current musical time.</summary>
    public int ClicksPlayed(long now)
    {
        if (_state != CalibrationState.Running || _interval <= 0) return 0;
        long done = (now - _firstClick) / _interval + 1;
        return (int)Math.Clamp(done, 0, _clicks);
    }

    public int TotalClicks => _clicks;
    public int CountInClicks => _countIn;

    internal void Start(long firstClick, long interval, int clicks, int countIn)
    {
        _firstClick = firstClick;
        _interval = Math.Max(interval, _sampleRate / 4);
        _clicks = Math.Clamp(clicks, 4, MaxOnsets / 2);
        _countIn = Math.Clamp(countIn, 0, _clicks - 2);
        _onsetCount = 0;
        _lastOnset = long.MinValue / 2; // avoid overflow in "t - _lastOnset"
        _noise = 0.001f;
        _prevAbs = 0;
        Result = null;
        _state = CalibrationState.Running;
    }

    internal void Cancel()
    {
        if (_state == CalibrationState.Running) _state = CalibrationState.Idle;
    }

    /// <summary>Output side: click for musical time <paramref name="t"/>.</summary>
    internal float RenderClick(long t)
    {
        long rel = t - _firstClick;
        if (rel < 0) return 0f;
        long k = rel / _interval;
        if (k >= _clicks) return 0f;
        int phase = (int)(rel - k * _interval);
        float gain = k < _countIn ? 0.6f : 1f;
        return phase < _click.Length ? _click[phase] * gain : 0f;
    }

    /// <summary>Input side: sample <paramref name="x"/> recorded at musical time <paramref name="t"/>.</summary>
    internal void Analyze(long t, float x)
    {
        if (_state != CalibrationState.Running) return;
        float a = Math.Abs(x);
        if (t < _firstClick - _interval / 2)
        {
            _noise = _noise * 0.999f + a * 0.001f; // learn the noise floor before the clicks
            _prevAbs = a;
            return;
        }

        float threshold = Math.Max(0.02f, _noise * 10f);
        if (a >= threshold && _prevAbs < threshold && t - _lastOnset > _interval / 2 && _onsetCount < MaxOnsets)
        {
            _onsets[_onsetCount++] = t;
            _lastOnset = t;
        }
        _prevAbs = a;

        if (t > _firstClick + _clicks * _interval)
            Finish();
    }

    private void Finish()
    {
        var offsets = new List<double>();
        for (int i = 0; i < _onsetCount; i++)
        {
            long rel = _onsets[i] - _firstClick;
            long k = (long)Math.Round(rel / (double)_interval);
            if (k < _countIn || k >= _clicks) continue;
            long d = rel - k * _interval;
            if (Math.Abs(d) < _interval * 0.4) offsets.Add(d * 1000.0 / _sampleRate);
        }

        int expected = _clicks - _countIn;
        if (offsets.Count < Math.Max(4, expected / 2))
        {
            Result = new CalibrationResult(0, 0, offsets.Count, expected);
            _state = CalibrationState.Failed;
            return;
        }

        offsets.Sort();
        double median = offsets[offsets.Count / 2];
        var dev = offsets.Select(o => Math.Abs(o - median)).OrderBy(o => o).ToList();
        double mad = dev[dev.Count / 2];
        Result = new CalibrationResult(median, mad, offsets.Count, expected);
        _state = CalibrationState.Done;
    }
}
