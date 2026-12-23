// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Grt.App;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(TestAppBuilder))]

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .AfterSetup(_ =>   // runs on the test thread, once per test
        {
            UseThisDispatcher();
            Grt.App.Views.KeptWindowSize.Enabled = false;   // no test's window size reaches the next test; KeptWindowSizeTests turn it on
        });

    /// <summary>Makes awaits on the test thread come back through this test's dispatcher. Each headless test gets a
    /// new dispatcher, but the thread can still hold the previous test's context (Avalonia keeps any context of the
    /// same priority), so awaits would post to a dispatcher no one runs.</summary>
    public static void UseThisDispatcher() =>
        SynchronizationContext.SetSynchronizationContext(
            new AvaloniaSynchronizationContext(Dispatcher.UIThread, DispatcherPriority.Normal));
}
