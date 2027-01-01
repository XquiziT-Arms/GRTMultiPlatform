// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>A load's trued BC: kept beside the projectile's own BCs (never in place of them), through a save and open,
/// through Gordon's Reloading Tool (the GMP fields note), absent from loads that were never trued, and copied into a user
/// projectile entry on request.</summary>
public sealed class LoadTruedBcTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtcore-trued-").FullName;
    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string PathOf(string name = "load.grtload") => Path.Combine(_tmp, name);

    static LoadDocument Load()
    {
        var doc = LoadDocument.CreateNew();
        doc.Set("projectile", "mname", "Sierra");
        doc.Set("projectile", "pname", "175 gr MatchKing");
        doc.Set("projectile", "lotid", "L42");
        doc.Set("projectile", "g1bc", "0.505", "", "decimal");
        doc.Set("projectile", "g7bc", "0.243", "", "decimal");
        return doc;
    }

    static readonly TruedBc G7Speeds = new(0.2517, true, LoadTruedBc.Speeds, "2027-01-01");

    static IEnumerable<string> TruedInputs(XDocument x) =>
        x.Descendants("input").Select(i => (string?)i.Attribute("name") ?? "").Where(n => n.StartsWith("truedbc", StringComparison.Ordinal));

    [Fact]
    public void Set_Read_KeepsTheProjectilesOwnBcs()
    {
        var doc = Load();
        Assert.Null(LoadTruedBc.Read(doc));
        Assert.True(LoadTruedBc.Set(doc, G7Speeds));
        Assert.Equal(G7Speeds, LoadTruedBc.Read(doc));
        Assert.Equal(0.243, doc.GetNumber("projectile", "g7bc"), 12);
        Assert.Equal(0.505, doc.GetNumber("projectile", "g1bc"), 12);
        Assert.Equal("sierra|175 gr matchking|l42", doc.Get("projectile", LoadTruedBc.BulletName));
        Assert.True(doc.Changed);

        // one undo step takes the whole truing back
        doc.Undo();
        Assert.Null(LoadTruedBc.Read(doc));
        Assert.Null(doc.Get("projectile", LoadTruedBc.BcName));

        // a new truing replaces the old one
        LoadTruedBc.Set(doc, G7Speeds);
        var g1 = new TruedBc(0.4912, false, LoadTruedBc.Drops, "2027-01-02");
        LoadTruedBc.Set(doc, g1);
        Assert.Equal(g1, LoadTruedBc.Read(doc));
    }

    [Fact]
    public void Set_RoundsToFourPlaces_AndRefusesALockedLoad()
    {
        var doc = Load();
        LoadTruedBc.Set(doc, G7Speeds with { Bc = 0.251749999 });
        Assert.Equal(0.2517, LoadTruedBc.Read(doc)!.Bc, 12);
        doc.Locked = true;
        Assert.False(LoadTruedBc.Set(doc, G7Speeds with { Bc = 0.3 }));
        Assert.Equal(0.2517, LoadTruedBc.Read(doc)!.Bc, 12);
    }

    [Fact]
    public void Read_IgnoresATruedBcForAnotherProjectile()
    {
        var doc = Load();
        LoadTruedBc.Set(doc, G7Speeds);
        doc.Set("projectile", "pname", "168 gr MatchKing");
        Assert.Null(LoadTruedBc.Read(doc));
        doc.Set("projectile", "pname", "175 GR MatchKing ");   // case and spaces don't matter
        Assert.NotNull(LoadTruedBc.Read(doc));
    }

    [Theory]
    [InlineData("0", "G7")]
    [InlineData("-0.2", "G7")]
    [InlineData("abc", "G7")]
    [InlineData("0.25", "G5")]
    [InlineData("0.25", "")]
    public void Read_IgnoresBrokenValues(string bc, string model)
    {
        var doc = Load();
        LoadTruedBc.Set(doc, G7Speeds);
        doc.Set("projectile", LoadTruedBc.BcName, bc);
        doc.Set("projectile", LoadTruedBc.ModelName, model);
        Assert.Null(LoadTruedBc.Read(doc));
    }

    [Fact]
    public void Remove_DropsEveryTruedInput()
    {
        var doc = Load();
        LoadTruedBc.Set(doc, G7Speeds);
        LoadTruedBc.Remove(doc);
        Assert.Null(LoadTruedBc.Read(doc));
        foreach (var name in new[] { LoadTruedBc.BcName, LoadTruedBc.ModelName, LoadTruedBc.MethodName, LoadTruedBc.DateName, LoadTruedBc.BulletName })
            Assert.Null(doc.Get("projectile", name));
    }

    [Fact]
    public void SaveOpen_RoundTrip()
    {
        var doc = Load();
        LoadTruedBc.Set(doc, G7Speeds);
        GrtLoadFile.Save(doc, PathOf());
        var back = GrtLoadFile.Open(PathOf());
        Assert.Equal(G7Speeds, LoadTruedBc.Read(back));
        Assert.Equal(0.243, back.GetNumber("projectile", "g7bc"), 12);
        Assert.Equal(5, TruedInputs(XDocument.Load(PathOf())).Count());
    }

    [Fact]
    public void NeverTrued_NothingIsWritten()
    {
        GrtLoadFile.Save(Load(), PathOf());
        var x = XDocument.Load(PathOf());
        Assert.Empty(TruedInputs(x));
        Assert.DoesNotContain("Trued BC", Uri.UnescapeDataString(x.ToString()));
        // and a load saved again without a truing is the same file
        GrtLoadFile.Save(GrtLoadFile.Open(PathOf()), PathOf("again.grtload"));
        Assert.True(XNode.DeepEquals(XDocument.Load(PathOf(), LoadOptions.PreserveWhitespace),
            XDocument.Load(PathOf("again.grtload"), LoadOptions.PreserveWhitespace)));
    }

    /// <summary>Gordon's Reloading Tool drops the inputs it doesn't know; the GMP fields note brings them back.</summary>
    [Fact]
    public void ThroughGordons_TheNoteBringsItBack()
    {
        var doc = Load();
        LoadTruedBc.Set(doc, new TruedBc(0.4912, false, LoadTruedBc.Drops, "2027-01-02"));
        GrtLoadFile.Save(doc, PathOf());
        var x = XDocument.Load(PathOf(), LoadOptions.PreserveWhitespace);
        x.Descendants("input").Where(i => ((string?)i.Attribute("name") ?? "").StartsWith("truedbc", StringComparison.Ordinal)).Remove();
        x.Save(PathOf());
        var back = GrtLoadFile.Open(PathOf());
        Assert.Equal(new TruedBc(0.4912, false, LoadTruedBc.Drops, "2027-01-02"), LoadTruedBc.Read(back));
    }

    [Fact]
    public void UserEntry_CopiesTheBullet_WithTheTruedBc()
    {
        var doc = Load();
        var entry = LoadTruedBc.UserEntry(doc, G7Speeds, n => n + " (trued BC)", "G7 BC 0.2517 trued from speeds on 2027-01-01.");
        Assert.Equal("175 gr MatchKing (trued BC)", entry.Get("pname"));
        Assert.Equal(0.2517, double.Parse(entry.Get("g7bc"), CultureInfo.InvariantCulture), 12);
        Assert.Equal(0.505, double.Parse(entry.Get("g1bc"), CultureInfo.InvariantCulture), 12);
        Assert.Equal("G7 BC 0.2517 trued from speeds on 2027-01-01.", entry.Get("descr"));
        // the load itself is untouched
        Assert.Equal("175 gr MatchKing", doc.Get("projectile", "pname"));
        Assert.Equal(0.243, doc.GetNumber("projectile", "g7bc"), 12);
        Assert.Null(LoadTruedBc.Read(doc));
    }
}
