using Avalonia;
using Avalonia.Headless;
using CodeLooper.Desktop.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
// The interface language is one for the whole process (CodeLooper.Localization.L).
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CodeLooper.Desktop.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => Program.BuildHeadlessApp();
}
