// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A grid's fixed columns and rows follow View ▸ Text size's GUI factor; star and Auto stay as written.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ScaledGridTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Sizes = ViewSizes.Standard;

    [AvaloniaFact]
    public void FixedLengths_ScaleWithTheGuiText_StarAndAutoDoNot()
    {
        var g = new Grid();
        ScaledGrid.SetColumns(g, "58,*,Auto");
        ScaledGrid.SetRows(g, "20,*");

        Assert.Equal([58d, 1d], g.ColumnDefinitions.Take(2).Select(c => c.Width.Value));
        Assert.True(g.ColumnDefinitions[1].Width.IsStar);
        Assert.True(g.ColumnDefinitions[2].Width.IsAuto);
        Assert.Equal(20d, g.RowDefinitions[0].Height.Value);

        var w = new Window { Content = g };
        w.Show();
        try
        {
            ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
            Assert.Equal(87d, g.ColumnDefinitions[0].Width.Value);
            Assert.True(g.ColumnDefinitions[1].Width.IsStar);
            Assert.Equal(30d, g.RowDefinitions[0].Height.Value);

            ViewLook.Current.Sizes = ViewSizes.Standard;
            Assert.Equal(58d, g.ColumnDefinitions[0].Width.Value);
        }
        finally { w.Close(); }

        // closed: the grid no longer follows the look
        ViewLook.Current.Sizes = new ViewSizes(2, 1, 1);
        Assert.Equal(58d, g.ColumnDefinitions[0].Width.Value);
    }

    [AvaloniaFact]
    public void OpenedAtALargerSize_StartsScaled()
    {
        ViewLook.Current.Sizes = new ViewSizes(1.25, 1, 1);
        var g = new Grid();
        ScaledGrid.SetColumns(g, "104,*,78,64");
        Assert.Equal([130d, 97.5, 80d], new[] { g.ColumnDefinitions[0], g.ColumnDefinitions[2], g.ColumnDefinitions[3] }.Select(c => c.Width.Value));
    }
}
