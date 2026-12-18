namespace CodeLooper.Desktop.ViewModels;

/// <summary>
/// Notices that the computer slept, from the platform's time asleep (<see cref="IPlatform.TimeAsleep"/>), which only
/// sleep moves: setting the clock does not look like sleep here.
/// </summary>
internal sealed class SleepWatch(Func<TimeSpan?> timeAsleep)
{
    /// <summary>Shorter naps are not counted (the clocks' rounding, a moment of the lid).</summary>
    public static readonly TimeSpan Least = TimeSpan.FromSeconds(2);

    private TimeSpan? _last = timeAsleep();

    /// <summary>How long the computer slept since the last check, when it did.</summary>
    public TimeSpan? Check()
    {
        var now = timeAsleep();
        var last = _last;
        _last = now;
        if (now is null || last is null) return null;
        var slept = now.Value - last.Value;
        return slept >= Least ? slept : null;
    }
}
