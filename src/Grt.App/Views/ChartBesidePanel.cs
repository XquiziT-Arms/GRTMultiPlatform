// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>GRT's result summary with the propellant chart in its top-right corner (RenderDiagram): the first child (the
/// summary block) takes the width the chart leaves, the second (the chart) is as high as the summary and 0.95 × that
/// wide, at most half the panel. A hidden chart takes no room.</summary>
public sealed class ChartBesidePanel : Panel
{
    public const double Ratio = 0.95, Gap = 6;

    double _chartWidth;

    /// <summary>The chart's width for a summary of height h in a panel w wide, in whole px so layout rounding can't
    /// push the chart's right edge past the panel.</summary>
    public static double ChartWidth(double h, double w) =>
        Math.Max(0, Math.Floor(Math.Min(Ratio * h, double.IsFinite(w) ? w / 2 : double.PositiveInfinity)));

    (Control? Summary, Control? Chart) Parts() =>
        (Children.Count > 0 ? Children[0] : null, Children.Count > 1 ? Children[1] : null);

    protected override Size MeasureOverride(Size available)
    {
        var (summary, chart) = Parts();
        _chartWidth = 0;
        if (summary == null) return default;
        summary.Measure(available);
        if (chart is not { IsVisible: true })
        {
            chart?.Measure(default);
            return summary.DesiredSize;
        }
        // the height at full width sets the chart width; the summary then wraps in what is left
        _chartWidth = ChartWidth(summary.DesiredSize.Height, available.Width);
        summary.Measure(available.WithWidth(Math.Max(0, available.Width - _chartWidth - Gap)));
        double h = summary.DesiredSize.Height;
        chart.Measure(new Size(_chartWidth, h));
        return new Size(summary.DesiredSize.Width + Gap + _chartWidth, h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (summary, chart) = Parts();
        double w = chart is { IsVisible: true } ? Math.Min(_chartWidth, Math.Floor(final.Width / 2)) : 0;
        summary?.Arrange(new Rect(0, 0, Math.Max(0, final.Width - (w > 0 ? w + Gap : 0)), final.Height));
        chart?.Arrange(new Rect(final.Width - w, 0, w, final.Height));
        return final;
    }
}
