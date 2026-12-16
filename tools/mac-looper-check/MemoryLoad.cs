using System.Diagnostics;

namespace MacLooperCheck;

/// <summary>
/// Work for the garbage collector on a thread of its own: short-lived texts and lists at a set rate in MB/s (as the
/// window's per-frame updates and the log); a long-lived graph of 200,000 small objects with references, of which a
/// set number per second is replaced (as view models, presets and the session change); mid-sized buffers that live
/// a while, one for every 50 replaced objects (they reach the oldest generation and die there); and after every 64 MB
/// a large array (as a copy of a take for the analysis).
/// </summary>
internal static class MemoryLoad
{
    private sealed class Node(string name, Node? next)
    {
        public string Name { get; } = name;
        public Node? Next { get; } = next;
        public int[] Values { get; } = new int[8];
    }

    public static Thread Start(double megabytesPerSecond, double replacedPerSecond, CancellationToken stop)
    {
        var thread = new Thread(() => Run(megabytesPerSecond * 1e6, replacedPerSecond, stop)) { IsBackground = true, Name = "memory load" };
        thread.Start();
        return thread;
    }

    private static void Run(double bytesPerSecond, double replacedPerSecond, CancellationToken stop)
    {
        var random = new Random(1);
        var graph = new Node?[200_000];
        for (int i = 0; i < graph.Length; i++) graph[i] = new Node($"node {i}", i > 0 ? graph[random.Next(i)] : null);
        var buffers = new byte[1024][];
        for (int i = 0; i < buffers.Length; i++) buffers[i] = new byte[random.Next(1, 64) * 1024];
        long replaced = 0;
        float[]? large = null;
        long round = 0, nextLarge = 64_000_000;
        long first = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        while (!stop.IsCancellationRequested)
        {
            for (int i = 0; i < 50; i++)
            {
                var text = $"{round}:{i} {random.Next()}";
                var list = new List<string>(8) { text, text.ToUpperInvariant() };
                GC.KeepAlive(list);
            }
            for (; replaced < replacedPerSecond * clock.Elapsed.TotalSeconds; replaced++)
            {
                graph[random.Next(graph.Length)] = new Node($"node {round}.{replaced}", graph[random.Next(graph.Length)]);
                if (replaced % 50 == 0) buffers[random.Next(buffers.Length)] = new byte[random.Next(1, 64) * 1024];
            }
            round++;

            long allocated = GC.GetAllocatedBytesForCurrentThread() - first;
            if (allocated > nextLarge)
            {
                large = new float[48_000 * 8];   // 8 s of a take: 1.5 MB, the large object heap
                nextLarge += 64_000_000;
            }
            double ahead = allocated / bytesPerSecond - clock.Elapsed.TotalSeconds;
            if (ahead > 0.001) Thread.Sleep(TimeSpan.FromSeconds(ahead));
        }
        GC.KeepAlive(graph);
        GC.KeepAlive(buffers);
        GC.KeepAlive(large);
    }
}
