// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class TextConversionTests
{
    [Theory]
    [InlineData(TextConversion.UpperCase, "Hülse 308 win", "HÜLSE 308 WIN")]
    [InlineData(TextConversion.LowerCase, "Hülse 308 WIN", "hülse 308 win")]
    [InlineData(TextConversion.TitleCase, "the QUICK brown-fox", "The Quick Brown-Fox")]
    [InlineData(TextConversion.Base64Encode, "Hülse", "SMO8bHNl")]
    [InlineData(TextConversion.Base64Decode, "SMO8bHNl", "Hülse")]
    [InlineData(TextConversion.UrlEncode, "a b/ü\r\n", "a%20b%2F%C3%BC%0D%0A")]
    [InlineData(TextConversion.UrlDecode, "a%20b%2F%C3%BC%0D%0A", "a b/ü\r\n")]
    [InlineData(TextConversion.HexEncode, "Aü\n", "41C3BC0A")]
    [InlineData(TextConversion.HexDecode, "41c3bc0A", "Aü\n")]
    public void Converts(TextConversion mode, string input, string expected) =>
        Assert.Equal(expected, TextConversions.Apply(mode, input));

    [Fact]
    public void Base64Encode_BreaksLinesAt76_WithCrlf()
    {
        var encoded = TextConversions.Apply(TextConversion.Base64Encode, new string('x', 60))!;
        var lines = encoded.Split("\r\n");
        Assert.Equal(2, lines.Length);
        Assert.Equal(76, lines[0].Length);
        Assert.Equal(new string('x', 60), TextConversions.Apply(TextConversion.Base64Decode, encoded));
    }

    [Theory]
    [InlineData(TextConversion.Base64Decode, "not base64!")]
    [InlineData(TextConversion.HexDecode, "4G")]
    [InlineData(TextConversion.HexDecode, "414")]
    [InlineData(TextConversion.HexDecode, "FF")]          // not UTF-8
    [InlineData(TextConversion.Base64Decode, "/w==")]     // not UTF-8
    public void BadInput_GivesNull_SoTheSelectionStays(TextConversion mode, string input) =>
        Assert.Null(TextConversions.Apply(mode, input));
}
