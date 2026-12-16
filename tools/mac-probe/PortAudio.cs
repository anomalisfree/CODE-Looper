using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CodeLooper.MacProbe;

/// <summary>The few PortAudio calls the check needs (libportaudio, CoreAudio on macOS). Types follow portaudio.h on LP64.</summary>
internal static unsafe class Pa
{
    private const string Lib = "portaudio";

    public const nuint Float32 = 0x1;
    public const nuint ClipOff = 0x1;
    public const nuint FramesUnspecified = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceInfo
    {
        public int StructVersion;
        public IntPtr Name;
        public int HostApi;
        public int MaxInputChannels;
        public int MaxOutputChannels;
        public double DefaultLowInputLatency;
        public double DefaultLowOutputLatency;
        public double DefaultHighInputLatency;
        public double DefaultHighOutputLatency;
        public double DefaultSampleRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HostApiInfo
    {
        public int StructVersion;
        public int Type;
        public IntPtr Name;
        public int DeviceCount;
        public int DefaultInputDevice;
        public int DefaultOutputDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StreamParameters
    {
        public int Device;
        public int ChannelCount;
        public nuint SampleFormat;
        public double SuggestedLatency;
        public IntPtr HostApiSpecificStreamInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StreamInfo
    {
        public int StructVersion;
        public double InputLatency;
        public double OutputLatency;
        public double SampleRate;
    }

    [DllImport(Lib)] public static extern int Pa_Initialize();
    [DllImport(Lib)] public static extern int Pa_Terminate();
    [DllImport(Lib)] public static extern IntPtr Pa_GetVersionText();
    [DllImport(Lib)] public static extern IntPtr Pa_GetErrorText(int error);
    [DllImport(Lib)] public static extern int Pa_GetDeviceCount();
    [DllImport(Lib)] public static extern DeviceInfo* Pa_GetDeviceInfo(int device);
    [DllImport(Lib)] public static extern HostApiInfo* Pa_GetHostApiInfo(int hostApi);
    [DllImport(Lib)] public static extern int Pa_IsFormatSupported(StreamParameters* input, StreamParameters* output, double sampleRate);

    [DllImport(Lib)]
    public static extern int Pa_OpenStream(out IntPtr stream, StreamParameters* input, StreamParameters* output, double sampleRate,
        nuint framesPerBuffer, nuint flags, delegate* unmanaged[Cdecl]<void*, void*, nuint, void*, nuint, void*, int> callback,
        void* userData);

    [DllImport(Lib)] public static extern int Pa_StartStream(IntPtr stream);
    [DllImport(Lib)] public static extern int Pa_StopStream(IntPtr stream);
    [DllImport(Lib)] public static extern int Pa_CloseStream(IntPtr stream);
    [DllImport(Lib)] public static extern StreamInfo* Pa_GetStreamInfo(IntPtr stream);

    public static string Text(IntPtr utf8) => Marshal.PtrToStringUTF8(utf8) ?? "";
    public static string Error(int code) => $"{Text(Pa_GetErrorText(code))} ({code})";
}

/// <summary>
/// The audio callback's state. One duplex stream: while recording the input is kept and the output is silent; while
/// playing the recording goes to the output. Nothing else is ever sent to the amp.
/// </summary>
internal static unsafe class Duplex
{
    public const int Idle = 0, Recording = 1, Playing = 2;

    public static float[] Take = [];
    public static int InChannels, OutChannels, TakeFrames, RecordPos, PlayPos;
    public static volatile int Phase;

    public static long Callbacks, MinFrames = long.MaxValue, MaxFrames, LastTicks, MaxGapTicks;
    public static long InputUnderflows, InputOverflows, OutputUnderflows, OutputOverflows;
    private static float _meter;

    /// <summary>The loudest sample since the last call.</summary>
    public static float TakeMeter() => Interlocked.Exchange(ref _meter, 0f);

    public static void ResetCounters()
    {
        Callbacks = 0; MinFrames = long.MaxValue; MaxFrames = 0; LastTicks = 0; MaxGapTicks = 0;
        InputUnderflows = InputOverflows = OutputUnderflows = OutputOverflows = 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static int Callback(void* input, void* output, nuint frameCount, void* timeInfo, nuint status, void* userData)
    {
        long now = Stopwatch.GetTimestamp();
        if (LastTicks != 0 && now - LastTicks > MaxGapTicks) MaxGapTicks = now - LastTicks;
        LastTicks = now;
        Callbacks++;
        long frames = (long)frameCount;
        if (frames < MinFrames) MinFrames = frames;
        if (frames > MaxFrames) MaxFrames = frames;
        if ((status & 0x1) != 0) InputUnderflows++;
        if ((status & 0x2) != 0) InputOverflows++;
        if ((status & 0x4) != 0) OutputUnderflows++;
        if ((status & 0x8) != 0) OutputOverflows++;

        var inp = (float*)input;
        if (inp != null)
        {
            float peak = 0;
            int n = (int)frames * InChannels;
            for (int i = 0; i < n; i++)
            {
                float a = Math.Abs(inp[i]);
                if (a > peak) peak = a;
            }
            if (peak > _meter) _meter = peak;
            if (Phase == Recording)
            {
                int room = Math.Min((int)frames, TakeFrames - RecordPos);
                new ReadOnlySpan<float>(inp, room * InChannels).CopyTo(Take.AsSpan(RecordPos * InChannels));
                RecordPos += room;
                if (RecordPos >= TakeFrames) Phase = Idle;
            }
        }

        var outp = (float*)output;
        if (outp != null)
        {
            int n = (int)frames * OutChannels;
            if (Phase == Playing)
            {
                for (int f = 0; f < frames; f++)
                {
                    int src = PlayPos + f;
                    for (int c = 0; c < OutChannels; c++)
                        outp[f * OutChannels + c] = src < TakeFrames ? Take[src * InChannels + Math.Min(c, InChannels - 1)] : 0f;
                }
                PlayPos += (int)frames;
                if (PlayPos >= TakeFrames) Phase = Idle;
            }
            else
            {
                new Span<float>(outp, n).Clear();
            }
        }
        return 0; // paContinue
    }
}
