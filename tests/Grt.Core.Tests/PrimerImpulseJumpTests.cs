// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The Primer Impulse Jump (gjump) changes the results for a straight-wall case
/// only; any other case, or one that can't be told, keeps the value in the file and is computed without it.</summary>
public class PrimerImpulseJumpTests
{
    static readonly Settings S = new() { HalfNodes = true };

    /// <summary>The 30-06 validation load (a bottleneck: L1 and P2 given) with <paramref name="jumpMm"/>; with
    /// <paramref name="straight"/> its caliberfile loses the shoulder (L1, P2 0) and nothing else changes.</summary>
    static XDocument Load(double jumpMm, bool straight)
    {
        var doc = XDocument.Load(Repo.Load("000 30-06"));
        var gun = doc.Descendants("gun").Single();
        gun.Elements("input").Where(i => (string?)i.Attribute("name") == "gjump").Remove();   // this old load has none
        gun.Add(new XElement("input", new XAttribute("name", "gjump"),
            new XAttribute("value", jumpMm.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new XAttribute("unit", "mm"), new XAttribute("type", "decimal")));
        if (straight)
            foreach (var v in doc.Descendants("caliberfile").Elements("var")
                         .Where(v => (string?)v.Attribute("name") is "L1" or "P2"))
                v.SetAttributeValue("value", "0.00");
        return doc;
    }

    static void AssertSame(Result a, Result b)
    {
        Assert.Equal(a.Points.Count, b.Points.Count);
        foreach (var f in typeof(Result).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (f.Name is nameof(Result.Points) or nameof(Result.Leakage)) continue;
            Assert.True(Equals(f.GetValue(a), f.GetValue(b)), f.Name);
        }
    }

    [SampleFact]
    public void StraightWall_JumpLowersThePressure()
    {
        var none = Interior.Run(Load(0, straight: true), S);
        var jump = Interior.Run(Load(0.5, straight: true), S);
        Assert.False(jump.invalidData);
        Assert.True(jump.gjumpTime > 0);
        Assert.True(jump.MaxPressure < none.MaxPressure, $"{jump.MaxPressure} < {none.MaxPressure}");
        Assert.True(jump.MuzzleVelocity < none.MuzzleVelocity, $"{jump.MuzzleVelocity} < {none.MuzzleVelocity}");
    }

    [SampleFact]
    public void StraightWall_NoJump_SameResultsAsBefore()
    {
        AssertSame(Interior.Run(Load(0, straight: false), S), Interior.Run(Load(0, straight: true), S));
    }

    [SampleFact]
    public void Bottleneck_JumpInTheFile_IsIgnored()
    {
        var doc = Load(0.5, straight: false);
        Assert.Equal(0, GrtLoad.Parse(doc).W.gjump);
        var r = Interior.Run(doc, S);
        Assert.Equal(0, r.gjumpTime);
        AssertSame(Interior.Run(Load(0, straight: false), S), r);
    }

    // The user can turn the straight-wall restriction off for a load (gun gjumpAnyCase),
    // for shallow shoulders such as 7.62 x 39; the bottleneck then computes with the jump.
    [SampleTheory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    public void Bottleneck_JumpAnyCase_UsesTheJump(string value, bool used)
    {
        var doc = Load(0.5, straight: false);
        doc.Descendants("gun").Single().Add(new XElement("input", new XAttribute("name", "gjumpAnyCase"),
            new XAttribute("value", value), new XAttribute("type", "boolean")));
        Assert.Equal(used ? 0.0005 : 0, GrtLoad.Parse(doc).W.gjump, 9);
        var r = Interior.Run(doc, S);
        var none = Interior.Run(Load(0, straight: false), S);
        if (used)
        {
            Assert.True(r.gjumpTime > 0);
            Assert.True(r.MaxPressure < none.MaxPressure, $"{r.MaxPressure} < {none.MaxPressure}");
        }
        else AssertSame(none, r);
    }

    [SampleFact]
    public void UnknownCase_JumpIsIgnored()
    {
        var doc = Load(0.5, straight: true);
        doc.Descendants("caliberfile").Single().Remove();
        Assert.Equal(0, GrtLoad.Parse(doc).W.gjump);
    }

    [Theory]
    [InlineData("1 rimless", "12.0", "30.0", "0", "0", "11.5", true)]     // straight: no shoulder dimensions
    [InlineData("1 rimless", "9.93", "19.15", "15.0", "9.93", "9.65", true)]   // tapered straight that lists P2
    [InlineData("1 rimless", "11.96", "63.35", "49.49", "11.2", "8.63", false)]   // bottleneck (30-06)
    [InlineData("7 shotshell", "20.0", "70.0", "0", "0", "19.0", false)]   // shot shell
    [InlineData("1 rimless", "0", "0", "0", "0", "0", false)]                // no body dimensions: can't tell
    public void IsStraightWall(string ciptype, string p1, string l3, string l1, string p2, string h1, bool expected)
    {
        var vars = new Dictionary<string, string> { ["ciptype"] = ciptype, ["P1"] = p1, ["L3"] = l3, ["L1"] = l1, ["P2"] = p2, ["H1"] = h1 };
        Assert.Equal(expected, CaseShape.IsStraightWall(n => vars.GetValueOrDefault(n)));
    }

    [Fact]
    public void NoCaliberfile_IsNotStraightWall() => Assert.False(CaseShape.IsStraightWall(_ => null));
}
