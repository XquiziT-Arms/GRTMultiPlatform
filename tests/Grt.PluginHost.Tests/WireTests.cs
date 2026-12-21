// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Grt.PluginHost.Tests;

public class WireTests
{
    static string T(byte[] b) => Encoding.UTF8.GetString(b);
    static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Ok_HasGrtResultShape()
    {
        Assert.Equal("""{"Result":{"command":"Get_Tab","status":"success","values":{"a":"1"}}}""",
            T(Wire.Ok("Get_Tab", new JsonObject { ["a"] = "1" })));
    }

    [Fact]
    public void Ok_NullValues_IsJsonNull()
    {
        Assert.Equal("""{"Result":{"command":"Load_File","status":"success","values":null}}""", T(Wire.Ok("Load_File", null)));
    }

    [Fact]
    public void Error_CarriesMessage()
    {
        Assert.Equal("""{"Result":{"command":"Get_Nope","status":"error","message":"unknown command, class or method"}}""",
            T(Wire.Error("Get_Nope", "unknown command, class or method")));
    }

    [Fact]
    public void Event_IsPrefixed()
    {
        Assert.Equal("""{"Event_TabSwitch":{"windowhandle":"42","tabhandle":"7"}}""",
            T(Wire.Event("TabSwitch", new JsonObject { ["windowhandle"] = "42", ["tabhandle"] = "7" })));
    }

    [Fact]
    public void NonAscii_IsWrittenRaw()
    {
        var text = T(Wire.Ok("x", new JsonObject { ["n"] = "#4 ½", ["a"] = "998.36 m/s²" }));
        Assert.Contains("#4 ½", text);
        Assert.Contains("m/s²", text);
    }

    [Fact]
    public void Parse_ReturnsNameAndPayload()
    {
        var (name, payload) = Wire.Parse(B("""{"Get_Tab":{"tabhandle":"5"}}"""));
        Assert.Equal("Get_Tab", name);
        Assert.Equal("5", Wire.Str(payload, "tabhandle"));
    }

    [Fact]
    public void Parse_NullPayload()
    {
        var (name, payload) = Wire.Parse(B("""{"Get_TabOnTop":null}"""));
        Assert.Equal("Get_TabOnTop", name);
        Assert.Null(payload);
    }

    [Fact]
    public void Parse_TwoKeys_TakesTheFirst()
    {
        var (name, payload) = Wire.Parse(B("""{"Get_TabList":null,"Get_TabOnTop":null}"""));
        Assert.Equal("Get_TabList", name);
        Assert.Null(payload);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"a":5}""")]
    [InlineData("""[1]""")]
    [InlineData("""null""")]
    public void Parse_WrongShape_IsFormatException(string json)
    {
        Assert.Throws<FormatException>(() => Wire.Parse(B(json)));
    }

    [Fact]
    public void Parse_DuplicateKeys_IsFormatException()
    {
        Assert.Throws<FormatException>(() => Wire.Parse(B("""{"Get_TabList":null,"Get_TabList":null}""")));
    }

    [Fact]
    public void Parse_BadJson_IsJsonException()
    {
        Assert.ThrowsAny<JsonException>(() => Wire.Parse(B("""{"a":}""")));
    }

    [Fact]
    public void Int_AcceptsNumberOrNumericString()
    {
        var o = (JsonObject)JsonNode.Parse("""{"n":5,"s":"12","x":"abc","f":1.5}""")!;
        Assert.Equal(5, Wire.Int(o, "n"));
        Assert.Equal(12, Wire.Int(o, "s"));
        Assert.Null(Wire.Int(o, "x"));
        Assert.Null(Wire.Int(o, "f"));
        Assert.Null(Wire.Int(o, "missing"));
        Assert.Null(Wire.Int(null, "n"));
    }

    [Fact]
    public void Bool_IsLowercaseString()
    {
        Assert.Equal("true", Wire.Bool(true));
        Assert.Equal("false", Wire.Bool(false));
    }
}
