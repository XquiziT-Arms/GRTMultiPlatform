// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Grt.Core.Import;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT writes no DTD in any of its files, so every GRT-format reader refuses one, as .grtload and .locale
/// already did (review3 M6): no entity is expanded and nothing is fetched.</summary>
public sealed class GrtXmlTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-xml-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    const string Dtd = "<!DOCTYPE GordonsReloadingTool [<!ENTITY e \"x\">]>";

    [Fact]
    public void Parse_RefusesADtd_KeepsWhitespaceOnlyWhenAsked()
    {
        Assert.Throws<XmlException>(() => GrtXml.Parse(Dtd + "<GordonsReloadingTool>&e;</GordonsReloadingTool>"));
        Assert.Empty(GrtXml.Parse("<a>\n  <b/>\n</a>").Root!.Nodes().OfType<XText>());
        Assert.NotEmpty(GrtXml.Parse("<a>\n  <b/>\n</a>", LoadOptions.PreserveWhitespace).Root!.Nodes().OfType<XText>());
    }

    [Fact]
    public void Load_Stream_HonoursTheEncodingDeclaration_RefusesADtd()
    {
        var latin1 = Encoding.Latin1.GetBytes("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><a>é</a>");
        Assert.Equal("é", GrtXml.Load(new MemoryStream(latin1)).Root!.Value);
        Assert.Throws<XmlException>(() => GrtXml.Load(new MemoryStream(Encoding.UTF8.GetBytes(Dtd + "<GordonsReloadingTool/>"))));
    }

    [Fact]
    public void UserDbFile_RefusesADtd()
    {
        var plain = "<GordonsReloadingTool><projectilefile><var name=\"pname\" value=\"x\" /></projectilefile></GordonsReloadingTool>";
        Assert.Single(UserDbFile.Parse(plain));
        Assert.Throws<FormatException>(() => UserDbFile.Parse(Dtd + plain.Replace("value=\"x\"", "value=\"&e;\"")));
    }

    [Fact]
    public void ProjectFile_RefusesADtd()
    {
        var plain = "<GordonsReloadingTool><project><file path=\"/a.grtload\" /></project></GordonsReloadingTool>";
        Assert.Single(ProjectFile.Parse(plain).Items);
        Assert.Throws<XmlException>(() => ProjectFile.Parse(Dtd + plain));
    }

    [Fact]
    public void PowderSearchConfig_RefusesADtd()
    {
        var text = PowderSearchConfig.Default.ToXml();
        PowderSearchConfig.Parse(text, PowderSearchConfig.Default);
        var withDtd = text.Insert(text.IndexOf("<GordonsReloadingTool", StringComparison.Ordinal), Dtd);
        Assert.Throws<FormatException>(() => PowderSearchConfig.Parse(withDtd, PowderSearchConfig.Default));
    }

    [Fact]
    public void ShotGroupFile_RefusesADtd()
    {
        var path = Path.Combine(_dir, "g.shotgroup");
        var plain = "<GordonsReloadingTool><InnerBallistikInput><appendix><shotgroup title=\"t\" /></appendix></InnerBallistikInput></GordonsReloadingTool>";
        File.WriteAllText(path, plain);
        Assert.Null(ShotGroupFile.Load(path).Error);
        File.WriteAllText(path, Dtd + plain);
        Assert.NotNull(ShotGroupFile.Load(path).Error);
    }

    [Fact]
    public void XlsxSheets_RefusesADtd()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var w = new StreamWriter(zip.CreateEntry("xl/workbook.xml").Open(), new UTF8Encoding(false));
            w.Write("<!DOCTYPE workbook [<!ENTITY e \"x\">]><workbook>&e;</workbook>");
        }
        ms.Position = 0;
        Assert.Throws<InvalidDataException>(() => XlsxSheets.Read(ms));
    }
}
