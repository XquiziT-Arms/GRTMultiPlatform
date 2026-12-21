// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The main window's pane splits for one mode, as GRT's ViewFieldArrangement(Compact) keeps its column
/// widths and panel heights: star weights of the four columns (compact list, caliber + drawing, projectile +
/// propellant, results) and of the two panels in each stacked column. A hidden column keeps its weight.</summary>
public sealed record PaneSplits(double Compact, double Left, double Middle, double Results,
    double LeftTop, double LeftBottom, double MiddleTop, double MiddleBottom)
{
    /// <summary>GRT's widths (compact 44, caliber 21, projectile 23, results 56) with wider results; the stacked
    /// panels half and half.</summary>
    public static readonly PaneSplits Default = new(40, 20, 20, 60, 1, 1, 1, 1);

    /// <summary>The splits, or the default when they are missing or one is not a positive number (a hand edit).</summary>
    public static PaneSplits Checked(PaneSplits? s) =>
        s is not null && new[] { s.Compact, s.Left, s.Middle, s.Results, s.LeftTop, s.LeftBottom, s.MiddleTop, s.MiddleBottom }
            .All(v => double.IsFinite(v) && v > 0) ? s : Default;

    /// <summary>New weights for the shown panels from their sizes on screen, scaled to the weights they had, so the
    /// hidden ones keep their share. Each is at least a thousandth of the total, so a panel dragged to 0 does not make
    /// Checked throw every split away.</summary>
    public static double[] Rescale(IReadOnlyList<double> old, IReadOnlyList<double> sizes)
    {
        double was = old.Sum(), now = sizes.Sum();
        return now > 0 && was > 0 ? sizes.Select(v => Math.Max(v * was / now, was * 1e-3)).ToArray() : old.ToArray();
    }
}
