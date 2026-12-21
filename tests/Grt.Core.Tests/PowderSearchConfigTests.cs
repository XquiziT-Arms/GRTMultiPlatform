// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>Parametric powder search's configuration file (GRT's ConfigSave / ConfigLoadXml).</summary>
public class PowderSearchConfigTests
{
    static PowderSearchConfig Sample() => PowderSearchConfig.Default with
    {
        Source = PowderSource.Db,
        Range = PowderRange.Above,
        Factor = PowderFactor.Brisance,
        Tolerance = 50,
        P = new(true, 3735e5, 3700e5, 3770e5),
        Bt = new(true, 1.25, 1.2, 1.3),
        LvEnabled = true, LvMin = 95, LvMax = 105,
        ZEnabled = true, ZMin = 99.5,
        Filters = new(PMin: true, BtMax: true, ZMin: true),
        SortBy = "p_up",
        Powders = [new("Vihtavuori", "N140", ""), new("A & B", "\"Q\"", "L<1>")],
    };

    [Fact]
    public void ToXml_IsGrtsText()
    {
        var lines = Sample().ToXml().Split('\n');
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>", lines[0]);
        Assert.Equal("<GordonsReloadingTool>", lines[1]);
        Assert.Equal("  <ParametricPropellantSearchConfig>", lines[2]);
        Assert.Equal("    <var name=\"FindPropellantViaDataFromDB\" value=\"1\" type=\"index\" />", lines[3]);
        Assert.Equal("    <var name=\"FindPropellantViaDataRange\" value=\"2\" type=\"number\" />", lines[4]);
        Assert.Equal("    <var name=\"FindPropellantViaDataUse_all\" value=\"true\" type=\"boolean\" />", lines[5]);
        Assert.Equal("    <var name=\"FindPropellantViaDataFactor_all\" value=\"2\" type=\"number\" />", lines[6]);
        Assert.Equal("    <var name=\"FindPropellantViaDataValue_all\" value=\"50\" type=\"number\" />", lines[7]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisRange\" value=\"0\" type=\"number\" />", lines[8]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisValue_p_en\" value=\"true\" type=\"boolean\" />", lines[9]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisValue_p_tar\" value=\"373500000\" type=\"number\" />", lines[10]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisValue_p_tol\" value=\"0\" type=\"number\" />", lines[11]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisValue_bt_tar\" value=\"1.25\" type=\"number\" />", lines[20]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisValue_Lv_en\" value=\"true\" type=\"boolean\" />", lines[29]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisValue_z_min\" value=\"99.5\" type=\"number\" />", lines[33]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisFilter_p_min\" value=\"true\" type=\"boolean\" />", lines[34]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisFilter_z_min\" value=\"true\" type=\"boolean\" />", lines[44]);
        Assert.Equal("    <var name=\"FindPropellantViaSynthesisResult_sortby\" value=\"p_up\" type=\"string\" />", lines[45]);
        Assert.Equal("    <ViaSynthesisPropellantList>", lines[46]);
        Assert.Equal("      <propellant mname=\"Vihtavuori\" pname=\"N140\" lotid=\"\" />", lines[47]);
        Assert.Equal("      <propellant mname=\"A &amp; B\" pname=\"&quot;Q&quot;\" lotid=\"L&lt;1&gt;\" />", lines[48]);
        Assert.Equal(["    </ViaSynthesisPropellantList>", "  </ParametricPropellantSearchConfig>", "</GordonsReloadingTool>"],
            lines[49..52]);
    }

    [Fact]
    public void Parse_ReadsBackWhatToXmlWrote() =>
        Assert.Equivalent(Sample(), PowderSearchConfig.Parse(Sample().ToXml(), PowderSearchConfig.Default));

    [Fact]
    public void Parse_KeepsSettingsTheFileDoesNotHave()
    {
        const string xml = """
            <GordonsReloadingTool><ParametricPropellantSearchConfig>
              <var name=" FindPropellantViaDataValue_all " value=" 75 " type="whatever" />
            </ParametricPropellantSearchConfig></GordonsReloadingTool>
            """;
        var c = PowderSearchConfig.Parse(xml, Sample());
        Assert.Equal(75, c.Tolerance);
        Assert.Equal(PowderFactor.Brisance, c.Factor);
        Assert.Equal(2, c.Powders.Count);
    }

    [Fact]
    public void Parse_ClampsTheSourceAndMapsTheFactor()
    {
        static PowderSearchConfig Read(string name, string value) => PowderSearchConfig.Parse(
            $"<GordonsReloadingTool><ParametricPropellantSearchConfig><var name=\"{name}\" value=\"{value}\" />" +
            "</ParametricPropellantSearchConfig></GordonsReloadingTool>", PowderSearchConfig.Default);
        Assert.Equal(PowderSource.User, Read("FindPropellantViaDataFromDB", "7").Source);
        Assert.Equal(PowderSource.All, Read("FindPropellantViaDataFromDB", "-3").Source);
        Assert.Equal(PowderFactor.Progressivity, Read("FindPropellantViaDataFactor_all", "1").Factor);
        Assert.Equal(PowderFactor.Combined, Read("FindPropellantViaDataFactor_all", "9").Factor);
        Assert.Equal(PowderRange.Both, Read("FindPropellantViaDataRange", "9").Range);
        Assert.Equal(0, Read("FindPropellantViaDataValue_all", "abc").Tolerance);
    }

    // A non-finite number reads as 0, as UnitConverter.Val and GrtLoad.Val
    [Theory]
    [InlineData("1e999")]
    [InlineData("-1e999")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void Parse_NonFiniteNumber_ReadsAsZero(string value)
    {
        var c = PowderSearchConfig.Parse(
            $"<GordonsReloadingTool><ParametricPropellantSearchConfig><var name=\"FindPropellantViaDataValue_all\" value=\"{value}\" />" +
            $"<var name=\"FindPropellantViaSynthesisValue_Lv_max\" value=\"{value}\" />" +
            "</ParametricPropellantSearchConfig></GordonsReloadingTool>", Sample());
        Assert.Equal(0, c.Tolerance);
        Assert.Equal(0, c.LvMax);
    }

    [Fact]
    public void Parse_ReplacesThePowderList_SkipsEmbeddedUserPowders()
    {
        const string xml = """
            <GordonsReloadingTool><ParametricPropellantSearchConfig><ViaSynthesisPropellantList>
              <propellantfile><whatever /></propellantfile>
              <propellant mname=" Hodgdon " pname="H4350" lotid="" />
            </ViaSynthesisPropellantList></ParametricPropellantSearchConfig></GordonsReloadingTool>
            """;
        Assert.Equal([new PowderKey("Hodgdon", "H4350", "")], PowderSearchConfig.Parse(xml, Sample()).Powders);
    }

    [Theory]
    [InlineData("<Other />", "can't find node <GordonsReloadingTool>")]
    [InlineData("<GordonsReloadingTool><Other /></GordonsReloadingTool>", "can't find node <ParametricPropellantSearchConfig>")]
    public void Parse_MissingNode_IsGrtsError(string xml, string error) =>
        Assert.Equal(error, Assert.Throws<FormatException>(() => PowderSearchConfig.Parse(xml, PowderSearchConfig.Default)).Message);

    [Fact]
    public void Parse_BrokenXml_IsAFormatException() =>
        Assert.Throws<FormatException>(() => PowderSearchConfig.Parse("<GordonsReloadingTool>", PowderSearchConfig.Default));

    [Fact]
    public void LastOpen_KeepsTheSettings_OlderFileHasNone()
    {
        var file = Path.Combine(Path.GetTempPath(), $"grt-ps-{Guid.NewGuid():N}.json");
        try
        {
            var c = PowderSearchConfig.Default with
            {
                Source = PowderSource.User, Range = PowderRange.Above, Factor = PowderFactor.Brisance, Tolerance = 75,
                P = new(true, 3.8e8, 3.7e8, 3.9e8), Blt = new(true, 0, 0, 0.5), LvEnabled = true, LvMin = 95, LvMax = 105,
                ZEnabled = true, ZMin = 98, Filters = new(PMax: true, ZMin: true), SortBy = "v_down",
            };
            LastOpen.Write(file, new LastOpen([], 0, PowderSearch: c, PowderSearchLive: true));
            var read = LastOpen.Read(file);
            Assert.Equal(c.ToXml(), read.PowderSearch!.ToXml());
            Assert.True(read.PowderSearchLive);
            LastOpen.Write(file, new LastOpen([], 0));
            Assert.Null(LastOpen.Read(file).PowderSearch);
            Assert.Null(LastOpen.Read(file).PowderSearchLive);
        }
        finally { File.Delete(file); }
    }
}
