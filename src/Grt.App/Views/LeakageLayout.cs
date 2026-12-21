// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Engine;

namespace Grt.App.Views;

/// <summary>Where LeakageDrawing puts things, in pixels: the barrel lies along x from the bolt face at the left margin
/// to the muzzle at the right one, the bore BoreHeight tall standing for Dz. Each opening on the barrel gets its shape
/// (true position and width, at least MinSize) and a label "name (position unit)" in a row below the barrel, starting
/// at the opening but pulled in to end at the right margin; a label that would run into one already in a row goes to
/// the next row. Height is what all the rows need. Text widths are measured by <c>measure</c>, or estimated (CharWidth
/// per char) without one; <c>textScale</c> (View ▸ Diagram size) grows the rows with the text.</summary>
public sealed class LeakageLayout
{
    public const double Margin = 20, Top = 16, BoreHeight = 40, MinSize = 3, LabelGap = 10, RowHeight = 18, CharWidth = 7;

    public sealed record Opening(int Index, Rect Shape, Rect Label, string Text, int Row);

    LeakageLayout(bool isEmpty, Rect barrel, Rect chamber, IReadOnlyList<Opening> openings, int selected, double height) =>
        (IsEmpty, Barrel, Chamber, Openings, DrawOrder, Height) =
            (isEmpty, barrel, chamber, openings, [.. openings.OrderBy(o => o.Index == selected)], height);

    /// <summary>No caliber (Dz) or no barrel (xe): nothing to draw.</summary>
    public bool IsEmpty { get; }
    public Rect Barrel { get; }
    /// <summary>The barrel before the bullet path (chamber and seated bullet).</summary>
    public Rect Chamber { get; }
    /// <summary>In position order; Index is the leak's place in the picture's list.</summary>
    public IReadOnlyList<Opening> Openings { get; }
    /// <summary>The openings as drawn: in position order, the selected one last so it lies on top.</summary>
    public IReadOnlyList<Opening> DrawOrder { get; }
    /// <summary>The height the drawing needs: the barrel and every label row (the notice when empty).</summary>
    public double Height { get; }

    public static LeakageLayout Of(LeakagePicture p, Size size, double textScale = 1, Func<string, double>? measure = null)
    {
        double rowHeight = RowHeight * textScale;
        if (p.Dz <= 0 || p.Xe <= 0) return new(true, default, default, [], -1, Top + rowHeight + LabelGap);
        double sx = Math.Max(0, size.Width - 2 * Margin) / p.Xe, sy = BoreHeight / p.Dz, mid = Top + BoreHeight / 2;
        var barrel = new Rect(Margin, Top, p.Xe * sx, BoreHeight);
        var chamber = new Rect(Margin, Top, Math.Clamp(p.PathStart, 0, p.Xe) * sx, BoreHeight);
        var unit = FileUnits.Pretty(p.Length.Symbol);
        var rowEnds = new List<double>();
        var openings = new List<Opening>();
        foreach (var (leak, index) in p.Leaks.Select((l, i) => (l, i)).OrderBy(t => t.l.Position))
        {
            if (leak.Position <= 0 || leak.Width <= 0 || leak.Position >= p.Xe) continue;
            double x = Margin + leak.Position * sx, w = Math.Max(MinSize, leak.Width * sx);
            double h = Math.Clamp((leak.Type == Leak.HoleRound && leak.Height <= 0 ? leak.Width : leak.Height) * sy, MinSize, BoreHeight);
            var shape = leak.Type switch
            {
                Leak.Gap => new Rect(x, Top, w, BoreHeight),
                Leak.Slot => new Rect(x, Top, w, h),
                _ => new Rect(x, mid - h / 2, w, h),
            };
            var text = $"{leak.Name} ({LeakItemViewModel.ShowLength(p.Length, leak.Position)} {unit})";
            double width = measure?.Invoke(text) ?? text.Length * CharWidth * textScale;
            double lx = Math.Max(Margin, Math.Min(x, size.Width - Margin - width));
            int row = rowEnds.FindIndex(end => end <= lx);
            if (row < 0)
            {
                row = rowEnds.Count;
                rowEnds.Add(0);
            }
            rowEnds[row] = lx + width + CharWidth * textScale;
            openings.Add(new(index, shape, new Rect(lx, barrel.Bottom + LabelGap + row * rowHeight, width, rowHeight), text, row));
        }
        return new(false, barrel, chamber, openings, p.Selected, barrel.Bottom + LabelGap + rowEnds.Count * rowHeight + (rowEnds.Count > 0 ? LabelGap : 0));
    }

    /// <summary>The leak whose opening (grown by 2 px) or label is under <paramref name="pt"/>, if any; where openings
    /// overlap, the one drawn on top.</summary>
    public int? HitTest(Point pt)
    {
        foreach (var o in DrawOrder.Reverse())
            if (o.Shape.Inflate(2).Contains(pt) || o.Label.Contains(pt)) return o.Index;
        return null;
    }
}
