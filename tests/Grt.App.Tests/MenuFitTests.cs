// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

public class MenuFitTests
{
    [Fact]
    public void GrowsOnlyASliver_AndShrinksBackWhenTheItemsGetFewer()
    {
        // 1.5 short (the arrows then take 20 of the viewport): grown to fit, a DIP to spare
        Assert.Equal(136, MenuFit.MinHeight(133.5, 135, 113.5, grown: false));
        Assert.Null(MenuFit.MinHeight(135, 135, 135, grown: false));               // fits
        Assert.Null(MenuFit.MinHeight(300, 600, 280, grown: false));               // taller than its screen: keeps scrolling
        Assert.Null(MenuFit.MinHeight(137, 135, 137, grown: true));                // the grown menu stays
        Assert.True(double.IsNaN(MenuFit.MinHeight(137, 100, 137, grown: true)!.Value));   // reopened with fewer items
        Assert.True(double.IsNaN(MenuFit.MinHeight(137, 300, 137, grown: true)!.Value));   // or with many more: arrows back
    }
}
