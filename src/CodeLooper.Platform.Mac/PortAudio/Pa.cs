using System.Runtime.InteropServices;

namespace CodeLooper.Mac.PortAudio;

/// <summary>The PortAudio calls the Mac driver needs (libportaudio over CoreAudio). Types follow portaudio.h on LP64.</summary>
internal static unsafe class Pa
{
    private const string Lib = "portaudio";

    public const nuint Float32 = 0x1;
    public const nuint ClipOff = 0x1;

    // PaStreamCallbackResult
    public const int Continue = 0;
    public const int Abort = 2;

    // PaStreamCallbackFlags
    public const nuint InputUnderflow = 0x1;
    public const nuint InputOverflow = 0x2;
    public const nuint OutputUnderflow = 0x4;
    public const nuint OutputOverflow = 0x8;

    public const int NoDevice = -1;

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

    /// <summary>Times in seconds on the stream's clock (<c>Pa_GetStreamTime</c>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CallbackTimeInfo
    {
        public double InputBufferAdcTime;
        public double CurrentTime;
        public double OutputBufferDacTime;
    }

    [DllImport(Lib)] public static extern int Pa_Initialize();
    [DllImport(Lib)] public static extern int Pa_Terminate();
    [DllImport(Lib)] public static extern IntPtr Pa_GetErrorText(int error);
    [DllImport(Lib)] public static extern int Pa_GetDeviceCount();
    [DllImport(Lib)] public static extern int Pa_GetDefaultInputDevice();
    [DllImport(Lib)] public static extern int Pa_GetDefaultOutputDevice();
    [DllImport(Lib)] public static extern DeviceInfo* Pa_GetDeviceInfo(int device);

    [DllImport(Lib)]
    public static extern int Pa_OpenStream(out IntPtr stream, StreamParameters* input, StreamParameters* output, double sampleRate,
        nuint framesPerBuffer, nuint flags,
        delegate* unmanaged[Cdecl]<void*, void*, nuint, CallbackTimeInfo*, nuint, void*, int> callback, void* userData);

    [DllImport(Lib)] public static extern int Pa_StartStream(IntPtr stream);
    [DllImport(Lib)] public static extern int Pa_StopStream(IntPtr stream);
    [DllImport(Lib)] public static extern int Pa_CloseStream(IntPtr stream);
    [DllImport(Lib)] public static extern StreamInfo* Pa_GetStreamInfo(IntPtr stream);
    [DllImport(Lib)] public static extern double Pa_GetStreamCpuLoad(IntPtr stream);

    public static string Text(IntPtr utf8) => Marshal.PtrToStringUTF8(utf8) ?? "";
    public static string Error(int code) => $"{Text(Pa_GetErrorText(code))} ({code})";

    public static void Check(int code, string what)
    {
        if (code < 0) throw new InvalidOperationException($"{what}: {Error(code)}");
    }
}
