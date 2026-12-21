// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's propellant mini-chart. H4831SC is the worked example;
/// the px numbers are for 200×250 with CartridgeDrawing.EstimateText (title line 16, text line 12, "0.0" 18 wide).</summary>
public sealed class PropellantChartTests
{
    readonly ITestOutputHelper _out;
    public PropellantChartTests(ITestOutputHelper output) => _out = output;

    internal static readonly (string, string)[] H4831SC =
    [
        ("mname", "Hodgdon"), ("pname", "H4831SC"), ("lotid", ""), ("Ba", "0.4372495"), ("a0", "0.4014"), ("a1", "0"),
        ("z1", "0.5063"), ("z2", "0.8091"), ("tcc", "0"), ("tch", "0"),
    ];

    internal static (string, string)[] With(params (string, string)[] changes) =>
        H4831SC.Where(c => !changes.Any(x => x.Item1 == c.Item1)).Concat(changes).ToArray();

    internal static Func<string, string?> Col((string Name, string Value)[] cols)
    {
        var d = cols.ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        return n => d.TryGetValue(n, out var v) ? v : null;
    }

    static PropellantPicture Chart((string, string)[] cols, double w = 200, double h = 250) =>
        PropellantChart.Layout(Col(cols), w, h);

    static IEnumerable<string> Texts(PropellantPicture p, LabelKind kind) =>
        p.Labels.Where(l => l.Kind == kind).Select(l => l.Text);

    // ---- geometry: frame, plot, y range, curve, markers ------------------------------------------------------

    [Fact]
    public void H4831SC_Plot_FromGrtMargins()
    {
        var p = Chart(H4831SC);
        Assert.False(p.Empty);
        Assert.Equal(new Box(0, 0, 200, 250), p.Frame);
        // top = 16 + 4 + 12 + 2; x0 = SW("0.0") + 8; marginR = SW("+0.0") + 8; Hp = 250 − 34 − 20.
        Assert.Equal(new Box(26, 34, 142, 196), p.Plot);
        Assert.Equal(10, p.Ymax);
        Assert.Equal(10, p.Step);
        Assert.Equal(1.0, p.TopValue);
        Assert.Equal(196, p.YPerBa, 9);
        Assert.Equal(1.7506, p.Zb, 4);
    }

    [Fact]
    public void H4831SC_Grid_ElevenVerticals_YmaxPlusOneHorizontals()
    {
        var p = Chart(H4831SC);
        Assert.Equal(11 + 11, p.Grid.Count);
        Assert.Equal(new Segment(new Pt(26, 34), new Pt(26, 230)), p.Grid[0]);
        Assert.Equal(168, p.Grid[10].A.X, 9);
        Assert.Equal(new Segment(new Pt(26, 230), new Pt(168, 230)), p.Grid[^1]);
    }

    [Fact]
    public void H4831SC_Curve_ThreeStages_JoinAtZ1AndZ2()
    {
        var p = Chart(H4831SC);
        Assert.Equal([ChartColour.Part1, ChartColour.Part2, ChartColour.Part3], p.Curve.Select(c => c.Colour));
        Assert.All(p.Curve, c => Assert.Equal(ChartStroke.Solid, c.Stroke));
        // BaΦ(0) 0.437250, BaΦ(z1) 0.467113, BaΦ(z2) 0.349576, y = 230 − BaΦ·196.
        Assert.Equal(new Pt(26, 230 - 0.4372495 * 196), p.Curve[0].Points[0]);
        Assert.Equal(26 + 142 * 0.5063, p.Curve[0].Points[^1].X, 9);
        Assert.Equal(230 - 0.467113 * 196, p.Curve[0].Points[^1].Y, 1);
        Assert.Equal(p.Curve[0].Points[^1], p.Curve[1].Points[0]);
        Assert.Equal(26 + 142 * 0.8091, p.Curve[1].Points[^1].X, 9);
        Assert.Equal(230 - 0.349576 * 196, p.Curve[1].Points[^1].Y, 1);
        Assert.Equal(p.Curve[1].Points[^1], p.Curve[2].Points[0]);
        Assert.Equal(new Pt(168, 230), p.Curve[2].Points[^1]);
    }

    [Fact]
    public void Curve_StepIsOneHundredth_PlusExactEnds()
    {
        var p = Chart(H4831SC);
        // stage 1: 0, 0.01 … 0.50, z1; stage 2: z1, 0.51 … 0.80, z2; stage 3: z2, 0.81 … 0.99, 1.
        Assert.Equal([52, 32, 21], p.Curve.Select(c => c.Points.Count));
        Assert.Equal(26 + 1.42, p.Curve[0].Points[1].X, 9);
    }

    [Fact]
    public void Stage3_Unclamped_FallsBelowBaPhiZ2()
    {
        var p = Chart(H4831SC);
        var z2Y = p.Curve[2].Points[0].Y;
        Assert.All(p.Curve[2].Points.Skip(1), pt => Assert.True(pt.Y > z2Y, $"{pt}"));
        // z = 0.99: 0.4372495·1.7506·(0.01·0.4014)^0.3051 = 0.142157.
        Assert.Equal(230 - 0.142157 * 196, p.Curve[2].Points[^2].Y, 1);
    }

    [Fact]
    public void Markers_DotsAtZeroZ1Z2_DashedLinesAtZ1Z2()
    {
        var p = Chart(H4831SC);
        Assert.Equal([p.Curve[0].Points[0], p.Curve[0].Points[^1], p.Curve[1].Points[^1]], p.Markers.Select(m => m.At));
        Assert.All(p.Markers, m => Assert.Equal((PropellantChart.DotSize, ChartColour.Point), (m.Size, m.Colour)));
        Assert.Equal(2, p.MarkerLines.Count);
        Assert.Equal(new Segment(new Pt(26 + 142 * 0.5063, 34), new Pt(26 + 142 * 0.5063, 230)), p.MarkerLines[0]);
        Assert.Equal(26 + 142 * 0.8091, p.MarkerLines[1].A.X, 9);
    }

    [Theory]
    [InlineData(0.467, 10, 10)]
    [InlineData(0.8, 10, 10)]
    [InlineData(0.81, 3, 2)]
    [InlineData(1.5, 3, 2)]
    [InlineData(1.51, 4, 1)]
    [InlineData(3, 4, 1)]
    [InlineData(3.01, 6, 1)]
    [InlineData(5, 6, 1)]
    [InlineData(5.01, 7, 1)]
    [InlineData(6.568, 9, 1)]
    [InlineData(1e9, 100, 1)]
    [InlineData(double.NaN, 10, 10)]
    public void YRange_GrtTable_LastTrueWins(double f, int ymax, int step)
    {
        Assert.Equal((ymax, step), PropellantChart.YRange(f));
    }

    [Fact]
    public void YRange_UsesPhiProgAtZ1_NotJustBa()
    {
        // Ba 0.78 ≤ 0.8 but Ba·phiProg(z1) = 0.78·1.0683 = 0.833 > 0.8.
        var p = Chart(With(("Ba", "0.78")));
        Assert.Equal((3, 2), (p.Ymax, p.Step));
        Assert.Equal(1.5, p.TopValue);
    }

    [Fact]
    public void BigBa_CurveCutAtPlotEdges()
    {
        // f = 50·1.068 → ymax 55; and Ba 1e300 overflows BaΦ: both stay inside the plot.
        foreach (var ba in new[] { "50", "1e300" })
        {
            var p = Chart(With(("Ba", ba)));
            Assert.False(p.Empty);
            Assert.All(p.Curve.SelectMany(c => c.Points), pt => Assert.True(
                double.IsFinite(pt.Y) && pt.Y >= p.Plot.Y && pt.Y <= p.Plot.Y + p.Plot.H, $"{ba}: {pt}"));
        }
    }

    [Theory]
    [InlineData("0", "0.8091")]     // z1 = 0: no stage 1
    [InlineData("0.5063", "0.5")]   // z2 < z1: no stage 2
    [InlineData("0.5063", "1.2")]   // z2 > 1: no stage 3
    public void Stages_WithoutLength_LeftOut(string z1, string z2)
    {
        var p = Chart(With(("z1", z1), ("z2", z2)));
        Assert.False(p.Empty);
        Assert.Equal(2, p.Curve.Count);
        Assert.All(p.Curve, c => Assert.True(c.Points.Count >= 2));
        for (int i = 1; i < p.Curve.Count; i++) Assert.Equal(p.Curve[i - 1].Points[^1], p.Curve[i].Points[0]);
    }

    // ---- empty and odd input -----------------------------------------------------------------------------------

    [Fact]
    public void NoPropellant_EmptyFrame_NoTitle()
    {
        var p = Chart([]);
        Assert.True(p.Empty);
        Assert.Equal(new Box(0, 0, 200, 250), p.Frame);
        Assert.Null(p.Title);
        Assert.Empty(p.Labels);
        Assert.Empty(p.Curve);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.4")]
    [InlineData("abc")]
    [InlineData("1e999")]
    public void BaNotPositive_EmptyFrame_WithTitle(string ba)
    {
        var p = Chart(With(("Ba", ba)));
        Assert.True(p.Empty);
        Assert.Equal("Hodgdon H4831SC", p.Title?.Text);
        Assert.Empty(p.Grid);
    }

    [Fact]
    public void NoPname_Empty_TitleIsTheMaker()
    {
        var p = Chart(With(("pname", "")));
        Assert.True(p.Empty);
        Assert.Equal("Hodgdon", p.Title?.Text);
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(39, 250)]
    [InlineData(200, 39)]
    [InlineData(double.NaN, 250)]
    [InlineData(double.PositiveInfinity, 250)]
    [InlineData(-5, 250)]
    public void TooSmallOrOddSize_DrawsNothing(double w, double h)
    {
        Assert.Same(PropellantPicture.None, Chart(H4831SC, w, h));
        Assert.Null(PropellantPicture.None.Frame);
    }

    [Fact]
    public void RoomForTitleButNoPlot_EmptyWithTitle()
    {
        var p = Chart(H4831SC, 60, 60);
        Assert.True(p.Empty);
        Assert.NotNull(p.Frame);
    }

    [Theory]
    [InlineData("1e-9")]      // AutoCompute_zb would loop about 6.9 million times
    [InlineData("1e-300")]    // … and never end
    public void A0NearZero_ZbOutOfReach_Empty(string a0)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var p = Chart(With(("a0", a0)));
        Assert.True(p.Empty);
        Assert.True(sw.ElapsedMilliseconds < 1000, $"{sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void A0BelowMinusOneOverZ1_PhiProgNaN_DrawsAtTheBottom()
    {
        // 1 + a0·z1 < 0: Pow gives NaN; NaN values are drawn as 0, the y range falls back to the first row.
        var p = Chart(With(("a0", "-5")));
        Assert.False(p.Empty);
        Assert.Equal(10, p.Ymax);
        Assert.All(p.Curve.SelectMany(c => c.Points), pt => Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y)));
    }

    [Fact]
    public void NonNumbers_ReadAsZero()
    {
        var p = Chart(With(("a1", "x"), ("z2", "?")));
        Assert.False(p.Empty);
        Assert.Equal(1.7506, p.Zb, 4);
    }

    [Fact]
    public void H4831SC_Title_RightAligned()
    {
        var t = Chart(H4831SC).Title!;
        Assert.Equal("Hodgdon H4831SC", t.Text);
        Assert.Equal((ChartColour.Text, PropellantChart.TitleSize, LabelKind.Title), (t.Colour, t.Size, t.Kind));
        Assert.Equal(new Box(200 - 8 - 117, 2, 117, 16), t.Box);
    }

    [Fact]
    public void LongTitle_TrimmedWithEllipsis()
    {
        var t = Chart(H4831SC, 120, 150).Title!;
        Assert.EndsWith("…", t.Text);
        Assert.True(t.Box.W <= 120 - 16);
    }

    [Theory]
    [InlineData(0.0, "+0.0")]
    [InlineData(3.81, "+3.8")]
    [InlineData(-2.14, "-2.1")]
    [InlineData(-0.04, "+0.0")]   // rounds to zero: the third section
    [InlineData(12.25, "+12.3")]
    public void Percent_GrtFormat(double v, string text)
    {
        Assert.Equal(text, PropellantChart.Percent(v));
    }

    [Fact]
    public void Overlap_TouchingEdgesDoNotCount()
    {
        Assert.False(PropellantChart.Overlap(new Box(0, 0, 10, 10), new Box(10, 0, 10, 10)));
        Assert.True(PropellantChart.Overlap(new Box(0, 0, 10, 10), new Box(9.5, 9.5, 10, 10)));
    }

    [Fact]
    public void Measure_FromTheCaller()
    {
        var p = PropellantChart.Layout(Col(H4831SC), 200, 250, (t, s) => (s * t.Length, s * 2));
        Assert.Equal(26, p.Title!.Box.H);
        // x0 = SW("0.0") + 8 = 30 + 8.
        Assert.Equal(38, p.Plot.X);
    }

    // ---- labels --------------------------------------------------------------------------------------------------

    [Fact]
    public void H4831SC_YLabels_NineToZero_NoneAtTheTop()
    {
        var p = Chart(H4831SC);
        Assert.Equal(["0.9", "0.8", "0.7", "0.6", "0.5", "0.4", "0.3", "0.2", "0.1", "0.0"], Texts(p, LabelKind.YValue));
        var nine = p.Labels.First(l => l.Text == "0.9");
        Assert.Equal(new Box(4, 34 + 19.6 - 6, 18, 12), nine.Box);
    }

    [Fact]
    public void H4831SC_CelsiusLabels_AndDegreeSignLeftOfThem()
    {
        var p = Chart(H4831SC);
        Assert.Equal(["-20", "0", "20", "40", "60"], Texts(p, LabelKind.Celsius));
        var minus20 = p.Labels.First(l => l.Text == "-20");
        Assert.Equal(26 + 14.2 - 9, minus20.Box.X, 9);
        Assert.Equal(20, minus20.Box.Y);
        var deg = Assert.Single(p.Labels, l => l.Kind == LabelKind.CelsiusName);
        Assert.Equal("°C", deg.Text);
        Assert.Equal(minus20.Box.X - 12 - 2, deg.Box.X, 9);
    }

    // The calibration window's chart follows the temperature unit; the ticks stay at -20..60 °C.
    [Fact]
    public void Fahrenheit_LabelsTheSameTicks_InF()
    {
        var p = PropellantChart.Layout(Col(H4831SC), 200, 250, temperature: UnitCatalog.Fahrenheit);
        Assert.Equal(["-4", "32", "68", "104", "140"], Texts(p, LabelKind.Celsius));
        Assert.Equal("°F", Assert.Single(p.Labels, l => l.Kind == LabelKind.CelsiusName).Text);
        var c = Chart(H4831SC);
        Assert.Equal(c.Labels.Where(l => l.Kind == LabelKind.Celsius).Select(l => l.Box.X + l.Box.W / 2),
            p.Labels.Where(l => l.Kind == LabelKind.Celsius).Select(l => l.Box.X + l.Box.W / 2));
        Assert.Equal("°C", Assert.Single(PropellantChart.Layout(Col(H4831SC), 200, 250, temperature: UnitCatalog.Celsius).Labels,
            l => l.Kind == LabelKind.CelsiusName).Text);
    }

    [Fact]
    public void H4831SC_BaPercentLabels_WithGrtDefaults()
    {
        var p = Chart(H4831SC);
        Assert.Equal(["+3.8", "0.0", "-2.1"], Texts(p, LabelKind.BaPercent));
        var hot = p.Labels.First(l => l.Text == "+3.8");
        Assert.Equal(new Box(200 - 8 - 24, 132 - 6, 24, 12), hot.Box);   // right-aligned at x0 + Wp + marginR − 8
        Assert.Equal(new Box(174, hot.Box.Y - 12, 18, 12), Assert.Single(p.Labels, l => l.Kind == LabelKind.BaPercentName).Box);
    }

    [Fact]
    public void BaPercent_OwnCoefficients_Signed()
    {
        var p = Chart(With(("tcc", "0.012"), ("tch", "-0.004")));
        // cold +1.2, hot −0.4: dBa = Ba·(tch − tcc) < 0 → GRT skips the line and its labels.
        Assert.Empty(p.TempLine);
        Assert.Empty(Texts(p, LabelKind.BaPercent));
        var q = Chart(With(("tcc", "-0.0105"), ("tch", "0.0249")));
        Assert.Equal(["+2.5", "0.0", "-1.1"], Texts(q, LabelKind.BaPercent));
    }

    [Fact]
    public void NonNumberCoefficients_GrtDefaults()
    {
        var p = Chart(With(("tcc", "?"), ("tch", "")));
        Assert.Equal(["+3.8", "0.0", "-2.1"], Texts(p, LabelKind.BaPercent));
        Assert.All(p.TempLine, l => Assert.Equal(ChartColour.Text, l.Colour));
    }

    [Fact]
    public void BottomRow_ZeroAndOne_AxisTitleBetween()
    {
        var p = Chart(H4831SC, 800, 1000);
        var zero = Assert.Single(p.Labels, l => l.Kind == LabelKind.XValue && l.Text == "0");
        var one = Assert.Single(p.Labels, l => l.Kind == LabelKind.XValue && l.Text == "1");
        var axis = Assert.Single(p.Labels, l => l.Kind == LabelKind.XName);
        Assert.Equal("Share of powder burnt (z)", axis.Text);
        Assert.True(axis.Box.X > zero.Box.X + zero.Box.W && axis.Box.X + axis.Box.W < one.Box.X);
        Assert.Equal(26 + 742 / 2.0, axis.Box.X + axis.Box.W / 2, 9);
    }

    [Fact]
    public void BottomRow_NarrowChart_AxisTitleShortened()
    {
        var axis = Assert.Single(Chart(H4831SC).Labels, l => l.Kind == LabelKind.XName);
        Assert.Equal("Share of powder burn…", axis.Text);
    }

    [Fact]
    public void YName_AtGrtSpot_LeftOfTopLine()
    {
        var ba = Assert.Single(Chart(H4831SC).Labels, l => l.Kind == LabelKind.YName);
        Assert.Equal(new Box(13 - 9, 34, 18, 12), ba.Box);
    }

    [Theory]
    [InlineData(200, 250)]
    [InlineData(120, 150)]
    [InlineData(800, 1000)]
    [InlineData(60, 90)]
    [InlineData(400, 60)]
    public void NoTwoTextsOverlap_AllInsideTheFrame(double w, double h)
    {
        foreach (var cols in new[] { H4831SC, With(("Ba", "0.9")), With(("Ba", "2")), With(("Ba", "50")) })
        {
            var p = Chart(cols, w, h);
            var all = p.Texts.ToList();
            for (int i = 0; i < all.Count; i++)
            {
                var b = all[i].Box;
                Assert.True(b.X >= 0 && b.Y >= 0 && b.X + b.W <= w && b.Y + b.H <= h, $"{w}×{h} {all[i]}");
                for (int j = i + 1; j < all.Count; j++)
                    Assert.False(PropellantChart.Overlap(b, all[j].Box), $"{w}×{h}: '{all[i].Text}' and '{all[j].Text}'");
            }
        }
    }

    [Fact]
    public void ShortPlot_YLabelsThinned_ZeroKept()
    {
        // 120×150: yGrid 9.6 < 13 → every second label.
        Assert.Equal(["0.8", "0.6", "0.4", "0.2", "0.0"], Texts(Chart(H4831SC, 120, 150), LabelKind.YValue));
    }

    [Fact]
    public void Texts_FromChartTexts_ForLocalisation()
    {
        var p = PropellantChart.Layout(Col(H4831SC), 800, 1000, null,
            new ChartTexts("Anteil umges. Pulver (z)", "Kalibriertes Modell BaΦ(z)", "Temperaturbed. Änderung"));
        Assert.Contains("Anteil umges. Pulver (z)", p.Labels.Select(l => l.Text));
        Assert.Equal(["Kalibriertes Modell BaΦ(z)", "Temperaturbed. Änderung"], Texts(p, LabelKind.Legend));
    }

    // ---- temperature line and legends --------------------------------------------------------------------------

    [Fact]
    public void H4831SC_TempLine_GrtGridPositions_TextColourWithoutOwnCoefficients()
    {
        var p = Chart(H4831SC);
        Assert.Equal(2, p.TempLine.Count);
        // x(−20) = x0 + xratio, x(21) = + 41·xratio/10, x(60) = x0 + 9·xratio; yLow 0.1 row, yMidLow, yMid 0.5 row.
        Pt a = new(40.2, 210.4), b = new(98.42, 171), c = new(153.8, 132);
        AssertPt(a, p.TempLine[0].Points[0]);
        AssertPt(b, p.TempLine[0].Points[1]);
        AssertPt(b, p.TempLine[1].Points[0]);
        AssertPt(c, p.TempLine[1].Points[1]);
        Assert.All(p.TempLine, l => Assert.Equal((ChartColour.Text, ChartStroke.Dotted), (l.Colour, l.Stroke)));
        Assert.Equal(3, p.TempDots.Count);
    }

    static void AssertPt(Pt want, Pt got)
    {
        Assert.Equal(want.X, got.X, 9);
        Assert.Equal(want.Y, got.Y, 9);
    }

    [Theory]
    [InlineData("-0.0105", "0", ChartColour.Tcc, ChartColour.Text)]
    [InlineData("0", "0.0249", ChartColour.Text, ChartColour.Tch)]
    [InlineData("-0.0105", "0.0249", ChartColour.Tcc, ChartColour.Tch)]
    public void TempLine_OwnCoefficient_OwnColour(string tcc, string tch, ChartColour cold, ChartColour hot)
    {
        var p = Chart(With(("tcc", tcc), ("tch", tch)));
        Assert.Equal([cold, hot], p.TempLine.Select(l => l.Colour));
        Assert.Equal([cold, hot], p.LegendLines.Select(l => l.Colour));
    }

    [Fact]
    public void YmaxThree_GrtFlatLine_OneBaPercentLabelLeft()
    {
        // GRT's table has no ymax under 2, so its "ymax < 2" bail never fires. With ymax 3, yMid = round(1.5) rows
        // = yLow: GRT draws a flat line and the three labels on one row; two of them are left out here.
        var p = Chart(With(("Ba", "1")));
        Assert.Equal(3, p.Ymax);
        Assert.Equal(p.TempLine[0].Points[0].Y, p.TempLine[1].Points[1].Y, 9);
        Assert.Equal(["+3.8"], Texts(p, LabelKind.BaPercent));
        Assert.Equal(2, p.LegendLines.Count);
    }

    [Fact]
    public void H4831SC_Legends_ModelTopLeft_TempBottomLeft()
    {
        var p = Chart(H4831SC, 800, 1000);
        Assert.Equal(["Fitted model BaΦ(z)", "Deviation by temp."], Texts(p, LabelKind.Legend));
        Assert.All(p.Labels.Where(l => l.Kind == LabelKind.Legend), l => Assert.Equal(ChartColour.LegendText, l.Colour));
        Assert.Equal([ChartColour.Part1, ChartColour.Part2, ChartColour.Part3], p.Swatches.Select(s => s.Colour));
        Assert.Equal(new Box(28, 39.5, 5, 5), p.Swatches[0].Box);
        Assert.Equal(new Box(46, 36, 114, 12), p.Labels.First(l => l.Text.StartsWith("Fitted")).Box);
        Assert.Equal(new Box(52, 980 - 14, 108, 12), p.Labels.First(l => l.Text.StartsWith("Deviation")).Box);
        Assert.Equal([new Pt(28, 972), new Pt(40, 972), new Pt(48, 972)], p.LegendDots.Select(d => d.At));
        Assert.All(p.LegendLines, l => Assert.Equal(ChartStroke.Dotted, l.Stroke));
    }

    [Fact]
    public void LowPlot_LegendsCollide_TempLegendLeftOut()
    {
        // Hp 26 < two legend rows: the model legend wins; the temperature legend goes with its line and dots.
        var p = Chart(H4831SC, 400, 80);
        Assert.False(p.Empty);
        Assert.Equal(["Fitted model BaΦ(z)"], Texts(p, LabelKind.Legend));
        Assert.Empty(p.LegendLines);
        Assert.Empty(p.LegendDots);
    }

    // ---- every propellant in the DB ----------------------------------------------------------------------------

    internal IEnumerable<(string Name, Func<string, string?> Column)> RealPropellants()
    {
        var path = Path.Combine(Repo.Root, "GordonsReloadingTool.db");
        if (!File.Exists(path) || !Grt.DbCodec.GrtKey.HasGrtPassphrase)
        {
            _out.WriteLine($"skipped: {path} not present");
            yield break;
        }
        using var db = ReloadingDb.Open(path);
        var items = db.Search("propellant", "", 100000);
        Assert.True(items.Count > 200, $"{items.Count} propellants");
        foreach (var item in items)
        {
            var e = db.Entry("propellant", item.Id);
            yield return ($"{item.Maker} {item.Name}", n => e.Get(n));
        }
    }

    [Theory]
    [InlineData(200, 250)]
    [InlineData(800, 1000)]
    public void Sweep_EveryRealPropellant_FiniteInsideNoOverlap(double w, double h)
    {
        int drawn = 0;
        foreach (var (name, col) in RealPropellants())
        {
            var p = PropellantChart.Layout(col, w, h);
            if (!p.Empty) drawn++;
            var pts = p.Curve.Concat(p.TempLine).Concat(p.LegendLines).SelectMany(l => l.Points)
                .Concat(p.Markers.Concat(p.TempDots).Concat(p.LegendDots).Select(d => d.At))
                .Concat(p.Grid.Concat(p.MarkerLines).SelectMany(s => new[] { s.A, s.B }));
            foreach (var pt in pts)
                Assert.True(double.IsFinite(pt.X) && double.IsFinite(pt.Y)
                    && pt.X >= 0 && pt.X <= w && pt.Y >= 0 && pt.Y <= h, $"{name}: {pt}");
            var texts = p.Texts.ToList();
            for (int i = 0; i < texts.Count; i++)
                for (int j = i + 1; j < texts.Count; j++)
                    Assert.False(PropellantChart.Overlap(texts[i].Box, texts[j].Box), $"{name}: '{texts[i].Text}' '{texts[j].Text}'");
        }
        _out.WriteLine($"{drawn} drawn");
    }
    // ---- BNP1 mode: the fixed form function, Ba only ---------------------------------------------------------

    static PropellantPicture Bnp1Chart((string, string)[] cols) =>
        PropellantChart.Layout(Col(cols), 200, 250, form: Grt.Engine.Bnp1Model.FormFunction);

    [Fact]
    public void Bnp1Form_OneCurve_BaTimesForm()
    {
        var p = Bnp1Chart(With(("Ba", "0.59722")));
        Assert.False(p.Empty);
        var line = Assert.Single(p.Curve);
        Assert.Equal(ChartColour.Part1, line.Colour);
        double bottom = p.Plot.Y + p.Plot.H;
        Assert.Equal(p.Plot.X, line.Points[0].X, 6);
        Assert.Equal(bottom - 0.59722 * p.YPerBa, line.Points[0].Y, 6);
        var mid = line.Points.Single(q => Math.Abs(q.X - (p.Plot.X + p.Plot.W * 0.5)) < 1e-9);
        Assert.Equal(bottom - 0.59722 * Grt.Engine.Bnp1Model.FormFunction(0.5) * p.YPerBa, mid.Y, 6);
        Assert.Equal(p.Plot.X + p.Plot.W, line.Points[^1].X, 6);
    }

    [Fact]
    public void Bnp1Form_NoHandlesNoZMarkers_OneSwatch()
    {
        var p = Bnp1Chart(With(("Ba", "0.59722")));
        Assert.Empty(p.Markers);
        Assert.Empty(p.MarkerLines);
        Assert.Equal(ChartColour.Part1, Assert.Single(p.Swatches).Colour);
    }

    [Fact]
    public void Bnp1Form_YRange_FromCurvePeak()
    {
        // f peaks at 1.069 (z = 0.6): Ba 0.74 stays under 0.8 (the 10-row range), Ba 0.75 goes over (the 3-row one)
        var low = Bnp1Chart(With(("Ba", "0.74")));
        var high = Bnp1Chart(With(("Ba", "0.75")));
        Assert.Equal((10, 10), (low.Ymax, low.Step));
        Assert.Equal((3, 2), (high.Ymax, high.Step));
    }

    [Fact]
    public void Bnp1Form_IgnoresGrtFormValues()
    {
        // a0 near 0 puts zb out of reach: GRT's chart is empty, BNP1's does not use a0, z1 or z2
        var cols = With(("Ba", "0.59722"), ("a0", "1e-9"), ("z1", "0.99"), ("z2", "0.2"));
        Assert.True(Chart(cols).Empty);
        Assert.False(Bnp1Chart(cols).Empty);
    }

    [Fact]
    public void Bnp1Form_NoBa_Empty() => Assert.True(Bnp1Chart(With(("Ba", "0"))).Empty);
}
