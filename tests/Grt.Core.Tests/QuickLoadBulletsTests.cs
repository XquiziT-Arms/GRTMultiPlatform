// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>QuickLOAD bullet lists (.bul). Every row here is made up for the test; no QuickLOAD data.</summary>
public sealed class QuickLoadBulletsTests
{
    /// <summary>A made-up row: name, weight gr, length in, tail diameters/length mm, drag model, tail type, diameter in,
    /// BC, BC, …, shot-start pressure MPa (column 21).</summary>
    static string Row(string name, string mass = "175", string len = "1.240", string drag = "G1", string bc = "0.505",
        string dia = ".308", string pressure = "25", string tailB = "6.10", string tailA = "7.82", string tailH = "3.50")
    {
        var f = new string[21];
        Array.Fill(f, "");
        (f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[10], f[20]) =
            (name, mass, len, tailB, tailA, tailH, drag, "1", dia, bc, pressure);
        return "\"" + string.Join("\",\"", f) + "\"";
    }

    static string List(params string[] rows) => "; made-up list\r\n\" 3 [bullet]\",\"x\",\"x\",\"x\",\"x\",\"x\",\"x\",\"x\",\"x\"\r\n" + string.Join("\r\n", rows);

    static QuickLoadBulletList Parse(string text, IEnumerable<string>? makers = null, Func<string, bool>? taken = null) =>
        QuickLoadBullets.Parse(text, "testmaker.bul", makers, taken);

    [Fact]
    public void Row_BecomesAProjectile_InGmpUnits()
    {
        var b = Assert.Single(Parse(List(Row(".308, 175, Testmaker Match #1234 smax: 1.5"))).Bullets).Entry;
        Assert.Equal("Testmaker", b.Get("mname"));
        Assert.Equal("Match #1234", b.Get("pname"));
        Assert.Equal(".308", b.Get("caliber"));
        Assert.Equal("7.82", b.Get("gdia"));
        Assert.Equal("31.5", b.Get("glen"));          // 1.240 in
        Assert.Equal("175", b.Get("gmass"));
        Assert.Equal("250", b.Get("gpressure"));      // 25 MPa
        Assert.Equal("1.5", b.Get("gdepthmax"));
        Assert.Equal("6.1", b.Get("gtaildiaB"));
        Assert.Equal("0.505", b.Get("g1bc"));
        Assert.Equal("0", b.Get("g7bc"));
        Assert.Equal(QuickLoadBullets.Status, b.Get("status"));
        Assert.Contains("testmaker.bul", b.Get("descr"));
    }

    [Fact]
    public void G1AndG7Rows_OfOneBullet_BecomeOneEntry()
    {
        var list = Parse(List(Row(".308, 175, Match 1234"), Row(".308, 175, Match 1234 G7", drag: "G7", bc: "0.259")));
        var b = Assert.Single(list.Bullets).Entry;
        Assert.Equal("Match 1234", b.Get("pname"));
        Assert.Equal("0.505", b.Get("g1bc"));
        Assert.Equal("0.259", b.Get("g7bc"));
    }

    [Fact]
    public void MissingValues_GetDefaults_AndAreNamed()
    {
        var b = Assert.Single(Parse(List(Row("Plain", tailB: "", tailA: "", tailH: "", bc: "0", pressure: ""))).Bullets);
        Assert.Equal(["gtaildiaB", "gtaildiaA", "gtailh", "bc", "gpressure"], b.Missing);
        Assert.Equal("0", b.Entry.Get("gtailh"));
        Assert.Equal("250", b.Entry.Get("gpressure"));
        Assert.Equal("0", b.Entry.Get("g1bc"));
    }

    [Fact]
    public void RowsWithoutWeightLengthOrDiameter_AreLeftOut()
    {
        var list = Parse(List(Row("Good"), Row("No weight", mass: ""), Row("No length", len: "0"), Row("No dia", dia: "")));
        Assert.Equal("Good", Assert.Single(list.Bullets).Entry.Get("pname"));
        Assert.Equal(3, list.LeftOut);
    }

    [Fact]
    public void DecimalCommas_AreRead()
    {
        var b = Assert.Single(Parse(List(Row("Comma", mass: "155,5", len: "1,2"))).Bullets).Entry;
        Assert.Equal("155.5", b.Get("gmass"));
        Assert.Equal("30.48", b.Get("glen"));
        Assert.Null(QuickLoadBullets.Number(".9.73"));
    }

    [Fact]
    public void Windows1252Files_AreDecoded()
    {
        var bytes = Encoding.Latin1.GetBytes(List(Row("M\u00fcller Spitz")));
        Assert.Contains("M\u00fcller Spitz", QuickLoadBullets.Decode(bytes));
        Assert.Equal("Plain", QuickLoadBullets.Decode(Encoding.UTF8.GetBytes("\uFEFFPlain")));
    }

    [Fact]
    public void Maker_ComesFromTheDatabase_OrTheFileName()
    {
        string[] makers = ["Sierra", "Sellier-Bellot"];
        var b = Assert.Single(Parse(List(Row(".308, 175, Sierra MatchKing #2275")), makers).Bullets).Entry;
        Assert.Equal(("Sierra", "MatchKing #2275"), (b.Get("mname"), b.Get("pname")));
        Assert.Equal("Sellier-Bellot", QuickLoadBullets.FileMaker("sellier_bellot.bul", makers));
        Assert.Equal("Some maker", QuickLoadBullets.FileMaker("some_maker.bul", makers));
    }

    [Fact]
    public void RepeatedNames_GetCaliberAndWeight_TakenOnesToo_NoCopyN()
    {
        var list = Parse(List(Row(".308, 150, HP", mass: "150"), Row(".308, 175, HP"), Row(".224, 77, Solo", dia: ".224", mass: "77")),
            taken: k => k == DbEntry.RowKey("projectile", "Testmaker", "Solo", ""));
        Assert.Equal(["HP .308 150gr", "HP .308 175gr", "Solo .224 77gr"], list.Bullets.Select(b => b.Entry.Get("pname")));
    }

    [Fact]
    public void SameBulletTwice_IsTakenOnce_DifferentValues_AreNumbered()
    {
        var list = Parse(List(Row("Twin"), Row("Twin"), Row("Twin", bc: "0.510")));
        Assert.Equal(["Twin .308 175gr 31.5mm", "Twin .308 175gr 31.5mm (2)"], list.Bullets.Select(b => b.Entry.Get("pname")));
    }

    [Fact]
    public void SameValues_IgnoresDatesAndNotes()
    {
        var a = Assert.Single(Parse(List(Row("A"))).Bullets).Entry;
        Assert.True(QuickLoadBullets.SameValues(a, a.With("cdate", "2020-01-01").With("descr", "mine").With("glen", "31.50")));
        Assert.False(QuickLoadBullets.SameValues(a, a.With("g1bc", "0.5")));
    }

    [Fact]
    public void Match_FindsTheDatabaseBullet_ByCodeOrLength()
    {
        var b = Assert.Single(Parse(List(Row(".308, 175, Testmaker Match #1234"))).Bullets).Entry;
        int reads = 0;
        var byCode = new QuickLoadBullets.KnownBullet("Testmaker Bullets", "MK 1234", 7.82, 175, () => { reads++; return 0; });
        var byLength = new QuickLoadBullets.KnownBullet("Testmaker", "Match", 7.83, 175.05, () => 31.6);
        var wrongWeight = new QuickLoadBullets.KnownBullet("Testmaker", "Match 1234", 7.82, 168, () => 31.5);
        Assert.Same(byCode, QuickLoadBullets.Match(b, [byLength, byCode]));
        Assert.Same(byLength, QuickLoadBullets.Match(b, [byLength, wrongWeight]));
        Assert.Null(QuickLoadBullets.Match(b, [wrongWeight]));
        Assert.Null(QuickLoadBullets.Match(b.With("mname", "Elsewhere"), [byCode, byLength]));
        Assert.Equal(0, reads);
    }

    [Fact]
    public void Match_OtherCodeOrOtherWords_IsAnotherBullet_SpacedOrPrefixedCodesAreTheSame()
    {
        static UserEntry One(string name) => Assert.Single(Parse(List(Row(".308, 175, Testmaker " + name))).Bullets).Entry;
        static QuickLoadBullets.KnownBullet Known(string name) => new("Testmaker", name, 7.82, 175, () => 31.5);
        Assert.Null(QuickLoadBullets.Match(One("LTB #22425"), [Known("OTM Tactical 22101")]));   // two codes, not alike
        Assert.Null(QuickLoadBullets.Match(One("Super Penetr."), [Known("HDB Universal")]));     // same size, no shared word
        Assert.NotNull(QuickLoadBullets.Match(One("Match 308 175gr"), [Known("Match .308 175gr")])); // caliber and weight aren't codes
        Assert.NotNull(QuickLoadBullets.Match(One("MTAC 308 182"), [Known("CutEDGE-MTAC308182")]));
        Assert.NotNull(QuickLoadBullets.Match(One("VLD #30401"), [Known("VLD Target30401")]));
        Assert.NotNull(QuickLoadBullets.Match(One("J36"), [Known("Hunter")]));                    // a name without words
    }

    [Fact]
    public void IsBulletList_ByExtension()
    {
        Assert.True(QuickLoadBullets.IsBulletList("x/Berger.BUL"));
        Assert.False(QuickLoadBullets.IsBulletList("x/mine.projectile"));
    }
}
