// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public class MagnetoSpeedImportTests
{
    static IReadOnlyList<System.Xml.Linq.XElement> Read(string text) => MagnetoSpeedImport.Read(text, "magneto.csv").Charges;

    static void AssertFixture(IReadOnlyList<System.Xml.Linq.XElement> charges)
    {
        Assert.Equal(["Series 1", "Series 2", "Series 1"], charges.Select(c => Attr(c, "name")));
        Assert.All(charges, c => Assert.Equal(("MagnetoSpeed \"magneto.csv\"", "MagnetoSpeed"), (Attr(c, "note"), Attr(c, "source"))));
        Near([807.84192, 807.5], Velocities(charges[0]));
        Near([823.2648], Velocities(charges[1]));
        Near([1000], Velocities(charges[2]));   // km/h: stored as it is, as GRT does
    }

    [Fact]
    public void Fixture_Comma() => AssertFixture(Read(ImportFixtures.MagnetoSpeed));

    [Fact]
    public void Fixture_Semicolon() => AssertFixture(Read(ImportFixtures.MagnetoSpeed.Replace(',', ';')));

    [Fact]
    public void CommaDecimal_InASemicolonFile()
    {
        Near([807.84192], Velocities(Assert.Single(Read("1;1;2650,4;ft/s"))));
    }

    [Fact]
    public void ThreeOrFiveFields_BadNumbers_Ignored()
    {
        Assert.Empty(Read("1,1,2650\n1,1,2650,ft/s,x\n0,1,2650,ft/s\n1,0,2650,ft/s\n1,1,-5,ft/s\n1,1,2650,\n"));
    }
}
