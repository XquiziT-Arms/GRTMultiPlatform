// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The main window's pane splits for one mode, as GRT's ViewFieldArrangement(Compact) keeps its column
/// widths and panel heights: star weights of the four columns (compact list, caliber + drawing, projectile +
/// propellant, results) and of the two panels in each stacked column. A hidden column keeps its weight.
/// <see cref="ResultsAt"/> (ours) is where the results column sits: View ▸ Results & diagram ▸ Column.
/// <see cref="CompactValue"/>, <see cref="CaliberValue"/>, <see cref="ProjectileValue"/> and
/// <see cref="PropellantValue"/> are the value column widths of the four property lists, dragged at the line between
/// the names and the values as in GRT's list headers: pixels at 100 % text size, 0 for the theme's width.</summary>
public sealed record PaneSplits(double Compact, double Left, double Middle, double Results,
    double LeftTop, double LeftBottom, double MiddleTop, double MiddleBottom, int ResultsAt = PaneSplits.ResultsRight,
    double CompactValue = 0, double CaliberValue = 0, double ProjectileValue = 0, double PropellantValue = 0)
{
    /// <summary>Where the results column sits: first, after the caliber + drawing column, or last (GRT's place).</summary>
    public const int ResultsLeft = 0, ResultsMiddle = 1, ResultsRight = 2;

    /// <summary>The four columns left to right as indexes into compact list (0), caliber + drawing (1), projectile +
    /// propellant (2) and results (3). The other three keep their order; each column keeps its own width.</summary>
    public int[] Order() => ResultsAt switch
    {
        ResultsLeft => [3, 0, 1, 2],
        ResultsMiddle => [0, 1, 3, 2],
        _ => [0, 1, 2, 3],
    };

    /// <summary>GRT's widths (compact 44, caliber 21, projectile 23, results 56) with wider results; the stacked
    /// panels half and half.</summary>
    public static readonly PaneSplits Default = new(40, 20, 20, 60, 1, 1, 1, 1);

    /// <summary>The splits, or the default when they are missing or one is not a positive number (a hand edit). A
    /// value column width that is not a number or below 0 goes back to the theme's (0).</summary>
    public static PaneSplits Checked(PaneSplits? s) =>
        s is not null && new[] { s.Compact, s.Left, s.Middle, s.Results, s.LeftTop, s.LeftBottom, s.MiddleTop, s.MiddleBottom }
            .All(v => double.IsFinite(v) && v > 0) && s.ResultsAt is >= ResultsLeft and <= ResultsRight
            ? s with
            {
                CompactValue = Width(s.CompactValue), CaliberValue = Width(s.CaliberValue),
                ProjectileValue = Width(s.ProjectileValue), PropellantValue = Width(s.PropellantValue),
            }
            : Default;

    static double Width(double v) => double.IsFinite(v) && v > 0 ? v : 0;

    /// <summary>New weights for the shown panels from their sizes on screen, scaled to the weights they had, so the
    /// hidden ones keep their share. Each is at least a thousandth of the total, so a panel dragged to 0 does not make
    /// Checked throw every split away.</summary>
    public static double[] Rescale(IReadOnlyList<double> old, IReadOnlyList<double> sizes)
    {
        double was = old.Sum(), now = sizes.Sum();
        return now > 0 && was > 0 ? sizes.Select(v => Math.Max(v * was / now, was * 1e-3)).ToArray() : old.ToArray();
    }
}
