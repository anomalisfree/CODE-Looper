namespace CodeLooper.Audio;

/// <summary>Lock-free single-producer / single-consumer ring of mono samples.</summary>
public sealed class SpscRing
{
    private readonly float[] _data;
    private readonly int _mask;
    private long _written;
    private long _read;

    public SpscRing(int minCapacity)
    {
        int cap = 1;
        while (cap < minCapacity) cap <<= 1;
        _data = new float[cap];
        _mask = cap - 1;
    }

    public int Capacity => _data.Length;

    /// <summary>Total frames ever written (producer clock).</summary>
    public long WrittenTotal => Volatile.Read(ref _written);

    /// <summary>Total frames ever consumed, including skipped ones (consumer clock).</summary>
    public long ReadTotal => Volatile.Read(ref _read);

    public int Count => (int)(Volatile.Read(ref _written) - Volatile.Read(ref _read));

    /// <summary>Producer: appends samples; returns how many fitted.</summary>
    public int Write(ReadOnlySpan<float> src)
    {
        long w = _written;
        long r = Volatile.Read(ref _read);
        int free = _data.Length - (int)(w - r);
        int n = Math.Min(free, src.Length);
        for (int i = 0; i < n; i++) _data[(w + i) & _mask] = src[i];
        Volatile.Write(ref _written, w + n);
        return n;
    }

    /// <summary>Producer: appends <paramref name="count"/> zeros.</summary>
    public int WriteSilence(int count)
    {
        long w = _written;
        long r = Volatile.Read(ref _read);
        int n = Math.Min(_data.Length - (int)(w - r), count);
        for (int i = 0; i < n; i++) _data[(w + i) & _mask] = 0f;
        Volatile.Write(ref _written, w + n);
        return n;
    }

    /// <summary>Consumer: reads up to dest.Length samples; returns how many were available.</summary>
    public int Read(Span<float> dest)
    {
        long r = _read;
        long w = Volatile.Read(ref _written);
        int n = (int)Math.Min(w - r, dest.Length);
        for (int i = 0; i < n; i++) dest[i] = _data[(r + i) & _mask];
        Volatile.Write(ref _read, r + n);
        return n;
    }

    /// <summary>Consumer: discards samples (drift correction).</summary>
    public int Skip(int count)
    {
        long r = _read;
        long w = Volatile.Read(ref _written);
        int n = (int)Math.Min(w - r, count);
        Volatile.Write(ref _read, r + n);
        return n;
    }
}
