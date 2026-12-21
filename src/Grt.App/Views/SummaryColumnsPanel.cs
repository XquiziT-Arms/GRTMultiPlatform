// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>The result-value lists side by side in one row: equal columns, as GRT shows them, while every column fits
/// in an equal share; otherwise each column gets its own width plus an equal part of what is left, so a third list
/// (Compare with GRT) does not cut every value to "5…".</summary>
public sealed class SummaryColumnsPanel : Panel
{
    /// <summary>The column widths for children that want <paramref name="wanted"/> in <paramref name="width"/>.</summary>
    public static double[] Widths(IReadOnlyList<double> wanted, double width)
    {
        int n = wanted.Count;
        if (n == 0) return [];
        double widest = wanted.Max(), sum = wanted.Sum();
        if (!double.IsFinite(width)) width = n * widest;
        if (n * widest <= width) return Enumerable.Repeat(width / n, n).ToArray();
        if (sum <= width) return wanted.Select(w => w + (width - sum) / n).ToArray();
        return wanted.Select(w => w * width / sum).ToArray();
    }

    List<double> _wanted = [];   // each shown child's unconstrained width, from the last measure

    List<Control> Shown() => Children.Where(c => c.IsVisible).ToList();

    protected override Size MeasureOverride(Size available)
    {
        var kids = Shown();
        foreach (var c in kids) c.Measure(available.WithWidth(double.PositiveInfinity));
        var wanted = _wanted = kids.Select(c => c.DesiredSize.Width).ToList();
        if (wanted.Count == 0) return default;
        var widths = Widths(wanted, available.Width);
        double h = 0;
        for (int i = 0; i < kids.Count; i++)
        {
            kids[i].Measure(available.WithWidth(widths[i]));
            h = Math.Max(h, kids[i].DesiredSize.Height);
        }
        bool fits = wanted.Count * wanted.Max() <= available.Width;
        return new Size(Math.Min(fits ? wanted.Count * wanted.Max() : wanted.Sum(), available.Width), h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var kids = Shown();
        var widths = Widths(_wanted, final.Width);
        double x = 0;
        for (int i = 0; i < kids.Count; i++)
        {
            kids[i].Arrange(new Rect(x, 0, widths[i], final.Height));
            x += widths[i];
        }
        return final;
    }
}
