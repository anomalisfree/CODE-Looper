using System.Runtime.InteropServices;

namespace CodeLooper.Mac;

/// <summary>
/// The Mac's power: an IOKit assertion that keeps the display on (as a video player holds it; <c>pmset -g assertions</c>
/// lists it), and the time asleep from two clocks: <c>CLOCK_MONOTONIC_RAW</c> runs on while the Mac sleeps,
/// <c>CLOCK_UPTIME_RAW</c> stands still (as <see cref="System.Diagnostics.Stopwatch"/> does there).
/// </summary>
internal static class MacPower
{
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;          // kCFStringEncodingUTF8
    private const uint AssertionLevelOn = 255;      // kIOPMAssertionLevelOn
    private const string NoDisplaySleep = "PreventUserIdleDisplaySleep";
    private const int ClockMonotonicRaw = 4, ClockUptimeRaw = 8;

    [DllImport(IOKit)]
    private static extern int IOPMAssertionCreateWithName(IntPtr type, uint level, IntPtr name, out uint id);

    [DllImport(IOKit)]
    private static extern int IOPMAssertionRelease(uint id);

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr value);

    [DllImport("libc")]
    private static extern ulong clock_gettime_nsec_np(int clock);

    public static IDisposable? KeepScreenOn(string reason)
    {
        IntPtr type = CFStringCreateWithCString(IntPtr.Zero, NoDisplaySleep, Utf8);
        IntPtr name = CFStringCreateWithCString(IntPtr.Zero, reason, Utf8);
        try
        {
            if (type == IntPtr.Zero || name == IntPtr.Zero) return null;
            return IOPMAssertionCreateWithName(type, AssertionLevelOn, name, out uint id) == 0 ? new Assertion(id) : null;
        }
        finally
        {
            if (type != IntPtr.Zero) CFRelease(type);
            if (name != IntPtr.Zero) CFRelease(name);
        }
    }

    public static TimeSpan TimeAsleep()
    {
        ulong running = clock_gettime_nsec_np(ClockMonotonicRaw), awake = clock_gettime_nsec_np(ClockUptimeRaw);
        return running > awake ? TimeSpan.FromTicks((long)((running - awake) / 100)) : TimeSpan.Zero;
    }

    private sealed class Assertion(uint id) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) IOPMAssertionRelease(id);
        }
    }
}
