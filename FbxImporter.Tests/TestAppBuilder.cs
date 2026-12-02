using System.Reactive.Concurrency;
using Avalonia;
using Avalonia.Headless;
using Avalonia.ReactiveUI;
using ReactiveUI;

[assembly: AvaloniaTestApplication(typeof(FbxImporter.Tests.TestAppBuilder))]

namespace FbxImporter.Tests;

/// <summary>
/// The app as Program.cs builds it, on Avalonia's headless platform: windows are built, laid out and sent events, but
/// nothing shows. Used by the [AvaloniaFact] tests.
/// </summary>
public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        // UseReactiveUI makes Avalonia's dispatcher ReactiveUI's main-thread scheduler for the whole test process. The
        // other tests never run on that dispatcher, so the scheduler they had before is put back.
        IScheduler before = RxApp.MainThreadScheduler;
        return AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions())
            .UseReactiveUI()
            .AfterSetup(_ => RxApp.MainThreadScheduler = before);
    }
}
