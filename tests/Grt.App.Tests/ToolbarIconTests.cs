// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's toolbar pictures: the coloured set by default, the mono set (drawn in the text colour) after
/// View → Mono icons.</summary>
[Collection("IconSet")]   // IconSet.Mono is app-wide
public sealed class ToolbarIconTests
{
    [AvaloniaFact]
    public void EveryIcon_LoadsInBothSets()
    {
        foreach (var name in ToolbarIcon.Names)
        {
            Assert.Equal(32, ToolbarIcon.Load(name, mono: false).PixelSize.Width);
            Assert.Equal(32, ToolbarIcon.Load(name, mono: true).PixelSize.Width);
        }
    }

    /// <summary>No coloured picture is all black (GRT's converter and OBT pictures were, and vanished on the
    /// dark theme).</summary>
    [AvaloniaFact]
    public void ColouredSet_HasNoAllBlackPicture()
    {
        foreach (var name in ToolbarIcon.Names)
        {
            var bitmap = ToolbarIcon.Load(name, mono: false);
            var px = new byte[32 * 32 * 4];
            var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(px.Length);
            try
            {
                bitmap.CopyPixels(new Avalonia.PixelRect(0, 0, 32, 32), buffer, px.Length, 32 * 4);
                System.Runtime.InteropServices.Marshal.Copy(buffer, px, 0, px.Length);
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
            bool coloured = false;
            for (int i = 0; i < px.Length; i += 4)
                if (px[i + 3] > 128 && (px[i] > 60 || px[i + 1] > 60 || px[i + 2] > 60)) { coloured = true; break; }
            Assert.True(coloured, $"{name} is all black");
        }
    }

    [AvaloniaFact]
    public void Coloured_ThenMono_SwitchesLive()
    {
        var icon = new ToolbarIcon { Icon = "disk" };
        var window = new Window { Content = icon };
        window.Show();
        try
        {
            Assert.IsType<Image>(icon.Child);
            Assert.NotNull(((Image)icon.Child!).Source);

            IconSet.Mono = true;

            var glyph = Assert.IsType<Rectangle>(icon.Child);
            Assert.IsType<ImageBrush>(glyph.OpacityMask);
            Assert.NotNull(glyph.Fill);   // the theme's text colour, so it shows on the dark theme

            IconSet.Mono = false;
            Assert.IsType<Image>(icon.Child);
        }
        finally
        {
            IconSet.Mono = false;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Closed_StopsFollowing()
    {
        var icon = new ToolbarIcon { Icon = "disk" };
        var window = new Window { Content = icon };
        window.Show();
        window.Close();
        try
        {
            IconSet.Mono = true;
            Assert.IsType<Image>(icon.Child);
        }
        finally { IconSet.Mono = false; }
    }

    [AvaloniaFact]
    public void Viewer_ShowsGrtPictures_BesideTheLabels()
    {
        Help.Install(new FakeDialogs());
        var w = Help.Open("doku:start");
        var icons = w.GetVisualDescendants().OfType<ToolbarIcon>().Where(i => i.IsVisible).Select(i => i.Icon).ToList();
        Assert.Equal(["arrow_left", "arrow_right", "home", "printer"], icons);
        Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Strings.Get("Report_Back"));
        w.Close();
    }
}
