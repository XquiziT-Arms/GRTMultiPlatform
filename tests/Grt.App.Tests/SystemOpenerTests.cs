// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Xunit;

namespace Grt.App.Tests;

public sealed class SystemOpenerTests
{
    [Fact]
    public void Windows_UsesTheShell()
    {
        var p = SystemOpener.StartInfo(@"C:\t\a b.pdf", "windows");
        Assert.True(p.UseShellExecute);
        Assert.Equal(@"C:\t\a b.pdf", p.FileName);
    }

    [Theory]
    [InlineData("macos", "open")]
    [InlineData("linux", "xdg-open")]
    public void Unix_RunsTheOpener(string os, string tool)
    {
        var p = SystemOpener.StartInfo("/t/a b.pdf", os);
        Assert.False(p.UseShellExecute);
        Assert.Equal(tool, p.FileName);
        Assert.Equal(["/t/a b.pdf"], p.ArgumentList);
    }

    [Fact]
    public void Print_Windows_UsesTheShellsPrintAction()
    {
        var p = SystemPrinter.StartInfo(@"C:\t\a b.pdf", "windows")!;
        Assert.True(p.UseShellExecute);
        Assert.Equal("print", p.Verb);
        Assert.Equal(@"C:\t\a b.pdf", p.FileName);
    }

    /// <summary>No lp: it printed at once to the default printer with no printer or copies choice and could hold
    /// the window up to 30 s. Print opens the PDF in the system viewer instead, whose print dialog has both.</summary>
    [Theory]
    [InlineData("macos")]
    [InlineData("linux")]
    public void Print_Unix_LeavesItToTheViewersPrintDialog(string os)
    {
        Assert.Null(SystemPrinter.StartInfo("/t/a b.pdf", os));
    }
}
