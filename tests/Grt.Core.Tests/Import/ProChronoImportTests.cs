// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Import;
using TestSupport;
using Xunit;
using static Grt.Core.Tests.Import.ImportXml;

namespace Grt.Core.Tests.Import;

public class ProChronoImportTests
{
    const string Header = "Shot List,Index,velocity,Temperature,Pressure,Weight,Energy,PF,Note";

    [Fact]
    public void Fixture_Imperial()
    {
        var charge = Assert.Single(ProChronoImport.Read(ImportFixtures.ProChrono, "prochrono.csv", metric: false).Charges);
        Assert.Equal(("Load A", "ProChrono \"prochrono.csv\"", "ProChrono"), (Attr(charge, "name"), Attr(charge, "note"), Attr(charge, "source")));
        Assert.Equal(["Shot #1", "Shot #2"], Shots(charge).Select(s => Attr(s, "name")));   // the 8-column row skipped
        Near([838.29144, 839.724], Velocities(charge));
        Assert.Equal(["2026-10-15 10:01, 68 °F, 29.92 Hg, 168 grain, 2821 ft/lbs, PF 462, first",
                "2026-10-15 10:02, 68 °F, 29.92 Hg, 168 grain, 2832 ft/lbs, PF 463"],
            Shots(charge).Select(s => Attr(s, "note")));
    }

    [Fact]
    public void Metric_StoresAsIs()
    {
        var charge = Assert.Single(ProChronoImport.Read(ImportFixtures.ProChrono, "p.csv", metric: true).Charges);
        Near([2750.3, 2755.0], Velocities(charge));
    }

    [Fact]
    public void NoNameRow_NamedProChrono()
    {
        var charge = Assert.Single(ProChronoImport.Read($"{Header}\nd,1,800,,,,,,", "p.csv", metric: true).Charges);
        Assert.Equal("ProChrono", Attr(charge, "name"));
        Assert.Equal("d", Attr(Shots(charge)[0], "note"));   // empty columns leave no part
    }

    [Fact]
    public void TheNameCarriesOverToTheNextSeries()
    {
        var text = ImportFixtures.ProChrono + $"\n{Header}\n2026-10-15 11:00,1,2800,68F,29.92 inHg,168,2900,470,second";
        var charges = ProChronoImport.Read(text, "p.csv", metric: false).Charges;
        Assert.Equal(["Load A", "Load A"], charges.Select(c => Attr(c, "name")));
        Assert.Equal([2, 1], charges.Select(c => Shots(c).Count));
    }

    [Fact]
    public void RowsBeforeTheHeader_BadIndex_Skipped()
    {
        Assert.Empty(ProChronoImport.Read("2026-10-15 10:01,1,2750.3,68F,29.92 inHg,168,2821,462,x", "p.csv", false).Charges);
        var charge = Assert.Single(ProChronoImport.Read($"{Header}\nd,0,2750,a,b,c,d,e,f\nd,x,2750,a,b,c,d,e,f", "p.csv", false).Charges);
        Assert.Empty(Shots(charge));
    }
}
