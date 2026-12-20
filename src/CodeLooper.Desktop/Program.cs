using Avalonia;
using Avalonia.Headless;

namespace CodeLooper.Desktop;

internal static class Program
{
    /// <summary>
    /// <code>
    /// CodeLooper.Desktop [--lang en]
    /// CodeLooper.Desktop --snapshot shots/en.png [--lang en] [--scale 2] [--demo] [--amp] …   (Diagnostics/Snapshots.cs)
    /// CodeLooper.Desktop --snapshot-editor shots/editor.png [--lang en] [--scale 2]
    /// CodeLooper.Desktop --guide shots/guide/en [--lang en] [--scale 1.5]                     (Diagnostics/GuidePictures.cs)
    /// </code>
    /// </summary>
    [STAThread]
    public static int Main(string[] args) =>
        (IsDeveloperRun(args) ? BuildHeadlessApp() : BuildAvaloniaApp()).StartWithClassicDesktopLifetime(args);

    /// <summary>The developer runs draw without a screen and exit.</summary>
    public static bool IsDeveloperRun(string[] args) =>
        args.Contains("--snapshot") || args.Contains("--snapshot-editor") || args.Contains("--guide");

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    /// <summary>
    /// The app drawn by Skia, as on the screen, but without a screen: for the pictures of the developer runs, which
    /// then work anywhere (a remote shell, a build machine) and never open a window.
    /// </summary>
    public static AppBuilder BuildHeadlessApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .LogToTrace();
}
