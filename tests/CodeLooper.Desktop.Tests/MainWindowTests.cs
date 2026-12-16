using System.Buffers.Binary;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using CodeLooper.Desktop.Diagnostics;
using CodeLooper.Desktop.ViewModels;
using CodeLooper.Desktop.Views;
using CodeLooper.Localization;
using CodeLooper.Settings;

namespace CodeLooper.Desktop.Tests;

/// <summary>The main window drawn without a screen, on fake devices and sandbox settings (nothing is saved).</summary>
public sealed class MainWindowTests : IDisposable
{
    private readonly string _language = L.Language;

    public void Dispose() => L.SetLanguage(_language);

    public static TheoryData<string> Languages => [.. L.Languages.Select(l => l.Code)];

    private static (MainWindow Window, MainViewModel Vm, FakePlatform Platform) Open(string language)
    {
        L.SetLanguage(language);
        var settings = AppSettings.Fresh();
        settings.Language = language;
        var platform = new FakePlatform();
        var vm = new MainViewModel(platform, new AvaloniaUi(), settings);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        vm.Start();
        window.UpdateLayout();
        return (window, vm, platform);
    }

    private static T Find<T>(Window window, string automationId) where T : Avalonia.Controls.Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => AutomationProperties.GetAutomationId(c) == automationId);

    private static Rect InWindow(Window window, Visual visual) =>
        new(visual.TranslatePoint(default, window) ?? default, visual.Bounds.Size);

    [AvaloniaFact]
    public void Status_shows_the_audio_and_the_amp()
    {
        var (window, vm, platform) = Open("en");
        Assert.True(platform.Audio?.IsRunning);
        Assert.Equal(StatusLevel.Ok, vm.AudioLevel);
        Assert.Contains("48", vm.AudioStatus);
        Assert.Contains("Test input", vm.AudioDetails);
        // a sandbox run leaves the amp alone
        Assert.Equal(StatusLevel.Error, vm.AmpLevel);
        Assert.Equal(L.T("code.notConnected"), vm.AmpStatus);

        platform.Audio!.Underruns = 1;
        vm.Tick();
        Thread.Sleep(600);
        vm.Tick();
        Assert.Equal(StatusLevel.Warning, vm.AudioLevel);
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void Texts_follow_the_language()
    {
        var (window, vm, _) = Open("en");
        var language = Find<ComboBox>(window, "Language");
        Assert.Equal(L.Languages.Count, language.ItemCount);
        Assert.Equal(L.T("main.languageTip"), ToolTip.GetTip(language));
        string englishTip = L.T("main.languageTip"), englishAmp = vm.AmpStatus;

        vm.SelectedLanguage = L.Languages.Single(l => l.Code == "ru");
        Assert.Equal("ru", L.Language);
        Assert.NotEqual(englishTip, ToolTip.GetTip(language));
        Assert.Equal(L.T("main.languageTip"), ToolTip.GetTip(language));
        Assert.NotEqual(englishAmp, vm.AmpStatus);
        Assert.Equal(L.T("code.notConnected"), vm.AmpStatus);
        window.Close();
        vm.Dispose();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Languages))]
    public void Header_fits_in_every_language(string code)
    {
        var (window, vm, _) = Open(code);
        var status = Find<StackPanel>(window, "Status");
        var language = Find<ComboBox>(window, "Language");
        Assert.True(InWindow(window, status).Right <= InWindow(window, language).Left,
                    $"{code}: the status runs into the language list");
        foreach (var text in status.GetVisualDescendants().OfType<TextBlock>())
        {
            var whole = new TextBlock { Text = text.Text, FontSize = text.FontSize, FontFamily = text.FontFamily, FontWeight = text.FontWeight };
            whole.Measure(Size.Infinity);
            Assert.True(whole.DesiredSize.Width <= text.Bounds.Width + 0.5, $"{code}: «{text.Text}» is cut");
        }
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void Pictures_show_the_whole_window_on_the_theme_background()
    {
        var (window, vm, _) = Open("en");
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using (var pixels = frame.Lock())
        {
            uint corner = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address);
            Assert.Equal(0x111111u, corner & 0xFFFFFFu);   // the theme's background, in either byte order
        }

        string path = Path.Combine(Path.GetTempPath(), $"codelooper-{Guid.NewGuid():N}.png");
        try
        {
            Snapshots.Save(window.Picture, path, 2);
            byte[] png = File.ReadAllBytes(path);
            Assert.Equal(1440 * 2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
            Assert.Equal(920 * 2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        }
        finally
        {
            File.Delete(path);
        }
        window.Close();
        vm.Dispose();
    }
}
