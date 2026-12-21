// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

/// <summary>Page slices from cut positions: the furthest cut that fits, forced breaks first, a hard cut when
/// nothing fits.</summary>
public class PaginationTests
{
    static (double, double)[] P(double[] cuts, double[] forced, double total, double page) =>
        Pagination.Paginate(cuts, forced, total, page).Select(s => (s.Top, s.Bottom)).ToArray();

    [Fact]
    public void CutsWithinAPage_TakeTheFurthest() =>
        Assert.Equal([(0d, 90d), (90d, 150d)], P([30, 60, 90, 120, 150], [], 150, 100));

    [Fact]
    public void BlockTallerThanAPage_IsCutHard() =>
        Assert.Equal([(0d, 100d), (100d, 200d), (200d, 250d)], P([250], [], 250, 100));

    [Fact]
    public void ForcedBreak_EndsThePageEarly() =>
        Assert.Equal([(0d, 40d), (40d, 130d), (130d, 160d)], P([20, 40, 70, 130, 160], [40], 160, 100));

    [Fact]
    public void ForcedBreakAtZeroOrEnd_GivesNoEmptyPage() =>
        Assert.Equal([(0d, 50d)], P([50], [0, 50], 50, 100));

    [Fact]
    public void Empty_IsOnePage() => Assert.Equal([(0d, 0d)], P([], [], 0, 100));

    [Fact]
    public void ExactFit_IsOnePage() => Assert.Equal([(0d, 100d)], P([50, 100], [], 100, 100));

    [Fact]
    public void RowCuts_AllBoundariesWithoutSpans() =>
        Assert.Equal([10d, 30d], Pagination.RowCuts([10, 20, 5], [(0, 1), (1, 1), (2, 1)]));

    [Fact]
    public void RowCuts_SkipBoundariesInsideASpan() =>
        // the cell in row 1 spans rows 1-2: the boundary between them (at 30) is not a cut
        Assert.Equal([10d, 35d], Pagination.RowCuts([10, 20, 5, 8], [(0, 1), (1, 2), (3, 1)]));
}
