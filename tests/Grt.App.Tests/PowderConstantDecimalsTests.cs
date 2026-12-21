// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The powder constants k, Ba and a0 show at most 5 decimals wherever GMP shows them (the grid,
/// the database editor and reports share the field's text); stored values and typed values keep full precision.</summary>
public class PowderConstantDecimalsTests
{
    static FieldViewModel Field(LoadDocument doc, string name) => new(doc,
        FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == name), () => UnitSet.Metric);

    static LoadDocument Doc()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "Ba", 0.612345678, "");
        doc.SetNumber("propellant", "k", 1.234567891, "");
        doc.SetNumber("propellant", "a0", -0.0123456789, "");
        doc.SetNumber("propellant", "z1", 0.123456789, "");
        return doc;
    }

    [Theory]
    [InlineData("Ba", "0.61235")]
    [InlineData("k", "1.23457")]
    [InlineData("a0", "-0.01235")]
    public void Grid_ShowsKBaA0_ToFiveDecimals_StoredStaysFull(string name, string shown)
    {
        var doc = Doc();
        var stored = doc.GetNumber("propellant", name);
        var f = Field(doc, name);
        Assert.Equal(shown, f.Text);
        Assert.Equal(shown, f.ShowBase(stored));   // reports print the input as the panel shows it
        Assert.Equal(stored, doc.GetNumber("propellant", name));
    }

    [Fact]
    public void Grid_TrailingZerosDropped_AndOtherConstantsUnchanged()
    {
        var doc = Doc();
        doc.SetNumber("propellant", "Ba", 0.5, "");
        Assert.Equal("0.5", Field(doc, "Ba").Text);
        doc.SetNumber("propellant", "a1", 0.123456789, "");
        Assert.Equal("0.123456789", Field(doc, "a1").Text);   // a1 was not asked for: 10 significant digits as before (z1 joined)
    }

    [Fact]
    public void Grid_TypingBackWhatIsShown_KeepsFullValue_MoreDecimalsAreWritten()
    {
        var doc = Doc();
        var ba = Field(doc, "Ba");
        ba.Text = "0.61235";   // what the box shows
        Assert.Equal(0.612345678, doc.GetNumber("propellant", "Ba"));
        ba.Text = "0.6123456";   // more decimals than shown: kept
        Assert.Equal(0.6123456, doc.GetNumber("propellant", "Ba"));
        Assert.False(ba.IsInvalid);
        Field(doc, "k").Text = "1.2345678";
        Assert.Equal(1.2345678, doc.GetNumber("propellant", "k"));
        Assert.Equal("1.23457", Field(doc, "k").Text);
    }
}
