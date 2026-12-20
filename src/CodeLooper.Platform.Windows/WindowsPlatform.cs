using System.Runtime.InteropServices;
using CodeLooper.Audio;
using CodeLooper.Midi;

namespace CodeLooper;

/// <summary>Windows: WASAPI audio (<see cref="WasapiDuplex"/>) and WinMM MIDI (<see cref="WindowsMidiPorts"/>).</summary>
public sealed class WindowsPlatform : IPlatform
{
    public IMidiPorts Midi { get; } = new WindowsMidiPorts();

    public IAudioDuplex OpenAudio(AudioOptions options) => new WasapiDuplex(options);

    public IReadOnlyList<AudioDeviceInfo> CaptureDevices() => AudioDevices.Capture();

    public IReadOnlyList<AudioDeviceInfo> RenderDevices() => AudioDevices.Render();

    public bool HasExclusiveMode => true;

    /// <summary>The display (and so the system) required for the calling thread, until disposed on that thread.</summary>
    public IDisposable? KeepScreenOn(string reason) =>
        SetThreadExecutionState(EsContinuous | EsSystemRequired | EsDisplayRequired) != 0 ? new ScreenOn() : null;

    /// <summary>The tick count runs on while Windows sleeps, the unbiased interrupt time does not.</summary>
    public TimeSpan? TimeAsleep()
    {
        if (!QueryUnbiasedInterruptTime(out ulong awake)) return null;
        var slept = TimeSpan.FromMilliseconds(GetTickCount64()) - TimeSpan.FromTicks((long)awake);
        return slept > TimeSpan.Zero ? slept : TimeSpan.Zero;
    }

    private const uint EsContinuous = 0x80000000, EsSystemRequired = 0x1, EsDisplayRequired = 0x2;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryUnbiasedInterruptTime(out ulong time);

    private sealed class ScreenOn : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) SetThreadExecutionState(EsContinuous);
        }
    }
}
