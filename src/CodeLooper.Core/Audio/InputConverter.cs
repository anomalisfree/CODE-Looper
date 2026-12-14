using NAudio.Wave;

namespace CodeLooper.Audio;

/// <summary>Converts interleaved capture bytes (PCM 16/24/32 or float32) into mono float samples.</summary>
public sealed class InputConverter
{
    private readonly int _channels;
    private readonly int _bytesPerSample;
    private readonly bool _isFloat;
    private readonly int _channel; // -1 = average of all channels

    public InputConverter(WaveFormat format, int channel)
    {
        _channels = Math.Max(1, format.Channels);
        _bytesPerSample = format.BitsPerSample / 8;
        _isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                   || (format is WaveFormatExtensible ext && ext.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        _channel = channel >= _channels ? -1 : channel;
        if (_bytesPerSample is not (2 or 3 or 4))
            throw new NotSupportedException($"Unsupported capture format: {format}");
    }

    public int FrameBytes => _channels * _bytesPerSample;

    /// <summary>Returns the number of mono frames written to <paramref name="dest"/>.</summary>
    public int Convert(ReadOnlySpan<byte> src, Span<float> dest)
    {
        int frames = Math.Min(src.Length / FrameBytes, dest.Length);
        int fb = FrameBytes;
        for (int f = 0; f < frames; f++)
        {
            var frame = src.Slice(f * fb, fb);
            if (_channel >= 0)
            {
                dest[f] = Read(frame.Slice(_channel * _bytesPerSample, _bytesPerSample));
            }
            else
            {
                float sum = 0;
                for (int c = 0; c < _channels; c++)
                    sum += Read(frame.Slice(c * _bytesPerSample, _bytesPerSample));
                dest[f] = sum / _channels;
            }
        }
        return frames;
    }

    private float Read(ReadOnlySpan<byte> s)
    {
        switch (_bytesPerSample)
        {
            case 2:
                return (short)(s[0] | (s[1] << 8)) / 32768f;
            case 3:
                int v24 = (s[0] << 8) | (s[1] << 16) | (s[2] << 24);
                return (v24 >> 8) / 8388608f;
            default:
                if (_isFloat) return BitConverter.ToSingle(s);
                return BitConverter.ToInt32(s) / 2147483648f;
        }
    }
}
