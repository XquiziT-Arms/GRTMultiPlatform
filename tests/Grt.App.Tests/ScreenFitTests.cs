// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Every window opens fully on its screen (GRT's report window opened taller than the screen).</summary>
public class ScreenFitTests
{
    // A tester's screen: 3842 x 2015 px at 192 %, the taskbar takes the bottom 75 px
    static readonly PixelRect Work = new(0, 0, 3842, 1940);
    const double Scale = 1.92;
    static readonly Size Chrome = new(16, 40);   // window frame and title bar, in DIPs

    [Fact]
    public void AWindowThatFits_StaysWhereItIs()
    {
        var (at, size) = ScreenFit.Place(Work, Scale, new PixelPoint(300, 100), new Size(600, 400), Chrome);
        Assert.Equal(new PixelPoint(300, 100), at);
        Assert.Equal(new Size(600, 400), size);
    }

    [Fact]
    public void AWindowRunningOffTheBottom_MovesUp()   // the report window: 980 x 900 opened low on the screen
    {
        var (at, size) = ScreenFit.Place(Work, Scale, new PixelPoint(235, 200), new Size(980, 900), Chrome);
        Assert.Equal(new Size(980, 900), size);
        Assert.Equal(1940 - (int)Math.Ceiling(940 * Scale), at.Y);
        Assert.Equal(235, at.X);
    }

    [Fact]
    public void AWindowTallerThanTheScreen_Shrinks_AndStartsAtTheTop()
    {
        var (at, size) = ScreenFit.Place(Work, Scale, new PixelPoint(235, 200), new Size(980, 1200), Chrome);
        Assert.Equal(1940 / Scale - 40, size.Height, 1);
        Assert.Equal(980, size.Width);
        Assert.Equal(0, at.Y);
    }

    [Fact]
    public void AWindowWiderThanTheScreen_Shrinks_AndStartsAtTheLeft()
    {
        var (at, size) = ScreenFit.Place(new PixelRect(0, 0, 1366, 728), 1, new PixelPoint(100, 50), new Size(1600, 500), Chrome);
        Assert.Equal(1366 - 16, size.Width, 1);
        Assert.Equal(0, at.X);
        Assert.Equal(50, at.Y);
    }

    [Fact]
    public void OnASecondScreen_StaysOnThatScreen()
    {
        var right = new PixelRect(1920, 0, 1920, 1040);
        var (at, _) = ScreenFit.Place(right, 1, new PixelPoint(3500, 900), new Size(800, 600), Chrome);
        Assert.Equal(new PixelPoint(3840 - 816, 1040 - 640), at);
    }

    [Fact]
    public void AWindowAboveOrLeftOfTheScreen_MovesOn()
    {
        var (at, _) = ScreenFit.Place(Work, Scale, new PixelPoint(-50, -30), new Size(600, 400), Chrome);
        Assert.Equal(new PixelPoint(0, 0), at);
    }

    // The headless screen is 1920 x 1280 at 100 %. The handler must run after Avalonia sizes and centres the window;
    // run before that it did nothing, and the 1280 x 860 Cartridge Designer opened with its title bar off the top.
    [AvaloniaFact]
    public void AnOpenedWindowTallerThanTheScreen_FitsOnIt()
    {
        var owner = new Window { Width = 800, Height = 600 };
        owner.Show();
        var w = new Window { Width = 1000, Height = 3000, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        w.Show(owner);
        Dispatcher.UIThread.RunJobs();   // headless resizes later, like X11
        Assert.True(w.Position.Y >= 0, $"top at {w.Position.Y}");
        Assert.True(w.Position.Y + w.ClientSize.Height <= 1280, $"bottom at {w.Position.Y + w.ClientSize.Height}");
    }

    [AvaloniaFact]
    public void AnOpenedWindowThatFits_KeepsItsSize()
    {
        var w = new Window { Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(1000, 700), w.ClientSize);
    }

    /// <summary>A fixed-size dialog taller than the screen keeps its designed size inside a scroll
    /// viewer, so the button row at the bottom can be scrolled to; a resizable window is left to reflow.</summary>
    [AvaloniaFact]
    public void AFixedSizeWindowTallerThanTheScreen_Scrolls()
    {
        var panel = new DockPanel();
        var ok = new Button { Content = "OK" };
        DockPanel.SetDock(ok, Dock.Bottom);
        panel.Children.Add(ok);
        var w = new Window { Width = 1000, Height = 3000, CanResize = false, Content = panel };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var sv = Assert.IsType<ScrollViewer>(w.Content);
        Assert.Same(panel, sv.Content);
        Assert.Equal(3000, panel.MinHeight);
        Assert.Equal(1000, panel.MinWidth);
        Assert.True(w.ClientSize.Height < 1280);

        var resizable = new Window { Width = 1000, Height = 3000, Content = new DockPanel() };
        resizable.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<DockPanel>(resizable.Content);
    }

    [AvaloniaFact]
    public void AFixedSizeWindowThatFits_IsNotWrapped()
    {
        var w = new Window { Width = 1000, Height = 700, CanResize = false, Content = new DockPanel() };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<DockPanel>(w.Content);
    }
}
