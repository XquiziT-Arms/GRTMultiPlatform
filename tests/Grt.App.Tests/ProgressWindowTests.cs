// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The datasheet download's progress window (GRT's DownloadWin): shows the work's progress, closes itself
/// when it ends, Cancel cancels it and other errors reach the caller.</summary>
public class ProgressWindowTests
{
    static Window Owner()
    {
        var w = new Window();
        w.Show();
        return w;
    }

    [AvaloniaFact]
    public async Task Finished_ShowsProgress_ClosesAndSaysTrue()
    {
        var owner = Owner();
        var w = new ProgressWindow("Download", "a.pdf");
        double seen = -1;
        var done = await w.RunAsync(owner, async (p, _) =>
        {
            p.Report(0.5);
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
            seen = w.Value;
        });
        Assert.True(done);
        Assert.Equal(0.5, seen);
        Assert.False(w.IsVisible);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Cancel_CancelsTheWork_AndSaysFalse()
    {
        var owner = Owner();
        var w = new ProgressWindow("Download", "a.pdf");
        var done = await w.RunAsync(owner, async (_, ct) =>
        {
            w.FindControl<Button>("CancelButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(Timeout.Infinite, ct);
        });
        Assert.False(done);
        Assert.False(w.IsVisible);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Error_ClosesTheWindow_AndReachesTheCaller()
    {
        var owner = Owner();
        var w = new ProgressWindow("Download", "a.pdf");
        var e = await Assert.ThrowsAsync<IOException>(() => w.RunAsync(owner, (_, _) => throw new IOException("disk full")));
        Assert.Equal("disk full", e.Message);
        Assert.False(w.IsVisible);
        owner.Close();
    }
}
