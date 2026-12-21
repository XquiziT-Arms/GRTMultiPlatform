// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>View > Reset Window Positions puts each window back to the size and place it opened with.</summary>
public class WindowHomeTests
{
    [AvaloniaFact]
    public void Reset_PutsAMovedAndResizedWindowBack()
    {
        var w = new Window { Width = 400, Height = 300, Position = new PixelPoint(100, 80) };
        w.Show();
        WindowHome.Remember(w);
        w.Width = 900;
        w.Height = 700;
        w.Position = new PixelPoint(500, 400);

        WindowHome.Reset(w);

        Assert.Equal(400, w.Width);
        Assert.Equal(300, w.Height);
        Assert.Equal(new PixelPoint(100, 80), w.Position);
        w.Close();
    }

    [AvaloniaFact]
    public void Reset_UnmaximisesTheWindow()
    {
        var w = new Window { Width = 400, Height = 300 };
        w.Show();
        WindowHome.Remember(w);
        w.WindowState = WindowState.Maximized;

        WindowHome.Reset(w);

        Assert.Equal(WindowState.Normal, w.WindowState);
        Assert.Equal(400, w.Width);
        w.Close();
    }

    [AvaloniaFact]
    public void Reset_GivesASizeToContentWindowItsContentSizeAgain()   // a user resize turns SizeToContent off
    {
        var w = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = new Border { Width = 200, Height = 100 } };
        w.Show();
        WindowHome.Remember(w);
        w.SizeToContent = SizeToContent.Manual;
        w.Width = 900;

        WindowHome.Reset(w);

        Assert.Equal(SizeToContent.WidthAndHeight, w.SizeToContent);
        Assert.True(double.IsNaN(w.Width));
        w.Close();
    }

    [AvaloniaFact]
    public void Reset_LeavesAWindowItNeverSawAlone()   // never shown, so the open hook never recorded it
    {
        var w = new Window { Width = 400, Height = 300 };
        w.Width = 900;

        WindowHome.Reset(w);

        Assert.Equal(900, w.Width);
    }
}
