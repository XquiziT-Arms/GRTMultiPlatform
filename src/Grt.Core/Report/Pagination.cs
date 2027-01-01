// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Report;

/// <summary>Splits a laid-out report column into printed pages (spec: report print). Positions are in the
/// column's own units, top = 0.</summary>
public static class Pagination
{
    const double Eps = 0.01;

    /// <summary>Each page starts where the last ended and ends at the furthest cut ≤ top + pageHeight, or earlier at a
    /// forced break; with no cut in range it cuts hard. Zero-height slices are dropped; empty input → one page.</summary>
    public static IReadOnlyList<(double Top, double Bottom)> Paginate(IReadOnlyList<double> cuts, IReadOnlyList<double> forced,
        double total, double pageHeight)
    {
        var pages = new List<(double, double)>();
        double top = 0;
        while (top < total - Eps)
        {
            double limit = top + pageHeight;
            double bottom;
            var f = forced.Where(x => x > top + Eps && x < total - Eps).DefaultIfEmpty(double.NaN).Min();
            if (!double.IsNaN(f) && f <= limit + Eps) bottom = f;
            else if (limit >= total - Eps) bottom = total;
            else
            {
                var c = cuts.Where(x => x > top + Eps && x <= limit + Eps).DefaultIfEmpty(double.NaN).Max();
                bottom = double.IsNaN(c) ? limit : c;
            }
            if (bottom - top > Eps) pages.Add((top, bottom));
            top = bottom;
        }
        if (pages.Count == 0) pages.Add((0, Math.Max(0, total)));
        return pages;
    }

    /// <summary>One laid-out block of a report column, for <see cref="Cuts"/>: where it sits, whether it is a heading
    /// or a page break, and where a page may end inside it (absolute positions, e.g. a table's row boundaries).</summary>
    public readonly record struct Block(double Top, double Bottom, bool Heading = false, bool Break = false,
        IReadOnlyList<double>? Inside = null);

    /// <summary>Where a page may end (<c>Cuts</c>) and must end (<c>Forced</c>) in a column of blocks. A page never
    /// ends after a heading, and the block after a heading keeps its first two lines with it (no heading, or
    /// heading and one line, left at the bottom of a page); a page may still end right before the heading.</summary>
    public static (List<double> Cuts, List<double> Forced) Cuts(IEnumerable<Block> blocks)
    {
        var cuts = new List<double>();
        var forced = new List<double>();
        bool headed = false;
        foreach (var b in blocks)
        {
            if (b.Break) { forced.Add(b.Top); continue; }
            if (b.Heading) { headed = true; continue; }   // a heading goes over with what it heads
            var inside = b.Inside ?? [];
            cuts.AddRange(headed ? inside.Skip(1) : inside);   // after a heading: not after its first line alone
            cuts.Add(b.Bottom);
            headed = false;
        }
        return (cuts, forced);
    }

    /// <summary>The row boundaries of a table (offsets from its top) that no row-spanning cell crosses.</summary>
    public static IReadOnlyList<double> RowCuts(IReadOnlyList<double> rowHeights, IEnumerable<(int Row, int Span)> cells)
    {
        var crossed = new HashSet<int>();
        foreach (var (row, span) in cells)
            for (int b = row + 1; b < row + Math.Max(1, span); b++) crossed.Add(b);
        var cuts = new List<double>();
        double y = 0;
        for (int b = 1; b < rowHeights.Count; b++)
        {
            y += rowHeights[b - 1];
            if (!crossed.Contains(b)) cuts.Add(y);
        }
        return cuts;
    }
}
