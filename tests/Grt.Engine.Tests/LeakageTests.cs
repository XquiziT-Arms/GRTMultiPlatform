// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace Grt.Engine.Tests;

public sealed class LeakageTests
{
    // Binary-exact geometry: bullet base at rest 0.0625 m from the bolt face, xe 0.5 m, so xeEff = 0.4375 m.
    static Work Geo(double dz = 0.00907) => new() { Dz = dz, Aeff = 6.4e-5, xe = 0.5, caselen = 0.0625, gdepth = 0 };

    static Leak Set(int type, double pos, double w, double h = 0, Work? work = null)
    {
        var l = new Leak { Type = type, Position = pos, Width = w, Height = h };
        l.Setup(work ?? Geo());
        return l;
    }

    // ---- areas (groove Ø 9.07 mm) ----

    [Fact] public void Area_Gap() => Assert.Equal(4.274, Set(Leak.Gap, 0.25, 0.00015).Area * 1e6, 3);
    [Fact] public void Area_RoundHole_Circle() => Assert.Equal(12.566, Set(Leak.HoleRound, 0.25, 0.004).Area * 1e6, 3);
    [Fact] public void Area_RoundHole_Ellipse() => Assert.Equal(6.283, Set(Leak.HoleRound, 0.25, 0.004, 0.002).Area * 1e6, 3);
    [Fact] public void Area_SquareHole() => Assert.Equal(15, Set(Leak.HoleSquare, 0.25, 0.003, 0.005).Area * 1e6, 9);
    [Fact] public void Area_Slot() => Assert.Equal(88.67, Set(Leak.Slot, 0.25, 0.010, 0.002).Area * 1e6, 2);

    // ---- checks, keys in GRT's order ----

    [Fact] public void Valid_NoErrors() => Assert.False(Set(Leak.Gap, 0.25, 0.00015).HasError);
    [Fact] public void RoundHole_NoHeight_IsNoError() => Assert.Empty(Set(Leak.HoleRound, 0.25, 0.002).Errors);
    [Fact] public void NoGrooveDiameter_Dz() => Assert.Equal(["Dz"], Set(Leak.Gap, 0.25, 0.00015, 0, Geo(0)).Errors);
    [Fact] public void BeforeTheBulletBase_Position() => Assert.Equal(["position"], Set(Leak.Gap, 0.05, 0.00015).Errors);
    [Fact] public void PastTheMuzzle_Position() => Assert.Equal(["position"], Set(Leak.HoleRound, 0.45, 0.1).Errors);
    [Fact] public void NoWidth_Width() => Assert.Equal(["width"], Set(Leak.Gap, 0.25, 0).Errors);
    [Fact] public void Square_NoHeight_Height() => Assert.Equal(["height"], Set(Leak.HoleSquare, 0.25, 0.002).Errors);
    [Fact] public void Slot_NoHeight_Height() => Assert.Equal(["height"], Set(Leak.Slot, 0.25, 0.005).Errors);
    [Fact] public void Slot_DeeperThanTheRadius_Height() => Assert.Equal(["height"], Set(Leak.Slot, 0.25, 0.005, 0.005).Errors);

    [Fact]
    public void AllErrors_InGrtsOrder() =>
        Assert.Equal(["Dz", "position", "width", "height"], Set(Leak.HoleSquare, 0.05, 0, 0, Geo(0)).Errors);

    [Fact]
    public void AreaIsComputed_EvenWithAnError() => Assert.Equal(15, Set(Leak.HoleSquare, 0.05, 0.003, 0.005).Area * 1e6, 9);

    // ---- setup ----

    [Fact]
    public void Setup_BulletTravelCoordinates()
    {
        var l = Set(Leak.Gap, 0.25, 0.00015);
        Assert.Equal(0.25 - 0.0625, l.XsPos, 15);
        Assert.Equal(0.25 - 0.0625 + 0.00015, l.XePos, 15);
    }

    [Fact]
    public void Setup_EndingAtTheMuzzle_IsValid_AndEndsAtXeEff()
    {
        var l = Set(Leak.HoleRound, 0.375, 0.125);   // 0.375 + 0.125 = xe exactly
        Assert.False(l.HasError);
        Assert.Equal(0.3125, l.XsPos);
        Assert.Equal(0.4375, l.XePos);
    }

    [Fact]
    public void Setup_NoWidth_LeavesBothZero()
    {
        var l = Set(Leak.Gap, 0.25, 0);
        Assert.Equal(0, l.XsPos);
        Assert.Equal(0, l.XePos);
    }

    [Fact]
    public void Setup_ClearsTimes()
    {
        var l = new Leak { Type = Leak.Gap, Position = 0.25, Width = 0.00015, XsTime = 1, XeTime = 2 };
        l.Setup(Geo());
        Assert.Equal(0, l.XsTime);
        Assert.Equal(0, l.XeTime);
    }

    [Fact]
    public void Copy_LeavesTimesAndIndex()
    {
        var l = Set(Leak.Slot, 0.25, 0.010, 0.002);
        l.Name = "A"; l.Descr = "d"; l.XsTime = 1; l.XeTime = 2; l.Index = 4;
        var c = l.Copy();
        Assert.Equal((l.Type, l.Name, l.Descr, l.Position, l.Width, l.Height, l.Area, l.XsPos, l.XePos),
            (c.Type, c.Name, c.Descr, c.Position, c.Width, c.Height, c.Area, c.XsPos, c.XePos));
        Assert.Equal((0.0, 0.0, -1), (c.XsTime, c.XeTime, c.Index));
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "1")]
    public void NameDefault_AsGrt(int index, string name) => Assert.Equal(name, Leak.NameDefault(index));

    // ---- parse ----

    internal static string LeakXml(int type, double posMm, double widthMm, double heightMm = 0, string name = "A") =>
        string.Create(CultureInfo.InvariantCulture,
            $"""
            <leakage>
              <var name="type" value="{type}" unit="" type="number" descr="" />
              <var name="name" value="{name}" unit="" type="string" descr="" />
              <var name="descr" value="" unit="" type="string" descr="" />
              <var name="position" value="{posMm}" unit="mm" type="decimal" descr="" />
              <var name="width" value="{widthMm}" unit="mm" type="decimal" descr="" />
              <var name="height" value="{heightMm}" unit="mm" type="decimal" descr="" />
            </leakage>
            """);

    internal static XDocument BaseLoad(params string[] leaks)
    {
        var doc = XDocument.Load(Path.Combine(Reference.RepoRoot, "validation", "loads", "000 6.5 CM 144 H4350.grtload"));
        if (leaks.Length > 0)
            Gun(doc).Add(XElement.Parse("<leakagegroup>" + string.Concat(leaks) + "</leakagegroup>"));
        return doc;
    }

    /// <summary>The load's &lt;gun&gt; section: GRT reads the group only there (captures 027–033 vs the same
    /// group directly under InnerBallistikInput, which GRT ignored).</summary>
    internal static XElement Gun(XDocument doc) => doc.Root!.Element("InnerBallistikInput")!.Element("gun")!;

    [SampleFact]
    public void Parse_GroupOutsideTheGunSection_IsIgnored()
    {
        var doc = BaseLoad();
        doc.Root!.Element("InnerBallistikInput")!.Add(XElement.Parse("<leakagegroup>" + LeakXml(Leak.HoleRound, 300, 2) + "</leakagegroup>"));
        Assert.Null(GrtLoad.Parse(doc).W.Leakage);
    }

    [SampleFact]
    public void Parse_NoGroup_IsNull() => Assert.Null(GrtLoad.Parse(BaseLoad()).W.Leakage);

    [SampleFact]
    public void Parse_EmptyGroup_IsEmpty()
    {
        var doc = BaseLoad();
        Gun(doc).Add(new XElement("LeakageGroup"));
        Assert.Empty(GrtLoad.Parse(doc).W.Leakage!);
    }

    [SampleFact]
    public void Parse_ReadsEveryVar_InMm_IgnoringTheUnit()
    {
        var xml = LeakXml(Leak.HoleSquare, 300, 2, 3, "B").Replace("unit=\"mm\"", "unit=\"in\"");
        var l = Assert.Single(GrtLoad.Parse(BaseLoad(xml)).W.Leakage!);
        Assert.Equal((Leak.HoleSquare, "B", ""), (l.Type, l.Name, l.Descr));
        Assert.Equal(0.3, l.Position, 15);
        Assert.Equal(0.002, l.Width, 15);
        Assert.Equal(0.003, l.Height, 15);
    }

    [SampleFact]
    public void Parse_JunkIsZero_UnknownNamesIgnored()
    {
        var xml = LeakXml(Leak.Gap, 300, 2).Replace("value=\"300\"", "value=\"abc\"")
            .Replace("</leakage>", "<var name=\"colour\" value=\"red\" /></leakage>");
        var l = Assert.Single(GrtLoad.Parse(BaseLoad(xml)).W.Leakage!);
        Assert.Equal(0, l.Position);
        Assert.Equal(0.002, l.Width, 15);
    }

    [SampleFact]
    public void Parse_Type_TruncatesAsCInt()   // CInt truncates (verified in step 2)
    {
        var xml = LeakXml(Leak.Gap, 300, 2).Replace("name=\"type\" value=\"0\"", "name=\"type\" value=\"2.7\"");
        Assert.Equal(Leak.HoleSquare, Assert.Single(GrtLoad.Parse(BaseLoad(xml)).W.Leakage!).Type);
    }

    // ---- compute_BaseValues ----

    [SampleFact]
    public void BaseValues_CopyOnlyErrorFreeLeaks_IndexInGroup()
    {
        var (w, p) = GrtLoad.Parse(BaseLoad(LeakXml(Leak.HoleRound, 30, 2), LeakXml(Leak.Gap, 50.514, 0.15, 0, "B")));
        var s = new Solver(w, p, null);
        s.ComputeBaseValues();
        var c = Assert.Single(s.R.Leakage);
        Assert.Equal(("B", 1), (c.Name, c.Index));
        Assert.NotSame(w.Leakage![1], c);
        Assert.True(w.Leakage![0].HasError);
    }

    [SampleFact]
    public void BaseValues_NoGroup_EmptyResultLeakage()
    {
        var (w, p) = GrtLoad.Parse(BaseLoad());
        var s = new Solver(w, p, null);
        s.ComputeBaseValues();
        Assert.Empty(s.R.Leakage);
    }

    // ---- fn_pLoss ----

    static Result Run(XDocument doc)
    {
        var (w, p) = GrtLoad.Parse(doc);
        var s = new Solver(w, p, null);
        s.ComputeMain();
        return s.R;
    }

    static void SameCurve(Result a, Result b)
    {
        Assert.Equal(a.Points.Count, b.Points.Count);
        Assert.Equal(a.MuzzleVelocity, b.MuzzleVelocity);
        Assert.Equal(a.MaxPressure, b.MaxPressure);
        for (int i = 0; i < a.Points.Count; i++) Assert.Equal(a.Points[i].pressure, b.Points[i].pressure);
    }

    [SampleFact]
    public void Gap_LowersVelocity_AndLatchesItsTimes()
    {
        var none = Run(BaseLoad());
        var gap = Run(BaseLoad(LeakXml(Leak.Gap, 50.514, 0.15)));
        Assert.True(gap.MuzzleVelocity < none.MuzzleVelocity, $"{gap.MuzzleVelocity} !< {none.MuzzleVelocity}");
        Assert.True(gap.pLossMc > 0);
        var l = Assert.Single(gap.Leakage);
        Assert.True(l.XsTime > 0);
        Assert.InRange(l.XeTime, l.XsTime, gap.MuzzleTime);
        Assert.False(gap.pLossFullBeforeMuzzle);
    }

    [SampleFact]
    public void ErroredLeak_SameAsNone() => SameCurve(Run(BaseLoad()), Run(BaseLoad(LeakXml(Leak.HoleRound, 30, 2))));

    [SampleFact]
    public void AllLeaksErrored_SameAsNone()
    {
        var doc = BaseLoad(LeakXml(Leak.Gap, 50.514, 0.15), LeakXml(Leak.HoleRound, 300, 2));
        var dz = doc.Descendants("input").Single(i => (string?)i.Attribute("name") == "Dz");
        var noLeak = BaseLoad();
        noLeak.Descendants("input").Single(i => (string?)i.Attribute("name") == "Dz").SetAttributeValue("value", "0");
        dz.SetAttributeValue("value", "0");
        var r = Run(doc);
        Assert.Empty(r.Leakage);
        SameCurve(Run(noLeak), r);
    }

    [SampleFact]
    public void EmptyGroup_SameAsNone()
    {
        var doc = BaseLoad();
        Gun(doc).Add(new XElement("leakagegroup"));
        SameCurve(Run(BaseLoad()), Run(doc));
    }

    [SampleFact]
    public void SecondRun_SameAsFirst()
    {
        var (w, p) = GrtLoad.Parse(BaseLoad(LeakXml(Leak.HoleRound, 300, 2)));
        var a = new Solver(w, p, null); a.ComputeMain();
        var b = new Solver(w, p, null); b.ComputeMain();
        SameCurve(a.R, b.R);
        Assert.Equal(a.R.Leakage[0].XsTime, b.R.Leakage[0].XsTime);
    }

    // A leak big enough to empty the barrel's gas still gives finite recoil/outflow values
    [SampleTheory]
    [InlineData(Leak.Gap, 50.6, 300, 0)]
    [InlineData(Leak.HoleRound, 52, 5, 0)]
    [InlineData(Leak.HoleRound, 51, 400, 3)]   // valid, muzzle pressure ~1e-247: the gas is all but gone
    [InlineData(Leak.HoleSquare, 51, 400, 3)]
    public void HugeLeak_SummaryIsFinite(int type, double pos, double width, double height)
    {
        var r = Run(BaseLoad(LeakXml(type, pos, width, height)));
        // an invalid result is not shown; a valid one must be finite throughout
        Assert.True(r.invalidData || Solver.SummaryFinite(r));
        Assert.True(double.IsFinite(r.OutflowVelocity) && double.IsFinite(r.RecoilImpulse));
    }
}
