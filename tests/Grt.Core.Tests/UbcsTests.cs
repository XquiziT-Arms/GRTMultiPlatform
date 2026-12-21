// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's UBCS code, ten boxes with a dash after the fifth.</summary>
public sealed class UbcsTests
{
    [Fact]
    public void TenBoxes_InGrtsOrder_WithTheirLists()
    {
        Assert.Equal(Enumerable.Range(1, 10), Ubcs.Attributes.Select(a => a.Position));
        Assert.Equal(["Use", "Effect on target", "Point type", "Nose shape", "Base shape", "Jacket material", "Jacket surface",
            "Core material", "Core build", "Core bond"], Ubcs.Attributes.Select(a => a.Name));
        Assert.Equal("MSHVBDRTO", new string(Ubcs.Attributes[0].Choices.Select(c => c.Code).ToArray()));
        Assert.Equal("Boat tail (BT)", Ubcs.Attributes[4].Choices.Single(c => c.Code == 'B').Name);
        Assert.All(Ubcs.Attributes, a => Assert.Equal(a.Choices.Count, a.Choices.Select(c => c.Code).Distinct().Count()));
    }

    [Fact]
    public void Format_PutsTheDashAfterTheFifthBox()
    {
        Assert.Equal("H2B1B-2C4N3", Ubcs.Format("H2B1B2C4N3".ToCharArray()));
        Assert.Equal("", Ubcs.Format(Enumerable.Repeat(Ubcs.Unset, 10).ToArray()));
        Assert.Equal("H????-????3", Ubcs.Format("H????????3".ToCharArray()));
    }

    [Theory]
    [InlineData("H2B1B-2C4N3", "H2B1B2C4N3")]
    [InlineData("h2b1b2c4n3", "H2B1B2C4N3")]
    [InlineData("", "??????????")]
    [InlineData(null, "??????????")]
    [InlineData("H2", "H2????????")]
    [InlineData("H2B1B-2C4N3X", "H2B1B2C4N3")]
    public void Parse_ReadsTheBoxes(string? code, string boxes) => Assert.Equal(boxes, new string(Ubcs.Parse(code)));
}
