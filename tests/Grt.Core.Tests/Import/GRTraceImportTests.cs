// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

/// <summary>GRTrace .grtrace: a group for each run of traces with the same powder
/// charge, one shot per trace, as GRT imports it.</summary>
public class GRTraceImportTests
{
    const double Grain = 0.00006479891;
    const string Json = ImportFixtures.GRTrace;

    static IReadOnlyList<XElement> Read(string text, string name = "DEVA Clone.grtrace") =>
        GRTraceImport.Read(text, name).Charges;

    [Fact]
    public void GroupPerCharge_MassFromPowderCharge()
    {
        var charges = Read(Json);
        Assert.Equal([2, 1], charges.Select(c => Shots(c).Count));
        Near([49 * Grain, 50 * Grain], charges.Select(c => Num(c, "value")).ToArray());
    }

    // As a tester's GRT-saved load: the group is named after the trace's Name (blank there), its note is
    // GRTrace "file" + the file's BriefDescription, and each shot carries the trace's Designation and BriefDescription.
    [Fact]
    public void NamesAndNotes_AsGRT()
    {
        var charge = Read(Json)[0];
        Assert.Equal(("", "GRTrace", "GRTrace \"DEVA Clone.grtrace\" DEVA Clone"),
            (Attr(charge, "name"), Attr(charge, "source"), Attr(charge, "note")));
        Assert.Equal([("30-06 03A4", "DEVA Clone"), ("30-06 03A4", "DEVA Clone")], Shots(charge).Select(s => (Attr(s, "name"), Attr(s, "note"))));
    }

    [Fact]
    public void TraceName_NamesTheGroup()
    {
        var charge = Read(Ladder, "Ladder (1edit).grtrace")[0];
        Assert.Equal(("Step 1", "GRTrace \"Ladder (1edit).grtrace\" "), (Attr(charge, "name"), Attr(charge, "note")));
    }

    /// <summary>Two traces at 39.5 grain as GRTrace writes them (cut down): Config, Info, Record samples with bar.</summary>
    const string Ladder = """
        {"Config":{"Di":"6.7056","GageFactor":"2.155","name":"6.5%20CM","Nested":{"a":"1"}},
         "Type":"GRTrace","Info":{"Designation":"6.5%20CM","BriefDescription":""},
         "Traces":[
          {"Gage":"OK","DeviceValues":{"BRV":"2600"},"PeakIdx":"1","Designation":"6.5%20CM%20%281%29","BriefDescription":"Run%20N550",
           "PowderCharge":"39.5","pmax_bar":"3572.2807321930536","Color":"#ce84f3","Name":"Step%201","Velocity":"807.81144000000586",
           "Record":[{"time":"1","value":"0","bar":"0"},{"time":"2","value":"1","bar":"50.292299811299131"},{"time":"3","value":"2","bar":"40"}]},
          {"Gage":"OK","PeakIdx":"0","Designation":"6.5%20CM%20%281%29","BriefDescription":"Run%20N550",
           "PowderCharge":"39.5","pmax_bar":"3471.6","Color":"#c0b0a4","Name":"","Velocity":"806.9",
           "Record":[{"time":"1","value":"3","bar":"60"},{"time":"2","value":"1","bar":"10"}]}
         ]}
        """;

    static XElement Trace(XElement charge) => Assert.Single(charge.Elements("PressureTraceFile"));
    static List<(string Name, string Type, string Value)> Props(XElement e) =>
        e.Elements("property").Select(p => ((string)p.Attribute("name")!, (string)p.Attribute("type")!, (string)p.Attribute("value")!)).ToList();

    // GRT keeps the traces of each group in it, after the shots: <PressureTraceFile name type="grtrace"
    // overlayidx="-1">, the file's Config as string properties (nested values skipped), then one curve per trace.
    [Fact]
    public void GroupKeepsItsTraces_AfterTheShots_AsGRT()
    {
        var charge = Assert.Single(Read(Ladder, "Ladder (1edit).grtrace"));
        Assert.Equal(["shot", "shot", "PressureTraceFile"], charge.Elements().Select(e => e.Name.LocalName));
        var file = Trace(charge);
        Assert.Equal(("Ladder%20%281edit%29.grtrace", "grtrace", "-1"),
            ((string)file.Attribute("name")!, (string)file.Attribute("type")!, (string)file.Attribute("overlayidx")!));
        Assert.Equal([("Di", "string", "6.7056"), ("GageFactor", "string", "2.155"), ("name", "string", "6.5 CM")], Props(file));
        Assert.Equal(2, file.Elements("PressureTraceCurve").Count());
    }

    [Fact]
    public void Curve_TraceTypeThenTheTraceValues_ThenVelocityAndPeak_ThenPoints()
    {
        var curve = Trace(Read(Ladder, "Ladder (1edit).grtrace")[0]).Elements("PressureTraceCurve").First();
        Assert.Equal([("TraceType", "string", "grtrace"), ("Gage", "string", "OK"), ("PeakIdx", "string", "1"),
            ("Designation", "string", "6.5 CM (1)"), ("BriefDescription", "string", "Run N550"), ("PowderCharge", "string", "39.5"),
            ("pmax_bar", "string", "3572.2807321930536"), ("Color", "string", "#ce84f3"), ("Name", "string", "Step 1"),
            ("Velocity", "string", "807.81144000000586"),
            ("Muzzle Velocity", "number", "807.81144000000586"), ("Peak Pressure", "number", "3572.2807321930536")], Props(curve));
        Assert.Equal([("0", "0"), ("0", "50.292299811299131"), ("0", "40")],
            curve.Elements("point").Select(p => ((string)p.Attribute("raw")!, (string)p.Attribute("bar")!)));
    }

    [Fact]
    public void ImportedGroup_IsAnOverlayTrace()
    {
        var trace = TraceFile.FromXml(Trace(Read(Ladder, "Ladder (1edit).grtrace")[0]))!;
        Assert.Equal(("Ladder (1edit).grtrace", TraceKind.GRTrace), (trace.Name, trace.Kind));
        Assert.Equal([[0, 50.292299811299131, 40], [60, 10]], trace.Curves.Select(c => c.Bar.ToArray()));
        Assert.Equal(["#ce84f3", "#c0b0a4"], trace.Curves.Select(c => c.Color));
        Assert.Equal(807.81144000000586, trace.Curves[0].MuzzleVelocity, 9);
    }

    [Fact]
    public void TraceWithoutSamples_KeepsItsCurve_WithNoPoints()
    {
        var file = Trace(Read(Json)[0]);
        Assert.Equal([2, 0], file.Elements("PressureTraceCurve").Select(c => c.Elements("point").Count()));
        Assert.Empty(Trace(Read(Json)[1]).Elements("PressureTraceCurve").Single().Elements("point"));
    }

    [Fact]
    public void Shots_VelocityInMs_PeakPressureInBar()
    {
        var charge = Read(Json)[0];
        Near([784.25040000000558, 793.3944000000057], Velocities(charge));
        Near([3720.268221753498, 3690.719826340232], Shots(charge).Select(s => Num(s, "pressure") * LoadAppendix.PressureToBar).ToArray());
    }

    [Fact]
    public void SameChargeLater_StartsANewGroup()
    {
        static string T(int gr) => $$"""{"PowderCharge":"{{gr}}","Velocity":"800","pmax_bar":"3700"}""";
        var charges = Read($$"""{"Traces":[{{T(49)}},{{T(49)}},{{T(48)}},{{T(49)}}]}""");
        Assert.Equal([2, 1, 1], charges.Select(c => Shots(c).Count));
    }

    [Fact]
    public void NoInfo_NoteEndsAfterTheFileName_AsGRT()
    {
        var charge = Read(Json.Replace("\"Info\":{\"Designation\":\"30-06 03A4\",\"BriefDescription\":\"DEVA Clone\",\"Notes\":\"Temp 55F\"},", ""))[0];
        Assert.Equal("GRTrace \"DEVA Clone.grtrace\" ", Attr(charge, "note"));
    }

    [Fact]
    public void NumbersAsJsonNumbers_AlsoRead()
    {
        var charge = Read("""{"Traces":[{"PowderCharge":49.5,"Velocity":800,"pmax_bar":3700}]}""")[0];
        Near([49.5 * Grain], [Num(charge, "value")]);
        Near([800], Velocities(charge));
    }

    [Fact]
    public void NoTracesOrNotJson_NothingImported()
    {
        Assert.Empty(Read("""{"Type":"GRTrace","Traces":[]}"""));
        Assert.Empty(Read("""{"Type":"GRTrace"}"""));
        Assert.Empty(Read("not json"));
        Assert.Empty(Read(""));
        Assert.Empty(Read("[1,2]"));
    }
    [Fact]
    public void OverflowingNumbers_AreZero_NotInfinity()
    {
        var charge = Assert.Single(Read("{\"Traces\":[{\"PowderCharge\":1e400,\"Velocity\":1e400,\"pmax_bar\":1e400}]}"));
        Assert.Equal(0, Num(charge, "value"));
        Assert.Equal([0.0], Velocities(charge));
        Assert.Equal(0, Num(Shots(charge)[0], "pressure"));
    }
}
