// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core.Import;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests.Import;

public class ImportMassTests
{
    static XDocument Xml(string prefix) => XDocument.Load(Repo.Load(prefix));

    [SampleFact]
    public void Ladder_StepsAscending_TheLoadsChargeLast()
    {
        var masses = ImportMass.Masses(Xml("006 "));
        double[] grams = [3.738897106985812, 3.745376997985787, 3.751856888985762, 3.758336779985737, 3.764816670985712];
        Assert.Equal(grams.Length, masses.Count);
        for (var i = 0; i < grams.Length; i++) Assert.Equal(grams[i] / 1000, masses[i], 12);
    }

    [SampleFact]
    public void NoLadder_OnlyTheLoadsCharge()
    {
        var load = Xml("004 ");
        var (_, p) = GrtLoad.Parse(load);
        Assert.Equal([p.mc], ImportMass.Masses(load));
    }

    [SampleFact]
    public void Ladder_BlankLoadCharge_NoNegativeMasses()
    {
        var load = Xml("006 ");
        load.Descendants("input").Single(e => (string?)e.Attribute("name") == "mc").SetAttributeValue("value", "0");
        var masses = ImportMass.Masses(load);
        Assert.Equal(5, masses.Count);
        Assert.All(masses, m => Assert.True(m >= 0));
    }

    [Fact]
    public void ForNewCharge_LadderLowestFirstThenZero_NoLadderTheLoadsChargeAlways()
    {
        double[] ladder = [0.002, 0.0021, 0.0022];
        Assert.Equal([0.002, 0.0021, 0.0022, 0, 0], Enumerable.Range(0, 5).Select(i => ImportMass.ForNewCharge(ladder, i)));
        Assert.Equal([0.0025, 0.0025, 0.0025], Enumerable.Range(0, 3).Select(i => ImportMass.ForNewCharge([0.0025], i)));
    }

    [Fact]
    public void Apply_ByIndex_PastTheEndZero()
    {
        var charges = Enumerable.Range(0, 3).Select(_ => new XElement("charge", new XAttribute("value", "0"))).ToList();
        ImportMass.Apply(charges, [0.002, 0.0021]);
        Assert.Equal(["0.002", "0.0021", "0"], charges.Select(c => (string)c.Attribute("value")!));
    }
}
