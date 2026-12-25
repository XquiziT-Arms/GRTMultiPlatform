// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>QuickLOAD caliber lists (.vol). The rows here are made up for the test (made-up names and numbers);
/// no QuickLOAD data.</summary>
public sealed class QuickLoadCaliberTests
{
    static string Row(string name, string vol, string l3, string dz, string method = "Piezo CIP", string l6 = "3") =>
        $"\"{name}\",\"{vol}\",\"{l3}\",\"{dz}\",\".6\",\"45\",\"400\",\"{method}\",\"{l6}\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"\",\"pic.jpg\"";

    static readonly string Sample = string.Join("\r\n",
        "; made-up caliber list",
        " 4 [calibers]",
        Row("7 Testcal Mag.", "61.6", "2", ".3"),
        Row("7 Testcal SAAMI", "50", "1,9", ".284", "Piezo  SAAMI"),
        Row("7 Testcal Mag.", "60", "2", ".3", "Wildcat", ""),
        Row("No Case", "", "2", ".3"),
        Row("7 Testcal Mag.", "61.6", "2", ".3"));

    [Fact]
    public void Rows_become_caliber_entries_in_gmps_units()
    {
        var list = QuickLoadCalibers.Parse(Sample, "test.vol");
        Assert.Equal(1, list.LeftOut);   // no case capacity
        Assert.Equal(3, list.Calibers.Count);   // the same row twice is taken once
        var c = list.Calibers[0];
        Assert.Equal("7 Testcal Mag.", c.Get("cipname"));
        Assert.Equal("CIP", c.Get("standard"));
        Assert.Equal("61.6", c.Get("V"));   // stays in grains of water
        Assert.Equal("50.8", c.Get("L3"));   // 2 in → mm
        Assert.Equal("7.62", c.Get("c_Z"));
        Assert.Equal("76.2", c.Get("L6"));
        Assert.Equal("4000", c.Get("Pmax"));   // 400 MPa → bar
        Assert.Equal("0.6", c.Get("sebert"));
        Assert.Equal("45", c.Get("c_Q"));
        Assert.Equal(QuickLoadBullets.Status, c.Get("status"));
        Assert.Equal("Imported from QuickLOAD test.vol (Piezo CIP)", c.Get("descr"));
        Assert.Equal("", c.Get("L1"));   // the drawing is left out
    }

    [Fact]
    public void Method_gives_the_standard_and_a_decimal_comma_is_read()
    {
        var list = QuickLoadCalibers.Parse(Sample, "test.vol");
        var saami = list.Calibers[1];
        Assert.Equal("SAAMI", saami.Get("standard"));
        Assert.Equal("48.26", saami.Get("L3"));   // 1,9 in
        Assert.Equal("Imported from QuickLOAD test.vol (Piezo SAAMI)", saami.Get("descr"));
        var wildcat = list.Calibers[2];
        Assert.Equal("", wildcat.Get("standard"));
        Assert.Equal("", wildcat.Get("L6"));
    }

    [Fact]
    public void A_second_case_of_one_name_is_numbered_past_names_already_taken()
    {
        var list = QuickLoadCalibers.Parse(Sample, "test.vol", key => key == "7 TESTCAL MAG. (2)");
        Assert.Equal("7 Testcal Mag.", list.Calibers[0].Get("cipname"));
        Assert.Equal("7 Testcal Mag. (3)", list.Calibers[2].Get("cipname"));
        var taken = QuickLoadCalibers.Parse(Sample, "test.vol", key => key == "7 TESTCAL MAG.");
        Assert.Equal("7 Testcal Mag. (2)", taken.Calibers[0].Get("cipname"));
    }

    [Fact]
    public void Short_rows_and_other_files_bring_nothing()
    {
        Assert.Empty(QuickLoadCalibers.Parse("\"a\",\"b\"\nplain text", "x.vol").Calibers);
        Assert.True(QuickLoadCalibers.IsCaliberList("x.VOL"));
        Assert.False(QuickLoadCalibers.IsCaliberList("x.bul"));
    }
}
