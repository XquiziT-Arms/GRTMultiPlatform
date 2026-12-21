// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A measurement table's first header ("Shot") printed as "Sho": its column must hold the whole word
/// on one line at every print text size, whatever the notes beside it hold.</summary>
public sealed class MeasurementTableHeaderTests
{
    static readonly DateTime At = new(2026, 12, 4, 10, 0, 0);

    /// <summary>The markup ReportValues.ChargeTable writes for a measurement charge.</summary>
    static IReadOnlyList<DokuBlock> MeasurementTable(string note)
    {
        var sb = new System.Text.StringBuilder("^  Shot  ^  Velocity  ^  Pressure  ^  Note  ^\n");
        for (int r = 1; r <= 5; r++) sb.Append("|  ").Append(r).Append("  |  803.0 m/s  |  3812 bar  |  ").Append(note).Append("  |\n");
        sb.Append("~~~>\n");
        return DokuParser.Parse(sb.ToString());
    }

    static readonly string[] Notes =
    [
        "",
        "first shot after cleaning the barrel, cold bore, wind from the left at about ten miles an hour gusting fifteen",
        "Wind_from_the_left_at_ten_miles_an_hour_gusting_to_fifteen_from_three_o'clock_and_a_cold_bore_after_cleaning",
    ];

    static double OneLine(TextBlock t)
    {
        var probe = new TextBlock { Text = "Shot", FontSize = t.FontSize, FontWeight = t.FontWeight };
        probe.Measure(Size.Infinity);
        return probe.TextLayout.Width;   // the text's own width; DesiredSize is rounded up to a whole pixel
    }

    [AvaloniaFact]
    public void PrintedMeasurementTable_ShotHeader_StaysOnOneLine()
    {
        var bad = new List<string>();
        foreach (var note in Notes)
            foreach (var metric in new[] { true, false })
                for (int size = 40; size <= 300; size += 5)
                {
                    var setup = ReportPageSetup.For(metric, At, size);
                    var col = ReportPdf.Layout(MeasurementTable(note), setup, null);
                    try
                    {
                        var grid = col.Page.Children.OfType<Grid>().Single();
                        var shot = grid.Children.OfType<Border>().First(b => Grid.GetRow(b) == 0 && Grid.GetColumn(b) == 0);
                        var text = (TextBlock)shot.Child!;
                        if (text.TextLayout.TextLines.Count > 1 || text.Bounds.Width < OneLine(text) - 0.01)
                            bad.Add($"note {note.Length} chars, {(metric ? "A4" : "Letter")} {size}%: column "
                                + $"{grid.ColumnDefinitions[0].ActualWidth:0.###}, text {text.Bounds.Width:0.###} of {OneLine(text):0.###}, "
                                + $"lines {text.TextLayout.TextLines.Count}");
                        Assert.True(grid.Bounds.Right <= setup.LayoutWidth + 1, $"table ends at {grid.Bounds.Right}, page {setup.LayoutWidth}");
                    }
                    finally { col.Host.Close(); }
                }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
