// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's chamber panel view, RenderCaliber_Chamber: the chamber outline at
/// the cartridge panel's scale and position, and the values table with Pmax/PK/PE. 8 x 57 IS in a 300 × 400 panel:
/// availH = 400 − 8 − 32 − 8 = 352, MaxLengthChamber 68.32, MaxDiameterChamber 12.</summary>
public sealed class ChamberPanelTests
{
    static Func<string, string?> Col(params (string Name, string Value)[] cols)
    {
        var d = cols.ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        return n => d.TryGetValue(n, out var v) ? v : null;
    }

    static (string, string)[] With(params (string, string)[] changes) =>
        ChamberDrawingTests.Mauser.Where(c => !changes.Any(x => x.Item1 == c.Item1)).Concat(changes).ToArray();

    static CartridgePicture Lay((string, string)[] cols, bool dims = false, bool table = true) =>
        ChamberPanel.Layout(Col(cols), 300, 400, new DrawingOptions(dims, table, ZoomIcon: false));

    static void Near(double expected, double actual, double tol = 1e-6) =>
        Assert.True(Math.Abs(expected - actual) <= tol, $"expected {expected} ± {tol}, got {actual}");

    [Fact]
    public void NoDimensioning_ScaleFillsTheHeight_CentreAfterTheLeftLanes()
    {
        var p = Lay(ChamberDrawingTests.Mauser);
        double scale = 352 / 68.32;
        Near(scale, p.Scale);
        Assert.Equal(4, p.Unit);                         // clamp(0.5·scale, 4, 6)
        Assert.Equal(4 + Math.Round(10.5 * 4 + 4 + scale * 6), p.CentreX);   // no c_S, no c_E: 10.5 units
        Assert.NotNull(p.Geometry);
        Assert.Equal(p.CentreX, p.Geometry!.CentreX);
        Assert.Equal(4 + 32 + 4, p.Geometry.Stock.Y);    // top of the stock at y0
        Assert.Empty(p.Dimensions);
        Assert.Empty(p.Parts);
    }

    [Fact]
    public void Dimensioning_ReservesSevenScaleUnits_AndTheTopLanes()
    {
        var p = Lay(ChamberDrawingTests.Mauser, dims: true);
        double s0 = 352 / 68.32, scale = (352 - 7 * s0) / 68.32;
        Near(scale, p.Scale);
        Assert.Equal(4 + Math.Round(10.5 * 4 + 4 + scale * 6), p.CentreX);
        Assert.Equal(4 + 32 + 4 + 3.5 * 4, p.Geometry!.Stock.Y);   // S ≤ MaxLength: one lane of 3.5 units
        Assert.NotEmpty(p.Dimensions);
    }

    [Fact]
    public void Dimensioning_WithI_ReservesTenAndAHalf_AndTheLeftLanesFollowSAndE()
    {
        var p = Lay(With(("c_i_", "1"), ("c_E", "2")), dims: true);
        double len = ChamberDrawing.MaxLengthChamber(n => Grt.Engine.GrtLoad.Val(
            With(("c_i_", "1"), ("c_E", "2")).FirstOrDefault(c => c.Item1 == n).Item2 ?? ""));
        double s0 = 352 / len, scale = (352 - 10.5 * s0) / len;
        Near(scale, p.Scale);
        Assert.Equal(4 + Math.Round(12.25 * 4 + 4 + scale * 6), p.CentreX);   // c_E > 0: 12.25 units
        Assert.Equal(4 + 32 + 4 + 3.5 * 4 + 3.5 * 4, p.Geometry!.Stock.Y);
    }

    [Fact]
    public void Table_IsPmaxAndTheRawRowsThenTheDimensions_WithoutV_NWhole()
    {
        // GRT's own chamber tab: Pmax, PK, PE, EE, Q, b, N, u at the top, then the dimensions
        var p = Lay(With(("Pmax", "4400"), ("PK", "5060"), ("V", "60"), ("c_N", "6"), ("EE", "3600")), dims: true);
        var labels = p.Table.Select(r => r.Label).ToList();
        Assert.Equal(["Pmax", "PK", "EE", "N"], labels.Take(4));
        Assert.Contains("L3", labels.Skip(4));
        Assert.Equal("6", p.Table.Single(r => r.Label == "N").Value);
        Assert.DoesNotContain("V", labels);
    }

    [Fact]
    public void ExportIcon_LeftOfTheZoomIcon()
    {
        var p = ChamberPanel.Layout(Col(ChamberDrawingTests.Mauser), 300, 400,
            new DrawingOptions(true, true, ZoomIcon: true, ExportIcon: true));
        Assert.Equal(p.ZoomIcon!.Value with { X = p.ZoomIcon.Value.X - CartridgeDrawing.IconSize }, p.ExportIcon);
    }

    [Fact]
    public void Title_And_NoZoomIcon()
    {
        var p = Lay(ChamberDrawingTests.Mauser);
        Assert.True(p.Title);
        Assert.Equal("8 x 57 IS", p.Name);
        Assert.Null(p.ZoomIcon);
    }

    [Fact]
    public void NoChamberColumns_KeepsTitleAndPmax_NoGeometry()
    {
        var p = Lay([("cipname", "8 x 57 IS"), ("L3", "57"), ("Pmax", "4400")]);
        Assert.Null(p.Geometry);
        Assert.Contains(p.Table, r => r.Label == "Pmax");
        Assert.False(p.NoCaliber);
    }

    [Fact]
    public void NoCaliber_IsTheMessage()
    {
        Assert.True(Lay([("c_L3", "57")]).NoCaliber);
    }
}
