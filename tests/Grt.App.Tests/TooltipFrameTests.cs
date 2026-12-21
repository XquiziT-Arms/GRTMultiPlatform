// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The box screenshot was a tooltip (a field's colour-mark help), dark on the dark
/// window with no edge. Tooltips now have the menus' frame: light on the dark look, dark on the light look.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class TooltipFrameTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Colours = PresetColours.DefaultDark;

    static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tooltip_HasAFrameThatStandsOut(bool light)
    {
        ViewLook.Current.Colours = light ? PresetColours.Default : PresetColours.DefaultDark;
        var tip = new ToolTip { Content = "User verified: measured with your own gun and components" };
        var field = new TextBox { Text = "0.671", Width = 120 };
        ToolTip.SetTip(field, tip);
        var w = new Window { Width = 600, Height = 400, Content = field };
        w.Show();
        try
        {
            ToolTip.SetIsOpen(field, true);
            Dispatcher.UIThread.RunJobs();
            var border = tip.GetVisualDescendants().OfType<Border>().First();
            var frame = Assert.IsAssignableFrom<ISolidColorBrush>(border.BorderBrush).Color;
            Assert.True(border.BorderThickness.Left >= 2 && border.BorderThickness.Top >= 2, $"frame {border.BorderThickness}");
            if (light) Assert.True(Luma(frame) < 0.4, $"light look: frame {frame} should be dark");
            else Assert.True(Luma(frame) > 0.6, $"dark look: frame {frame} should be light");
            if (border.Background is ISolidColorBrush back)
                Assert.True(Math.Abs(Luma(frame) - Luma(back.Color)) > 0.35, $"frame {frame} on {back.Color}");
            ToolTip.SetIsOpen(field, false);
        }
        finally { w.Close(); }
    }
}
