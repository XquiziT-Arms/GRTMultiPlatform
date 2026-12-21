// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

public class SummaryColumnsPanelTests
{
    [Fact]
    public void Equal_columns_while_the_widest_fits_its_share() =>
        Assert.Equal([300, 300], SummaryColumnsPanel.Widths([200, 250], 600));

    [Fact]
    public void Each_column_its_own_width_plus_an_equal_part_of_the_rest_when_one_would_not_fit() =>
        Assert.Equal([120, 220, 190], SummaryColumnsPanel.Widths([100, 200, 170], 530));

    [Fact]
    public void Shrinks_in_proportion_when_even_that_does_not_fit() =>
        Assert.Equal([50, 100, 50], SummaryColumnsPanel.Widths([100, 200, 100], 200));

    [Fact]
    public void Unconstrained_is_equal_columns_of_the_widest() =>
        Assert.Equal([250, 250], SummaryColumnsPanel.Widths([200, 250], double.PositiveInfinity));
}
