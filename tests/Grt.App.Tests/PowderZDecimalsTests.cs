// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>z1 and z2 show at most 5 decimals, like k, Ba and a0; stored and typed values keep full
/// precision.</summary>
public class PowderZDecimalsTests
{
    static FieldViewModel Field(LoadDocument doc, string name) => new(doc,
        FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == name), () => UnitSet.Metric);

    [Theory]
    [InlineData("z1", 0.123456789, "0.12346")]
    [InlineData("z2", 0.987654321, "0.98765")]
    [InlineData("z2", 1.0, "1")]
    public void Grid_ShowsZ1Z2_ToFiveDecimals_StoredStaysFull(string name, double value, string shown)
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", name, value, "");
        var f = Field(doc, name);
        Assert.Equal(shown, f.Text);
        Assert.Equal(shown, f.ShowBase(value));   // reports print the input as the panel shows it
        Assert.Equal(value, doc.GetNumber("propellant", name));
    }

    [Fact]
    public void Grid_Z1_TypingBackWhatIsShown_KeepsFullValue_MoreDecimalsAreWritten()
    {
        var doc = LoadDocument.CreateEmpty();
        doc.SetNumber("propellant", "z1", 0.123456789, "");
        var z1 = Field(doc, "z1");
        z1.Text = "0.12346";
        Assert.Equal(0.123456789, doc.GetNumber("propellant", "z1"));
        z1.Text = "0.1234567";
        Assert.Equal(0.1234567, doc.GetNumber("propellant", "z1"));
        Assert.False(z1.IsInvalid);
    }

    [Fact]
    public void Calibration_TreatsZ1Z2_AsConstants_A1Unchanged()
    {
        Assert.True(FieldCatalog.IsConstant("z1"));
        Assert.True(FieldCatalog.IsConstant("z2"));
        Assert.False(FieldCatalog.IsConstant("a1"));
    }
}
