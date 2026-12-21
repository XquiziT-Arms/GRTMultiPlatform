// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;

namespace Grt.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (SelfTest.TryGetArgs(args, out var rest))
        {
            SelfTest.AttachParentConsole();
            return SelfTest.Run(rest, AppContext.BaseDirectory, Console.Out, SelfTest.HeadlessPdfPages);
        }
        // a second start hands its files to the running app and ends; a start with options runs on its own
        var single = SingleInstance.ForArgs(args, AppContext.BaseDirectory);
        if (single is { First: false })
        {
            var handedOver = single.TrySend(AppArgs.Parse(args, AppContext.BaseDirectory).Files);
            single.Dispose();
            if (handedOver) return 0;
            single = null;   // the first one can't be reached: start as before
        }
        SingleInstance.Current = single;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => ApplyCommonOptions(AppBuilder.Configure<App>().UsePlatformDetect());

    /// <summary>Options shared by the real app and the headless selftest renderer, so they can't drift apart.</summary>
    internal static AppBuilder ApplyCommonOptions(AppBuilder b) => b
        .WithInterFont()
        .LogToTrace();
}
