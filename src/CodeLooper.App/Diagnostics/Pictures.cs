using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodeLooper.Audio;
using CodeLooper.Settings;

namespace CodeLooper.App.Diagnostics;

/// <summary>Shared helpers of the developer runs: sandbox settings, rendering to PNG, finding elements.</summary>
internal static class Pictures
{
    /// <summary>
    /// The settings of a first start in <paramref name="language"/>, on the Windows default audio devices rather than
    /// the CODE, so a developer run never competes with a looper that is playing through the amp.
    /// </summary>
    public static AppSettings Sandbox(string language)
    {
        static string? DefaultId(Func<IReadOnlyList<AudioDeviceInfo>> list)
        {
            try { return list().FirstOrDefault(d => d.IsDefault)?.Id; }
            catch { return null; }
        }
        var settings = AppSettings.Fresh();
        settings.Language = language;
        settings.CaptureDeviceId = DefaultId(AudioDevices.Capture);
        settings.RenderDeviceId = DefaultId(AudioDevices.Render);
        return settings;
    }

    /// <summary>The client area of <paramref name="window"/> at the screen's scale.</summary>
    public static void SaveWindow(Window window, string path)
    {
        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(window);
        var size = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["BgBrush"], null, size);
            dc.DrawRectangle(new VisualBrush(content), null, size);
        }
        SavePng(visual, size.Size, dpi.DpiScaleX, path);
    }

    /// <summary>Renders <paramref name="visual"/> (<paramref name="size"/> in WPF units) at <paramref name="scale"/> pixels per unit.</summary>
    public static void SavePng(Visual visual, Size size, double scale, string path)
    {
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale),
                                         96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    /// <summary><c>shots/en.png</c> + <c>timing</c> = <c>shots/en-timing.png</c>.</summary>
    public static string Sibling(string path, string suffix) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $"{Path.GetFileNameWithoutExtension(path)}-{suffix}.png");

    public static IEnumerable<T> FindVisuals<T>(DependencyObject root) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var d in FindVisuals<T>(child)) yield return d;
        }
    }
}
