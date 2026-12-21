// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace Grt.Engine.Tests;

/// <summary>The URL-encoded ladder file inside a load, and a load read by path, refuse a DOCTYPE instead
/// of expanding its entities (the outer .grtload read in Grt.Core already does).</summary>
public sealed class GrtLoadXmlTests
{
    const string Ladder = "<grtladder><laddersteps>"
        + "<var name=\"mcstep\" value=\"&amp;h1\" unit=\"g\"/><var name=\"mcstep\" value=\"0.5\" unit=\"g\"/>"
        + "</laddersteps></grtladder>";

    static XDocument LoadWith(string inner) => new(new XElement("grtload", new XElement("InnerBallistikInput",
        new XElement("propellant", new XElement("input", new XAttribute("name", "laddersteps"),
            new XAttribute("value", Uri.EscapeDataString(inner)))))));

    [Fact]
    public void EncodedLadderFile_ReadsItsSteps()
    {
        var steps = GrtLoad.LadderSteps(LoadWith(Ladder));
        Assert.NotNull(steps);
        Assert.Equal([0.001, 0.0005], steps);
    }

    [Fact]
    public void EncodedLadderFile_WithADoctype_IsUnreadable()
    {
        // A harmless internal entity: XDocument.Parse expanded it and read the steps; now the DOCTYPE itself is refused.
        var withEntity = "<!DOCTYPE grtladder [<!ENTITY h \"0.5\">]>"
            + "<grtladder><laddersteps><var name=\"mcstep\" value=\"&h;\" unit=\"g\"/></laddersteps></grtladder>";
        Assert.Null(GrtLoad.LadderSteps(LoadWith(withEntity)));
    }

    [Fact]
    public void EncodedLadderFile_WithEntityExpansion_IsRefusedAtOnce()
    {
        var bomb = "<!DOCTYPE l [<!ENTITY a \"aaaaaaaaaa\">"
            + string.Concat(Enumerable.Range(1, 7).Select(i => $"<!ENTITY {(char)('a' + i)} \"{string.Concat(Enumerable.Repeat($"&{(char)('a' + i - 1)};", 10))}\">"))
            + "]><grtladder><laddersteps><var name=\"mcstep\" value=\"&h;\" unit=\"g\"/></laddersteps></grtladder>";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(GrtLoad.LadderSteps(LoadWith(bomb)));
        Assert.True(sw.ElapsedMilliseconds < 1000, $"took {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void ReadByPath_RefusesADoctype()
    {
        var path = Path.Combine(Path.GetTempPath(), $"gmp-c1-{Guid.NewGuid():N}.grtload");
        File.WriteAllText(path, "<!DOCTYPE grtload [<!ENTITY x \"1\">]><grtload><InnerBallistikInput/></grtload>");
        try { Assert.Throws<XmlException>(() => GrtLoad.Read(path)); }
        finally { File.Delete(path); }
    }
}
