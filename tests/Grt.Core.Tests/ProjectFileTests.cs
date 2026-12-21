// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml;
using Xunit;

namespace Grt.Core.Tests;

public sealed class ProjectFileTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-project-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>The file as GRT's XmlString writes it, with Windows paths.</summary>
    const string GrtWritten = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
        <GordonsReloadingTool>
        <project>
        <window maximized="false" x="62" y="69" w="1429" h="821" />
        <file path="C:\Users\gordon\Documents\GRT\308 Win 168gr.grtload" />
        <file active="true" path="C:\Users\gordon\Documents\GRT\6.5 Creedmoor.grtload" />
        <file path="  C:\loads\third.grtload  " />
        </project>
        </GordonsReloadingTool>
        """;

    [Fact]
    public void Parse_GrtWritten_GivesPathsActiveAndWindow()
    {
        var p = ProjectFile.Parse(GrtWritten);
        Assert.Equal([@"C:\Users\gordon\Documents\GRT\308 Win 168gr.grtload", @"C:\Users\gordon\Documents\GRT\6.5 Creedmoor.grtload",
            @"C:\loads\third.grtload"], p.Items);
        Assert.Equal(1, p.ActiveIdx);
        Assert.Equal(new WindowRect(62, 69, 1429, 821, false), p.Window);
    }

    [Fact]
    public void Parse_AttributeOrderIsFree_AndValIsLenient()
    {
        var p = ProjectFile.Parse("""
            <GordonsReloadingTool><project>
            <file path="/a.grtload" active="TRUE" />
            <window h="600.7" w="800" y="-5" x="." maximized="True" />
            </project></GordonsReloadingTool>
            """);
        Assert.Equal(["/a.grtload"], p.Items);
        Assert.Equal(0, p.ActiveIdx);
        Assert.Equal(new WindowRect(0, -5, 800, 600, true), p.Window);
    }

    [Fact]
    public void Parse_NoActiveFile_IsFirst_NoWindow_IsNull()
    {
        var p = ProjectFile.Parse("<GordonsReloadingTool><project><file path=\"/a\" /><file path=\"/b\" /></project></GordonsReloadingTool>");
        Assert.Equal(0, p.ActiveIdx);
        Assert.Null(p.Window);
    }

    [Fact]
    public void Parse_BlankOrMissingPath_IsSkipped()
    {
        var p = ProjectFile.Parse("<GordonsReloadingTool><project><file path=\"  \" /><file /><file active=\"true\" path=\"/b\" /></project></GordonsReloadingTool>");
        Assert.Equal(["/b"], p.Items);
        Assert.Equal(0, p.ActiveIdx);
    }

    [Fact]
    public void Parse_WithoutProjectNode_Throws()
    {
        var e = Assert.Throws<FormatException>(() => ProjectFile.Parse("<GordonsReloadingTool><nope /></GordonsReloadingTool>"));
        Assert.Contains("<project>", e.Message);
    }

    [Fact]
    public void Parse_BadXml_ThrowsXmlException() =>
        Assert.Throws<XmlException>(() => ProjectFile.Parse("<GordonsReloadingTool><project>"));

    [Fact]
    public void ToXml_IsGrtsLayout()
    {
        var p = new ProjectFile(["/abs/path/a.grtload", "/abs/path/b.grtload"], 1, new WindowRect(62, 69, 1429, 821, false));
        Assert.Equal("""
            <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
            <GordonsReloadingTool>
            <project>
            <window maximized="false" x="62" y="69" w="1429" h="821" />
            <file path="/abs/path/a.grtload" />
            <file active="true" path="/abs/path/b.grtload" />
            </project>
            </GordonsReloadingTool>

            """.ReplaceLineEndings("\n"), p.ToXml());
    }

    [Fact]
    public void WriteThenRead_RoundTrips_PathsNeedingEscapes()
    {
        var file = Path.Combine(_dir, "my project.grtproject");
        var p = new ProjectFile(["/x/Tom & \"Jerry\" <1>.grtload", "/y/b.grtload"], 0, new WindowRect(-8, 0, 1600, 1000, true));
        p.Write(file);
        var read = ProjectFile.Read(file);
        Assert.Equal(p.Items, read.Items);
        Assert.Equal(p.ActiveIdx, read.ActiveIdx);
        Assert.Equal(p.Window, read.Window);
    }

    [Fact]
    public void Read_GrtWrittenFile()
    {
        var file = Path.Combine(_dir, "grt.grtproject");
        File.WriteAllText(file, GrtWritten);
        Assert.Equal(3, ProjectFile.Read(file).Items.Count);
    }

    [Fact]
    public void Write_ReplacesTheFile_NeverRewritesItInPlace()
    {
        var file = Path.Combine(_dir, "keep.grtproject");
        new ProjectFile(["/a.grtload"], 0, null).Write(file);
        Atomic.AssertReplaced(file, () => new ProjectFile(["/a.grtload", "/b.grtload"], 1, null).Write(file));
        Assert.Equal(2, ProjectFile.Read(file).Items.Count);
    }
}
