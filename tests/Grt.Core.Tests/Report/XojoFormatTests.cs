// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

/// <summary>Xojo Format masks as GRT's report templates use them.</summary>
public class XojoFormatTests
{
    [Theory]
    [InlineData("-#", 812.6, "813")]
    [InlineData("-#", -5.2, "-5")]
    [InlineData("#.0000", 1.23456, "1.2346")]
    [InlineData("#.0000", 0.5, ".5000")]
    [InlineData("-#.0%", 0.4567, "45.7%")]
    [InlineData("#,##0.0", 1234567.89, "1,234,567.9")]
    [InlineData("0.00", 0, "0.00")]
    [InlineData("#", 0, "")]
    [InlineData("+0", 3, "+3")]
    [InlineData("+0", -3, "-3")]
    [InlineData("(0.0)", -2, "(2.0)")]
    [InlineData("0.00E+00", 12345, "1.23E+04")]
    [InlineData("#.##", 2.5, "2.5")]
    [InlineData("0;(0);zero", 0, "zero")]
    [InlineData("0;(0);zero", -4, "(4)")]
    [InlineData("\\#0", 5, "#5")]
    [InlineData("0", -7, "-7")]
    [InlineData("0.0", 2.25, "2.3")]
    [InlineData("", 5, "")]
    public void Format_Masks(string mask, double value, string expected) =>
        Assert.Equal(expected, XojoFormat.Format(value, mask));
}
