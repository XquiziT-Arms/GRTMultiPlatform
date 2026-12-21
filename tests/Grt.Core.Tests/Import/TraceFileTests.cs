// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using TestSupport;
using Xunit;

namespace Grt.Core.Tests.Import;

/// <summary>The pressure-trace overlay file: .ptc and .grtrace curves with their
/// samples in bar, GRT's peak rule and the average curve.</summary>
public sealed class TraceFileTests
{
    const double BarPerPsi = 0.06894757293168361;

    [Fact]
    public void Ptc_ShotsBecomeCurves_SamplesInBar()
    {
        var f = TraceFile.Read(ImportFixtures.PressureTrace, "Load A.ptc");
        Assert.Equal(("Load A.ptc", TraceKind.Ptc), (f.Name, f.Kind));
        Assert.Equal(2, f.Curves.Count);
        Assert.Equal([1.42628E-03 * BarPerPsi, 3915.226 * BarPerPsi], f.Curves[0].Bar);
        Assert.Equal(2733 * 0.3048, f.Curves[0].MuzzleVelocity, 9);
        Assert.Equal("1", f.Curves[0].Name);
        Assert.Equal(1, f.Curves[0].PeakIdx);
        Assert.Equal(3915.226 * BarPerPsi, f.Curves[0].PeakPressure, 9);
    }

    [Fact]
    public void Ptc_NoShots_IsInvalid()
    {
        var e = Assert.Throws<InvalidDataException>(() => TraceFile.Read("5.0\r\nBarrel = x\r\n[End Data]\r\n", "a.ptc"));
        Assert.Equal("invalid ptc file, no data found", e.Message);
    }

    [Fact]
    public void GRTrace_RecordBarIsTheCurve()
    {
        const string json = """
            {"Type":"GRTrace","Traces":[
              {"Velocity":"784.25","Color":"#e6c5ee","Record":[{"time":"1","value":"0","bar":"1"},{"time":"2","value":"5","bar":"300.5"}]},
              {"Velocity":"790","Record":[{"bar":"2"},{"bar":"200"},{"bar":"10"}]}]}
            """;
        var f = TraceFile.Read(json, "x.grtrace");
        Assert.Equal(TraceKind.GRTrace, f.Kind);
        Assert.Equal([1, 300.5], f.Curves[0].Bar);
        Assert.Equal((784.25, "#e6c5ee"), (f.Curves[0].MuzzleVelocity, f.Curves[0].Color));
        Assert.Equal(("2", 1, 200.0), (f.Curves[1].Name, f.Curves[1].PeakIdx, f.Curves[1].PeakPressure));
    }

    [Theory]
    [InlineData("""{"Type":"GRTrace","Traces":[]}""")]
    [InlineData("""{"Type":"GRTrace"}""")]
    [InlineData("not json")]
    public void GRTrace_NoTraces_IsInvalid(string json)
    {
        var e = Assert.Throws<InvalidDataException>(() => TraceFile.Read(json, "x.grtrace"));
        Assert.Equal("invalid grtrace file, no traces found", e.Message);
    }

    [Fact]
    public void PeakIndex_RunningMax() => Assert.Equal(2, TraceFile.PeakIndex([0, 5, 9, 4, 1]));

    [Fact]
    public void PeakIndex_PlateauCentre()
    {
        // 9.9, 10, 9.9, 9.85 are all ≥ 0.98·10, so the peak moves from index 2 to the middle of 1..4.
        Assert.Equal(2, TraceFile.PeakIndex([0, 9.9, 10, 9.9, 9.85, 1]));
        Assert.Equal(3, TraceFile.PeakIndex([0, 9.9, 10, 9.9, 9.9, 9.9, 9.9, 1]));
    }

    [Fact]
    public void PeakIndex_PlateauOnOneSide_KeepsPeak() => Assert.Equal(1, TraceFile.PeakIndex([0, 10, 9.9, 9.9, 1]));

    [Fact]
    public void PeakIndex_LaterSampleFiftyOnePast_DoesNotMoveIt()
    {
        var p = new double[120];
        p[10] = 100;
        p[60] = 150;   // 50 past: still moves it
        p[111] = 200;  // 51 past index 60: no longer
        Assert.Equal(60, TraceFile.PeakIndex(p));
    }

    [Fact]
    public void Average_AlignsCurvesAtTheirPeaks()
    {
        var f = TraceFile.Read("""
            {"Traces":[{"Velocity":"800","Record":[{"bar":"0"},{"bar":"10"},{"bar":"2"}]},
                       {"Velocity":"810","Record":[{"bar":"0"},{"bar":"1"},{"bar":"30"},{"bar":"4"}]}]}
            """, "x.grtrace");
        // Peaks at 1 and 2: the first curve shifts one sample right.
        Assert.Equal([0, 0.5, 20, 3], f.Average.Bar);
        Assert.Equal(2, f.Average.PeakIdx);
        Assert.Equal((20.0, 805.0), (f.Average.PeakPressure, f.Average.MuzzleVelocity));
        Assert.Equal("Avg", f.Average.Name);
    }

    [TraceFact]
    public void RealPtc_FiveCurvesOf300()
    {
        var f = TraceFile.Load(Path.Combine(Repo.Root, "validation", "traces", "30-06 HXP77 M2 Ball.ptc"));
        Assert.Equal(5, f.Curves.Count);
        Assert.All(f.Curves, c => Assert.Equal(300, c.Bar.Count));
        Assert.Equal(46929.25 * BarPerPsi, f.Curves[0].PeakPressure, 6);
        Assert.Equal(50, f.Curves[0].PeakIdx);
    }

    [TraceFact]
    public void RealGRTrace_PeaksAsGrt()
    {
        var f = TraceFile.Load(Path.Combine(Repo.Root, "validation", "traces", "DEVA_14981_Clone_x5_Avg_Vel_2590_E__212.grtrace"));
        Assert.Equal([59, 71, 92, 62, 84], f.Curves.Select(c => c.PeakIdx));
        Assert.Equal(3720.268221753498, f.Curves[0].PeakPressure, 9);
    }

    // GRT keeps a group's trace in the load (name escaped, properties, then raw/bar points).
    const string Embedded = """
        <PressureTraceFile name="30-06%20x5.ptc" type="ptc" overlayidx="-1">
          <property name="Barrel" type="string" value="03A4" />
          <PressureTraceCurve>
            <property name="Shot Number" type="string" value="7" />
            <property name="Muzzle Velocity" type="string" value="815.34" />
            <point raw="0" bar="0.5" /><point raw="2.6" bar="3500" /><point raw="8" bar="1000" />
          </PressureTraceCurve>
          <PressureTraceCurve><property name="Shot Number" type="string" value="8" /></PressureTraceCurve>
        </PressureTraceFile>
        """;

    [Fact]
    public void FromXml_GroupTrace_CurvesWithSamples()
    {
        var f = TraceFile.FromXml(System.Xml.Linq.XElement.Parse(Embedded))!;
        Assert.Equal(("30-06 x5.ptc", TraceKind.Ptc), (f.Name, f.Kind));
        var c = Assert.Single(f.Curves);   // the curve without points is left out
        Assert.Equal(("7", 815.34, 1, 3500.0), (c.Name, c.MuzzleVelocity, c.PeakIdx, c.PeakPressure));
        Assert.Equal([0.5, 3500, 1000], c.Bar);
    }

    [Fact]
    public void FromXml_NoSamples_IsNull() =>
        Assert.Null(TraceFile.FromXml(System.Xml.Linq.XElement.Parse("<PressureTraceFile name=\"a\" type=\"grtrace\" />")));

    [Fact]
    public void Appendix_Traces_GroupsThatCarryOne()
    {
        var doc = new LoadDocument(System.Xml.Linq.XDocument.Parse(
            "<GordonsReloadingTool version=\"1\"><InnerBallistikInput><appendix>" +
            "<Measurement index=\"2\" title=\"PT\"><charge name=\"a\" value=\"0.003175\">" + Embedded + "</charge>" +
            "<charge name=\"b\" value=\"0.0032\" /></Measurement>" +
            "</appendix></InnerBallistikInput></GordonsReloadingTool>"));
        var (tab, kg, trace, _) = Assert.Single(LoadAppendix.Traces(doc));
        Assert.Equal(("PT", 0.003175, "30-06 x5.ptc"), (tab, kg, trace.Name));
    }
    // GRT saves each group trace's overlay as overlayidx (the ladder box, CurveFocusIdx
    // numbering: 0 the load, n step n-1, -1 none) and shows it again when the load is opened.
    static LoadDocument TwoTraces(string a, string b) => new(System.Xml.Linq.XDocument.Parse(
        "<GordonsReloadingTool version=\"1\"><InnerBallistikInput><appendix>" +
        "<Measurement index=\"2\" title=\"B\"><charge name=\"b\" value=\"0.0033\">" + Embedded.Replace("overlayidx=\"-1\"", b) + "</charge></Measurement>" +
        "<Measurement index=\"1\" title=\"A\"><charge name=\"a\" value=\"0.0032\">" + Embedded.Replace("overlayidx=\"-1\"", a) + "</charge></Measurement>" +
        "</appendix></InnerBallistikInput></GordonsReloadingTool>"));

    [Fact]
    public void Appendix_OverlayIndexes_InTracesOrder_MissingOrJunkIsNone()
    {
        var doc = TwoTraces("overlayidx=\"2\"", "overlayidx=\"x\"");
        Assert.Equal(["A", "B"], LoadAppendix.Traces(doc).Select(t => t.Tab));
        Assert.Equal([2, -1], LoadAppendix.OverlayIndexes(doc));
        Assert.Equal([-1, 0], LoadAppendix.OverlayIndexes(TwoTraces("", "overlayidx=\"0\"")));
    }

    [Fact]
    public void Appendix_SetOverlayIndexes_WritesThem_AsViewState()
    {
        var doc = TwoTraces("overlayidx=\"-1\"", "overlayidx=\"-1\"");
        var raised = 0;
        doc.ValueChanged += (_, _, _) => raised++;
        LoadAppendix.SetOverlayIndexes(doc, [1, 0]);
        Assert.Equal([1, 0], LoadAppendix.OverlayIndexes(doc));
        Assert.False(doc.Changed);
        Assert.Equal(0, raised);
        Assert.Contains("overlayidx=\"1\"", doc.Snapshot().ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    // GRT marks the load modified when the user picks an overlay; a write that changes nothing marks nothing.
    [Fact]
    public void Appendix_SetOverlayIndexes_MarkChanged_OnlyWhenOneChanges()
    {
        var doc = TwoTraces("overlayidx=\"-1\"", "overlayidx=\"0\"");
        LoadAppendix.SetOverlayIndexes(doc, [-1, 0], markChanged: true);
        Assert.False(doc.Changed);
        LoadAppendix.SetOverlayIndexes(doc, [1, 0], markChanged: true);
        Assert.True(doc.Changed);
    }

    [Fact]
    public void Load_TooLargeFile_IsAnIOException()
    {
        var path = Path.Combine(Path.GetTempPath(), $"big-{Guid.NewGuid():N}.ptc");
        using (var fs = File.Create(path)) fs.SetLength(BoundedFile.MaxBytes + 1);
        try { Assert.ThrowsAny<IOException>(() => TraceFile.Load(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Ptc_ManyShots_CurvesCapped()
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 1; i <= 5000; i++) sb.Append("Shot Number = ").Append(i).Append("\r\n0.1 100\r\n");
        var f = TraceFile.Read(sb.ToString(), "many.ptc");
        Assert.Equal(TraceFile.MaxCurves, f.Curves.Count);
        Assert.Equal("1", f.Curves[0].Name);
    }

    [Fact]
    public void GRTrace_OverflowingNumber_IsNotInfinite()
    {
        var f = TraceFile.Read("{\"Traces\":[{\"Velocity\":1e400,\"Record\":[{\"bar\":1e400},{\"bar\":5}]}]}", "x.grtrace");
        Assert.All(f.Curves[0].Bar, b => Assert.True(double.IsFinite(b)));
        Assert.True(double.IsNaN(f.Curves[0].MuzzleVelocity));
    }

    [Fact]
    public void GRTrace_WithBom_Reads()
    {
        var f = TraceFile.Read("\uFEFF{\"Traces\":[{\"Record\":[{\"bar\":1},{\"bar\":5}]}]}", "a.grtrace");
        Assert.Single(f.Curves);
    }

    [Theory]
    [InlineData("#zzzzzz", null)]
    [InlineData("#12345g", null)]
    [InlineData("#e6c5ee", "#e6c5ee")]
    public void GRTrace_BadColour_IsNull(string color, string? expected)
    {
        var f = TraceFile.Read("{\"Traces\":[{\"Color\":\"" + color + "\",\"Record\":[{\"bar\":1},{\"bar\":5}]}]}", "a.grtrace");
        Assert.Equal(expected, f.Curves[0].Color);
    }
}
