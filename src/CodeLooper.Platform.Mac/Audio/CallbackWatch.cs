using System.Diagnostics;

namespace CodeLooper.Mac.Audio;

/// <summary>
/// Notices a stream that stopped calling back. On the Mac a lost device does not end the PortAudio stream with an
/// error: when the CODE is unplugged or switched off, or the Mac sleeps, the callbacks just stop (after a sleep they
/// did not come back in the measurements, with the amp still connected). Fed the callback count every few hundred
/// milliseconds, it reports the stream as stalled once the count has stood still for longer than
/// <see cref="Limit"/>: a second, or ten buffers when they are longer. The clock is the uptime clock that
/// <see cref="Stopwatch"/> reads on the Mac, which stands still while the Mac sleeps, so the time asleep never
/// counts, only the time awake after it.
/// </summary>
internal sealed class CallbackWatch(int bufferFrames, int sampleRate)
{
    private long _count = -1;
    private long _since;

    /// <summary>How long the callbacks may stand still, in <see cref="Stopwatch"/> ticks.</summary>
    public long Limit { get; } = Math.Max(Stopwatch.Frequency, 10L * bufferFrames * Stopwatch.Frequency / sampleRate);

    /// <summary>Takes the callback count at <paramref name="now"/>; true once it has not moved for longer than
    /// <see cref="Limit"/> (the first call only starts the watch).</summary>
    public bool Stalled(long callbacks, long now)
    {
        if (callbacks != _count)
        {
            _count = callbacks;
            _since = now;
            return false;
        }
        return now - _since > Limit;
    }
}
