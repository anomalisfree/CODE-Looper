using System.Text;
using Avalonia.Headless.XUnit;
using CodeLooper.Audio;
using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Localization;

namespace CodeLooper.Desktop.Tests;

/// <summary>
/// The guide's pictures (<c>--guide</c>): every part the guide numbers is found in every language, and the pictures
/// are written. They run here on the test's fake devices; the app's run shows the CODE in the settings and opens no
/// MIDI port at all (<see cref="GuidePlatform"/>).
/// </summary>
public sealed class GuidePicturesTests : IDisposable
{
    private readonly string _language = L.Language;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"codelooper-guide-{Guid.NewGuid():N}");

    public void Dispose()
    {
        L.SetLanguage(_language);
        try { Directory.Delete(_folder, recursive: true); } catch { /* none made */ }
    }

    public static TheoryData<string> Languages => [.. L.Languages.Select(l => l.Code)];

    private static readonly string[] Pictures =
        ["main", "track", "transport", "amp", "footswitch", "timing", "tuner", "settings", "calibration", "editor"];

    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void Every_numbered_part_is_found_and_every_picture_written(string code)
    {
        using var looper = new Looper(code);
        looper.Window.Width = 1440;
        looper.Window.Height = 920;
        GuidePictures.Prepare(looper.Vm);
        looper.Run(20);

        var report = new StringBuilder();
        var run = GuidePictures.TakeAllAsync(looper.Vm, looper.Window, _folder, 1, report, _ =>
        {
            looper.Run();
            return Task.CompletedTask;
        });
        Assert.True(run.IsCompleted);
        run.GetAwaiter().GetResult();

        string text = report.ToString();
        Assert.DoesNotContain("none of", text);
        Assert.DoesNotContain("no element", text);
        foreach (var (name, callouts) in new[] { ("main", 9), ("track", 7), ("transport", 12), ("amp", 8), ("footswitch", 3),
                                                 ("timing", 3), ("tuner", 7), ("editor", 9) })
            Assert.Matches($@"(?m)^{name}: \d+×\d+, {callouts} callouts\r?$", text); // AppendLine ends lines with \r\n on Windows
        foreach (var name in Pictures)
            Assert.True(new FileInfo(Path.Combine(_folder, name + ".png")) is { Exists: true, Length: > 10_000 }, $"{code}: {name}.png");
        Assert.DoesNotContain(looper.Window.OwnedWindows, w => w.IsVisible); // the dialogs and the editor closed again
    }

    [Fact]
    public void The_guide_shows_the_CODE_and_opens_no_MIDI_port()
    {
        var system = new FakePlatform();
        var guide = new GuidePlatform(system);
        Assert.Equal(["CODE"], guide.CaptureDevices().Select(d => d.Name));
        Assert.Equal(["CODE"], guide.RenderDevices().Select(d => d.Name));
        Assert.Equal(["CODE"], guide.Midi.Inputs());
        Assert.Throws<InvalidOperationException>(() => guide.Midi.OpenInput(0));
        Assert.Throws<InvalidOperationException>(() => guide.Midi.OpenOutput(0));
        using var audio = guide.OpenAudio(new AudioOptions());     // the loops play on the system's devices
        Assert.Same(system.Audio, audio);
    }
}
