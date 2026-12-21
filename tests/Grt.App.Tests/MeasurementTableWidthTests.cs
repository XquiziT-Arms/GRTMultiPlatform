// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The printed measurement tables still showed "Sho" (and "AVG", "ES (extreme") A cell's
/// border lays out unrounded (for its half-pixel line), so it asks for a fractional width such as 36.4; the table
/// grid rounded its column widths to the nearest whole pixel, here down to 36, so the text got less room than it
/// had measured, wrapped its last letters onto a second line in a row one line high, and that line was cut.</summary>
public sealed class MeasurementTableWidthTests
{
    static readonly DateTime At = new(2026, 12, 5, 10, 0, 0);

    // Header words of many widths (the measurement table's first header in GMP's languages, and the stats headers),
    // so some end in less than half a pixel whatever the font.
    static readonly string[] Words =
    [
        "Shot", "Schuss", "Tir", "Disparo", "Colpo", "Strzał", "Schot", "Skott", "Laukaus", "Výstřel", "Lövés", "Выстрел",
        "AVG (Average)", "SD (standard deviation)", "ES (extreme spread)", "Minimum", "Maximum", "Velocity", "Pressure",
        "Note", "Ø", "Shots", "Shot no.", "No.", "#", "Mean", "Spread", "Ladder", "Group", "Charge",
    ];

    /// <summary>ReportValues.ChargeTable's markup with <paramref name="first"/> as the first header: one shot, no note.</summary>
    static IReadOnlyList<DokuBlock> MeasurementTable(string first) => DokuParser.Parse(
        "^  " + first + "  ^  Velocity  ^  Pressure  ^  Note  ^\n|  1  |  2665.6 ft/s  |    |    |\n~~~>\n\n"
        + "^    ^  " + first + "  ^  Minimum  ^  Maximum  ^\n^  Velocity  |  2665.6 ft/s  |  2665.6 ft/s  |  2665.6 ft/s  |\n");

    /// <summary>Every table cell whose text needs more room than it was given (a cut line or a cut word).</summary>
    static IEnumerable<string> CutCells(ReportColumn col, string where)
    {
        foreach (var grid in col.Page.GetVisualDescendants().OfType<DokuTableGrid>())
            foreach (var border in grid.Children.OfType<Border>())
                if (border.Child is TextBlock text)
                {
                    var layout = text.TextLayout;
                    if (layout.Height > text.Bounds.Height + 0.01 || layout.Width > text.Bounds.Width + 0.01)
                        yield return $"{where}: '{string.Concat(text.Inlines?.OfType<Run>().Select(r => r.Text) ?? [])}' "
                            + $"{layout.TextLines.Count} lines {layout.Width:0.###}x{layout.Height:0.###} in {text.Bounds.Width:0.###}x{text.Bounds.Height:0.###}";
                }
    }

    [AvaloniaFact]
    public void PrintedMeasurementTable_HeaderText_IsNeverCut()
    {
        var bad = new List<string>();
        foreach (var word in Words)
            foreach (var metric in new[] { false, true })
                foreach (var size in new[] { 70, 100, 130 })
                {
                    var setup = ReportPageSetup.For(metric, At, size);
                    var col = ReportPdf.Layout(MeasurementTable(word), setup, null);
                    try { bad.AddRange(CutCells(col, $"{(metric ? "A4" : "Letter")} {size}%")); }
                    finally { col.Host.Close(); }
                }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(40)));
    }
}
