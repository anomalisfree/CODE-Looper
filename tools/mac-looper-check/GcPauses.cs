using System.Diagnostics.Tracing;

namespace MacLooperCheck;

/// <summary>
/// Every pause of the garbage collector in this process (from the runtime's events: threads suspended until they are
/// let go again), the length a real-time thread that runs managed code is held at most.
/// </summary>
internal sealed class GcPauses : EventListener
{
    public static readonly double[] Limits = [1, 2, 3, 5, 10, 20];

    private readonly Lock _lock = new();
    private readonly List<(DateTime At, double Ms)> _log = [];
    private DateTime _suspended;

    public readonly record struct Totals(int Count, double TotalMs, double MaxMs, int[] Over, int LogLength, GcPauses Source)
    {
        /// <summary>The longest pause after <paramref name="before"/> was taken.</summary>
        public double MaxSince(Totals before) => Source.MaxOf(before.LogLength, LogLength);

        public string Histogram()
        {
            var over = Over;
            return string.Join(", ", Limits.Select((limit, i) => $"дольше {limit:0} мс: {over[i]}"));
        }
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Informational, (EventKeywords)1);   // the GC keyword
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventName is null) return;
        if (e.EventName.StartsWith("GCSuspendEEBegin", StringComparison.Ordinal))
        {
            _suspended = e.TimeStamp.ToUniversalTime();
        }
        else if (e.EventName.StartsWith("GCRestartEEEnd", StringComparison.Ordinal) && _suspended != default)
        {
            double ms = (e.TimeStamp.ToUniversalTime() - _suspended).TotalMilliseconds;
            lock (_lock) _log.Add((_suspended, ms));
            _suspended = default;
        }
    }

    public Totals Snapshot()
    {
        lock (_lock)
        {
            var over = new int[Limits.Length];
            double total = 0, max = 0;
            foreach (var (_, ms) in _log)
            {
                total += ms;
                max = Math.Max(max, ms);
                for (int i = 0; i < Limits.Length; i++)
                    if (ms > Limits[i]) over[i]++;
            }
            return new Totals(_log.Count, total, max, over, _log.Count, this);
        }
    }

    /// <summary>The pauses of the last <paramref name="span"/>, for a line about a dropout.</summary>
    public string Recent(TimeSpan span)
    {
        var from = DateTime.UtcNow - span;
        lock (_lock)
        {
            var recent = _log.Where(p => p.At >= from).Select(p => p.Ms).ToList();
            return recent.Count == 0 ? "нет" : $"{recent.Count}, самая долгая {recent.Max():0.00} мс";
        }
    }

    private double MaxOf(int from, int to)
    {
        lock (_lock)
        {
            double max = 0;
            for (int i = from; i < to && i < _log.Count; i++) max = Math.Max(max, _log[i].Ms);
            return max;
        }
    }
}
