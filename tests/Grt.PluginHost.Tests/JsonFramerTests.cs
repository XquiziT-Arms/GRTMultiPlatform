// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Xunit;

namespace Grt.PluginHost.Tests;

public class JsonFramerTests
{
    static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
    static string[] T(List<byte[]> msgs) => msgs.Select(Encoding.UTF8.GetString).ToArray();

    [Fact]
    public void TwoObjectsInOneRead_AreSplit()
    {
        var f = new JsonFramer();
        Assert.Equal(new[] { """{"a":1}""", """{"b":{"c":2}}""" }, T(f.Push(B("""{"a":1}{"b":{"c":2}}"""))));
    }

    [Fact]
    public void ByteByByte_CompletesOnTheLastByte()
    {
        var f = new JsonFramer();
        var bytes = B("""{"Get_Tab":{"tabhandle":"5"}}""");
        for (int i = 0; i < bytes.Length - 1; i++) Assert.Empty(f.Push(bytes.AsSpan(i, 1)));
        Assert.Equal(new[] { """{"Get_Tab":{"tabhandle":"5"}}""" }, T(f.Push(bytes.AsSpan(bytes.Length - 1, 1))));
    }

    [Fact]
    public void BracesAndEscapedQuotesInsideStrings_AreIgnored()
    {
        var f = new JsonFramer();
        Assert.Equal(new[] { """{"a":"}{\"x"}""" }, T(f.Push(B("""{"a":"}{\"x"}"""))));
    }

    [Fact]
    public void WhitespaceAndNulBetweenObjects_AreSkipped()
    {
        var f = new JsonFramer();
        Assert.Equal(2, f.Push(B("{\"a\":1}\r\n\0 \t{\"b\":2}")).Count);
    }

    [Fact]
    public void PartialObject_StaysBuffered()
    {
        var f = new JsonFramer();
        Assert.Empty(f.Push(B("""{"a":""")));
        Assert.Equal(new[] { """{"a":1}""" }, T(f.Push(B("1}"))));
    }

    [Fact]
    public void EscapeSplitAcrossReads_StaysInString()
    {
        var f = new JsonFramer();
        Assert.Empty(f.Push(B("{\"a\":\"x\\"))); // ends on the backslash
        Assert.Equal(new[] { "{\"a\":\"x\\\"}\"}" }, T(f.Push(B("\"}\"}"))));
    }

    [Fact]
    public void StrayByteBetweenObjects_Throws()
    {
        var f = new JsonFramer();
        Assert.Throws<InvalidDataException>(() => f.Push(B("""{"a":1}x""")));
    }

    [Fact]
    public void OversizeMessage_Throws()
    {
        var f = new JsonFramer(maxMessage: 16);
        Assert.Throws<InvalidDataException>(() => f.Push(B("""{"a":"0123456789abcdef"}""")));
    }
}
