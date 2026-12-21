// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;
using static Grt.Core.UnitConverter;

namespace Grt.Core.Tests;

/// <summary>GRT's Extras ▸ Unit converter: its unit lists, its exact factors and the
/// two GRT bugs the rewrite does not copy.</summary>
public class UnitConverterTests
{
    static void Near(double want, double got) =>
        Assert.True(Math.Abs(want - got) <= 1e-12 * Math.Max(1, Math.Abs(want)), $"want {want:R}, got {got:R}");

    [Fact]
    public void Families_InGrtsMenuOrder()
    {
        Assert.Equal(9, Families.Count);
        Assert.Equal(["bar", "psi"], Families[0]);
        Assert.Equal(["mm", "cm", "m", "in"], Families[1]);
        Assert.Equal(["mm²", "cm²", "m²", "in²"], Families[2]);
        Assert.Equal(["mm³", "cm³", "m³", "in³"], Families[3]);
        Assert.Equal(["g", "kg", "grain", "grain H2O", "g H2O", "cm³ H2O", "in³ H2O"], Families[4]);
        Assert.Equal(["°C", "°F"], Families[5]);
        Assert.Equal(["m/s", "ft/s"], Families[6]);
        Assert.Equal(["J", "ft-lb"], Families[7]);
        Assert.Equal([Degree, Dms], Families[8]);
    }

    [Fact]
    public void FamilyOf_FindsTheUnitsGroup_NullForUnknown()
    {
        Assert.Same(Families[4], FamilyOf("cm³ H2O"));
        Assert.Same(Families[3], FamilyOf("cm³"));
        Assert.Null(FamilyOf("lb"));
        Assert.Null(FamilyOf(""));
    }

    [Theory]
    [InlineData("grain", "gr")]
    [InlineData("grain H2O", "gr H2O")]
    [InlineData("°", "° (degree decimal)")]
    [InlineData("°'\"", "°'\" (degree h°m's\")")]
    [InlineData("cm³ H2O", "cm³ H2O")]
    public void Label_AsShown(string unit, string label) => Assert.Equal(label, Label(unit));

    /// <summary>Gordon's cfg: 1 grain → 0.06479890999975 g at 14 decimals (GRT's 15.432358353 grain per g).</summary>
    [Fact]
    public void GrainToGram_14Decimals_AsGordonsCfg() =>
        Assert.Equal("0.06479890999975", Convert("1", "grain", "g", 14));

    /// <summary>GRT's own expressions, bit for bit (tools/re/convtable.py rows).</summary>
    [Theory]
    [InlineData("bar", "psi", 2.5 * 14.503773773022)]
    [InlineData("psi", "bar", 2.5 / 14.503773773022)]
    [InlineData("cm", "in", 2.5 * 10.0 / 25.4)]
    [InlineData("m", "in", 2.5 * 1000.0 / 25.4)]
    [InlineData("in", "cm", 2.5 * 25.4 / 10.0)]
    [InlineData("in", "m", 2.5 * 25.4 / 1000.0)]
    [InlineData("mm", "in", 2.5 / 25.4)]
    [InlineData("mm²", "in²", 2.5 * 0.0015500031)]
    [InlineData("m²", "in²", 2.5 * 1000000.0 * 0.0015500031)]
    [InlineData("in²", "cm²", 2.5 * 645.16 / 100.0)]
    [InlineData("m³", "in³", 2.5 * 61023.74409)]
    [InlineData("in³", "m³", 2.5 / 61023.74409)]
    [InlineData("mm³", "in³", 2.5 / 16387.064)]
    [InlineData("in³", "mm³", 2.5 * 16387.064)]
    [InlineData("kg", "grain", 2.5 * 1000.0 * 15.432358353)]
    [InlineData("grain", "kg", 2.5 / 15.432358353 / 1000.0)]
    [InlineData("g", "cm³ H2O", 2.5 / 0.997991)]
    [InlineData("grain", "cm³ H2O", 2.5 / 15.40135474)]
    [InlineData("grain", "in³ H2O", 2.5 / 15.40135474 / 16.387064)]
    [InlineData("in³ H2O", "grain", 2.5 * 16.387064 * 15.40135474)]
    [InlineData("cm³ H2O", "kg", 2.5 * 0.997991 / 1000.0)]
    [InlineData("grain H2O", "g", 2.5 / 15.432358353)]
    [InlineData("g H2O", "grain", 2.5 * 15.432358353)]
    [InlineData("°C", "°F", 2.5 * 1.8 + 32.0)]
    [InlineData("°F", "°C", (2.5 - 32.0) / 1.8)]
    [InlineData("m/s", "ft/s", 2.5 * 3.2808398950131)]
    [InlineData("ft/s", "m/s", 2.5 / 3.2808398950131)]
    [InlineData("J", "ft-lb", 2.5 * 0.73756214927727)]
    [InlineData("ft-lb", "J", 2.5 / 0.73756214927727)]
    public void GrtFactors_Exact(string from, string to, double want) => Assert.Equal(want, Convert(2.5, from, to));

    /// <summary>Every pair the window offers converts (no unit passes through unchanged) and comes back.</summary>
    [Fact]
    public void EveryOfferedPair_ConvertsAndRoundTrips()
    {
        foreach (var family in Families.Take(8))
            foreach (var from in family)
                foreach (var to in family.Where(u => u != from))
                {
                    double there = Convert(3.7, from, to);
                    if (!SameMass(from, to))
                        Assert.True(there != 3.7, $"{from} → {to} passed through");
                    double back = Convert(there, to, from);
                    // 1e-8: GRT's rows mix its two water literals (0.997991 g and 15.40135474 grain per cm³),
                    // which agree to ~3e-10, so a water pair can come back a little off
                    Assert.True(Math.Abs(back - 3.7) <= 1e-8, $"{from} → {to} → {from}: {back:R}");
                }
    }

    // g ↔ g H2O and grain ↔ grain H2O are the same mass: 1:1 is right there
    static bool SameMass(string a, string b) => a + " H2O" == b || b + " H2O" == a;

    /// <summary>The eight mass pairs GRT has no row for (it showed the input unchanged) now convert, through the
    /// grain H2O case volume's water (UnitCatalog.GrainH2OPerCm3 = 15.40135474 grain per cm³).</summary>
    [Theory]
    [InlineData("g", "in³ H2O", 15.432358353 / 15.40135474 / 16.387064)]
    [InlineData("kg", "grain H2O", 1000 * 15.432358353)]
    [InlineData("kg", "g H2O", 1000)]
    [InlineData("kg", "cm³ H2O", 1000 * 15.432358353 / 15.40135474)]
    [InlineData("kg", "in³ H2O", 1000 * 15.432358353 / 15.40135474 / 16.387064)]
    [InlineData("grain H2O", "kg", 1 / 15.432358353 / 1000)]
    [InlineData("g H2O", "kg", 0.001)]
    [InlineData("g H2O", "in³ H2O", 15.432358353 / 15.40135474 / 16.387064)]
    public void GrtsMissingMassPairs_Convert(string from, string to, double perUnit) => Near(perUnit * 4, Convert(4, from, to));

    /// <summary>GRT's mm³ → water rows multiply by 1000 instead of dividing (1000 mm³ = 1 cm³).</summary>
    [Fact]
    public void CubicMillimetreToWater_Divides()
    {
        Near(15.40135474, Convert(1000, "mm³", "grain H2O"));
        Near(0.997991, Convert(1000, "mm³", "g H2O"));
    }

    [Fact]
    public void WaterDensity_IsTheGrainH2OCaseVolumes() =>
        Assert.Equal(15.40135474, UnitCatalog.GrainH2OPerCm3);

    [Fact]
    public void UnknownPair_PassesThrough_SameUnitToo()
    {
        Assert.Equal(7, Convert(7, "bar", "mm"));
        Assert.Equal(7, Convert(7, "g", "g"));
    }

    /// <summary>Our display units (DisplayUnits.cs) agree with the converter's GRT factors.</summary>
    [Theory]
    [InlineData("mm", "in", "mm", "in")]
    [InlineData("bar", "psi", "bar", "psi")]
    [InlineData("g", "grain", "g", "grain")]
    [InlineData("m/s", "ft/s", "m/s", "ft/s")]
    [InlineData("J", "ft-lb", "J", "ft-lb")]
    [InlineData("cm³", "in³", "cm3", "in3")]
    [InlineData("mm²", "in²", "mm2", "in2")]
    [InlineData("°C", "°F", "Cel", "°F")]
    [InlineData("cm³ H2O", "grain H2O", "cm3", "grain H2O")]
    public void AgreesWithDisplayUnits(string from, string to, string catFrom, string catTo)
    {
        var (a, b) = (UnitCatalog.Find(catFrom)!, UnitCatalog.Find(catTo)!);
        double want = b.FromBase(a.ToBase(12.5));
        Assert.True(Math.Abs(want - Convert(12.5, from, to)) <= 1e-8 * Math.Abs(want), $"{from} → {to}");
    }

    [Theory]
    [InlineData("12.5", 12.5)]
    [InlineData(" 12,5 ", 12.5)]
    [InlineData("-3", -3)]
    [InlineData(".5", 0.5)]
    [InlineData("1e3", 1000)]
    [InlineData("12abc", 12)]
    [InlineData("abc", 0)]
    [InlineData("", 0)]
    [InlineData("-", 0)]
    public void Val_AsGrt_JunkIsZero(string text, double want) => Assert.Equal(want, Val(text));

    // M12: pins current behaviour only. Every ',' becomes '.', so "1,234.5" reads as "1.234.5" and stops at the second
    // point (1.234). UNCONFIRMED against GRT: REALbasic's Val may give 1 (stops at the ','); needs GRT itself to check.
    [Fact]
    public void Val_ThousandsSeparator_CurrentBehaviour_UnconfirmedAgainstGrt() => Assert.Equal(1.234, Val("1,234.5"));

    [Theory]
    [InlineData(1.0, 3, "1.000")]
    [InlineData(0.06479890999975407, 5, "0.06480")]
    [InlineData(-2.25, 1, "-2.3")]
    [InlineData(-0.00001, 2, "0.00")]
    [InlineData(1234567.5, 1, "1234567.5")]
    public void Format_PadsToTheDecimals(double v, int decimals, string want) => Assert.Equal(want, Format(v, decimals));

    [Fact]
    public void InvalidInput_ShowsZero_AsGrt()
    {
        Assert.Equal("0.000", Convert("abc", "g", "kg", 3));
        Assert.Equal("32.0", Convert("", "°C", "°F", 1));
    }

    [Fact]
    public void Decimals_ClampedTo1Through14()
    {
        Assert.Equal("0.1", Convert("1", "grain", "g", 0));
        Assert.Equal("0.06479890999975", Convert("1", "grain", "g", 20));
    }

    [Theory]
    [InlineData("12.5", 5, "12°30'0\"")]
    [InlineData("12.50425", 2, "12°30'15.3\"")]
    [InlineData("-1.75", 3, "-1°45'0\"")]
    [InlineData("0.999999999", 2, "1°0'0\"")]
    [InlineData("abc", 2, "0°0'0\"")]
    public void DegreeToDms(string text, int decimals, string want) => Assert.Equal(want, Convert(text, Degree, Dms, decimals));

    [Theory]
    [InlineData("12°30'15.3\"", 5, "12.50425")]
    [InlineData("12 30 15,3", 5, "12.50425")]
    [InlineData("-1°45'", 2, "-1.75")]
    [InlineData("7", 1, "7.0")]
    [InlineData("abc", 1, "0.0")]
    public void DmsToDegree(string text, int decimals, string want) => Assert.Equal(want, Convert(text, Dms, Degree, decimals));

    [Fact]
    public void SameAngleUnit_CopiesTheText() => Assert.Equal("12°3'", Convert("12°3'", Dms, Dms, 4));

    [Fact]
    public void State_Default_IsGrainToGram()
    {
        var d = UnitConverterState.Default;
        Assert.Equal(("grain", "g", "1", 5), (d.From, d.To, d.FromValue, d.Decimals));
    }

    [Fact]
    public void State_Checked_RepairsBadValues()
    {
        Assert.Equal(UnitConverterState.Default, new UnitConverterState("furlong", "g", "1", "", 5).Checked());
        var s = new UnitConverterState("bar", "mm", "2", "29", 99).Checked();
        Assert.Equal(("bar", "psi", 14), (s.From, s.To, s.Decimals));
        Assert.Equal(1, new UnitConverterState("g", "g", "1", "", -3).Checked().Decimals);
        Assert.Equal("kg", new UnitConverterState("g", "g", "1", "", 3).Checked().To);
        Assert.Equal(("", ""), (new UnitConverterState("g", "kg", null!, null!, 3).Checked().FromValue,
            new UnitConverterState("g", "kg", null!, null!, 3).Checked().ToValue));
    }

    [Fact]
    public void PickTo_KeepsAFamilyUnit_OtherwiseTheFirstOther()
    {
        Assert.Equal("in", PickTo("mm", "in"));
        Assert.Equal("cm", PickTo("mm", "g"));
        Assert.Equal("bar", PickTo("psi", "psi"));
    }
}
