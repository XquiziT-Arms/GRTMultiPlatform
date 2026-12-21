// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

/// <summary>GRT's default report mask per display unit.</summary>
public class ReportMaskTests
{
    [Theory]
    [InlineData("mm", "-#.00")]
    [InlineData("in", "-#.0000")]
    [InlineData("bar", "-#")]
    [InlineData("psi", "-#")]
    [InlineData("g", "-#.000")]
    [InlineData("grain", "-#.00")]
    [InlineData("m/s", "-#.0")]
    [InlineData("ft/s", "-#.0")]
    [InlineData("J", "-#")]
    [InlineData("ft-lb", "-#")]
    [InlineData("cm3", "-#.0000")]
    [InlineData("grain H2O", "-#.00")]
    [InlineData("g H2O", "-#.0000")]
    [InlineData("mm3", "-#.0")]
    [InlineData("in3", "-#.0000")]
    [InlineData("kg", "-#.0000")]
    [InlineData("lb", "-#.0000")]
    [InlineData("Cel", "-#")]
    [InlineData("°F", "-#")]
    [InlineData("mm2", "-#.000")]
    [InlineData("in2", "-#.0000")]
    [InlineData("kg/m3", "-#")]
    [InlineData("lb/ft3", "-#.00")]
    public void For_GrtsDefault(string symbol, string mask) =>
        Assert.Equal(mask, ReportMask.For(UnitCatalog.Find(symbol)!));

    [Fact]
    public void EveryCatalogUnitHasAMask() =>
        Assert.All(UnitCatalog.All, u => Assert.StartsWith("-#", ReportMask.For(u)));
}
