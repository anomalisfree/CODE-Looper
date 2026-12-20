using System.Runtime.InteropServices;

namespace CodeLooper.Mac;

/// <summary>
/// The Mac's word that it is about to sleep (the lid closed, the Apple menu, an idle sleep): IOKit's system power
/// notifications, on a thread of its own with its own run loop (Avalonia's is not needed). The sleep waits until the
/// handler returns, then the notice lets it go; a request that only asks whether the Mac may sleep is always allowed.
/// </summary>
internal sealed unsafe class MacSleepNotice : IDisposable
{
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint CanSystemSleep = 0xE0000270;   // kIOMessageCanSystemSleep: may be refused, never is here
    private const uint SystemWillSleep = 0xE0000280;  // kIOMessageSystemWillSleep: it will

    [DllImport(IOKit)]
    private static extern uint IORegisterForSystemPower(IntPtr refcon, out IntPtr notifyPort,
        delegate* unmanaged<IntPtr, uint, uint, IntPtr, void> callback, out uint notifier);

    [DllImport(IOKit)]
    private static extern int IOAllowPowerChange(uint kernelPort, IntPtr notificationId);

    [DllImport(IOKit)]
    private static extern int IODeregisterForSystemPower(ref uint notifier);

    [DllImport(IOKit)]
    private static extern int IOServiceClose(uint connect);

    [DllImport(IOKit)]
    private static extern IntPtr IONotificationPortGetRunLoopSource(IntPtr notifyPort);

    [DllImport(IOKit)]
    private static extern void IONotificationPortDestroy(IntPtr notifyPort);

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFRunLoopGetCurrent();

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopAddSource(IntPtr runLoop, IntPtr source, IntPtr mode);

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopRun();

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopStop(IntPtr runLoop);

    private readonly Action _willSleep;
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private GCHandle _self;
    private uint _rootPort;
    private IntPtr _runLoop;
    private int _disposed;

    private MacSleepNotice(Action willSleep)
    {
        _willSleep = willSleep;
        _self = GCHandle.Alloc(this);
        _thread = new Thread(Run) { IsBackground = true, Name = "CODE Looper sleep notice" };
    }

    /// <summary>How many times the Mac said it would sleep (the tests read it).</summary>
    internal int Notices { get; private set; }

    /// <summary>The thread is still there, waiting for the Mac's word.</summary>
    internal bool Listening => _thread.IsAlive;

    /// <summary>Starts listening; null when IOKit refuses.</summary>
    public static MacSleepNotice? Start(Action willSleep)
    {
        var notice = new MacSleepNotice(willSleep);
        notice._thread.Start();
        notice._ready.Wait(TimeSpan.FromSeconds(5));
        if (notice._rootPort != 0) return notice;
        notice.Dispose();
        return null;
    }

    private void Run()
    {
        IntPtr port = IntPtr.Zero;
        uint notifier = 0;
        try
        {
            _rootPort = IORegisterForSystemPower(GCHandle.ToIntPtr(_self), out port, &OnPower, out notifier);
            if (_rootPort == 0) return;
            _runLoop = CFRunLoopGetCurrent();
            CFRunLoopAddSource(_runLoop, IONotificationPortGetRunLoopSource(port), DefaultMode());
            _ready.Set();
            CFRunLoopRun(); // until Dispose stops it
        }
        catch
        {
            _rootPort = 0;
        }
        finally
        {
            _ready.Set();
            if (notifier != 0) IODeregisterForSystemPower(ref notifier);
            if (_rootPort != 0) IOServiceClose(_rootPort);
            if (port != IntPtr.Zero) IONotificationPortDestroy(port);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnPower(IntPtr refcon, uint service, uint message, IntPtr argument)
    {
        if (GCHandle.FromIntPtr(refcon).Target is not MacSleepNotice self) return;
        if (message is not (CanSystemSleep or SystemWillSleep)) return;
        try
        {
            if (message == SystemWillSleep)
            {
                self.Notices++;
                self._willSleep();
            }
        }
        catch
        {
            // the Mac must be let go whatever the handler did, or it waits half a minute
        }
        finally
        {
            IOAllowPowerChange(self._rootPort, argument);
        }
    }

    /// <summary>The run loop's default mode: a constant CoreFoundation exports.</summary>
    private static IntPtr DefaultMode()
    {
        IntPtr library = NativeLibrary.Load(CoreFoundation);
        return Marshal.ReadIntPtr(NativeLibrary.GetExport(library, "kCFRunLoopDefaultMode"));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        if (_runLoop != IntPtr.Zero) CFRunLoopStop(_runLoop);
        if (_thread.IsAlive && !_thread.Join(TimeSpan.FromSeconds(2))) return; // leave the handle: the thread may still call
        _self.Free();
        _ready.Dispose();
    }
}
