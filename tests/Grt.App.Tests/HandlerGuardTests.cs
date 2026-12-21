// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

public class HandlerGuardTests
{
    /// <summary>An async handler's exception is shown over the window instead of escaping (an async void that
    /// throws ends the app).</summary>
    [AvaloniaFact]
    public void Exception_IsShownOverTheWindow_NotThrown()
    {
        var w = new Window();
        w.Show();
        var run = HandlerGuard.RunAsync(w, () => throw new IOException("disk gone"));
        Dispatcher.UIThread.RunJobs();
        var prompt = Assert.IsType<PromptWindow>(Assert.Single(w.OwnedWindows));
        Assert.Equal("disk gone", prompt.FindControl<TextBlock>("Message")!.Text);
        prompt.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(run.IsCompletedSuccessfully);
        w.Close();
    }

    /// <summary>With no window to show it over, the exception is still not thrown.</summary>
    [AvaloniaFact]
    public void Exception_WithTheWindowGone_IsSwallowed()
    {
        var run = HandlerGuard.RunAsync(new Window(), () => throw new InvalidOperationException("x"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(run.IsCompletedSuccessfully);
    }
}
