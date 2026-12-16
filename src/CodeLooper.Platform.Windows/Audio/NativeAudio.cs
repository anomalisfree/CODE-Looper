using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace CodeLooper.Audio;

/// <summary>Registers the current thread with MMCSS ("Pro Audio") for glitch-free scheduling.</summary>
internal sealed class MmcssScope : IDisposable
{
    private IntPtr _handle;

    public MmcssScope(string task = "Pro Audio")
    {
        try
        {
            int index = 0;
            _handle = AvSetMmThreadCharacteristics(task, ref index);
            if (_handle != IntPtr.Zero) AvSetMmThreadPriority(_handle, 2 /* AVRT_PRIORITY_CRITICAL */);
        }
        catch
        {
            _handle = IntPtr.Zero;
            Thread.CurrentThread.Priority = ThreadPriority.Highest;
        }
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) AvRevertMmThreadCharacteristics(_handle);
        _handle = IntPtr.Zero;
    }

    [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr AvSetMmThreadCharacteristics(string taskName, ref int taskIndex);

    [DllImport("avrt.dll", SetLastError = true)]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

    [DllImport("avrt.dll", SetLastError = true)]
    private static extern bool AvSetMmThreadPriority(IntPtr handle, int priority);
}

internal static class Qpc
{
    /// <summary>Current performance counter in 100 ns units (the unit WASAPI uses for timestamps).</summary>
    public static long Now100ns()
    {
        long t = Stopwatch.GetTimestamp();
        long f = Stopwatch.Frequency;
        return f == 10_000_000 ? t : (long)(t * (10_000_000.0 / f));
    }
}

/// <summary>Writes interleaved stereo float frames into a device buffer of any common PCM format.</summary>
internal sealed class OutputWriter
{
    private readonly int _channels;
    private readonly int _bytesPerSample;
    private readonly bool _isFloat;

    public OutputWriter(WaveFormat format)
    {
        _channels = format.Channels;
        _bytesPerSample = format.BitsPerSample / 8;
        _isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                   || (format is WaveFormatExtensible ext && ext.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        if (_bytesPerSample is not (2 or 3 or 4))
            throw new NotSupportedException($"Unsupported render format: {format}");
    }

    public unsafe void Write(ReadOnlySpan<float> stereo, IntPtr dest, int frames)
    {
        byte* p = (byte*)dest;
        int bps = _bytesPerSample;
        for (int f = 0; f < frames; f++)
        {
            float l = stereo[2 * f], r = stereo[2 * f + 1];
            for (int c = 0; c < _channels; c++)
            {
                float v = _channels == 1 ? (l + r) * 0.5f : c == 0 ? l : c == 1 ? r : 0f;
                WriteSample(p, v);
                p += bps;
            }
        }
    }

    private unsafe void WriteSample(byte* p, float v)
    {
        v = Math.Clamp(v, -1f, 1f);
        switch (_bytesPerSample)
        {
            case 2:
                *(short*)p = (short)(v * 32767f);
                break;
            case 3:
                int s24 = (int)(v * 8388607f);
                p[0] = (byte)s24;
                p[1] = (byte)(s24 >> 8);
                p[2] = (byte)(s24 >> 16);
                break;
            default:
                if (_isFloat) *(float*)p = v;
                else *(int*)p = (int)(v * 2147483647.0);
                break;
        }
    }
}
