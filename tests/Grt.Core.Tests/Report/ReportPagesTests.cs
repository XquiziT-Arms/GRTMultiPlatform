// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public sealed class ReportPagesTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "grt-pages-" + Guid.NewGuid().ToString("N"));

    public ReportPagesTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "en", "report"));
        Directory.CreateDirectory(Path.Combine(_root, "de", "report"));
        File.WriteAllText(Path.Combine(_root, "en", "report", "start.txt"), "en start");
        File.WriteAllText(Path.Combine(_root, "en", "report", "cartridge_drawing.txt"), "drawing");
        File.WriteAllText(Path.Combine(_root, "de", "report", "start.txt"), "de start");
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
        if (Directory.Exists(User)) Directory.Delete(User, true);
    }

    string User => _root + "-user";

    ReportPages WithUser(string lang = "en") => new(_root, lang, User);

    [Theory]
    [InlineData("report:Cartridge Drawing", "report:cartridge_drawing")]
    [InlineData(":report:start", "report:start")]
    [InlineData("en:report:start", "report:start")]
    [InlineData(" Report:Start ", "report:start")]
    public void Normalize_LikeDokuWiki(string id, string expected) =>
        Assert.Equal(expected, new ReportPages(_root, "en").Normalize(id));

    [Theory]
    [InlineData("default-full", "report:start", "report:default-full")]
    [InlineData("doku:report-info", "report:start", "doku:report-info")]
    [InlineData(":start", "report:start", "start")]
    [InlineData("en:syntax", "doku:start", "syntax")]
    public void Resolve_RelativeToCurrentNamespace(string id, string current, string expected) =>
        Assert.Equal(expected, new ReportPages(_root, "en").Resolve(id, current));

    [Fact]
    public void Read_UiLanguageFirst() => Assert.Equal("de start", new ReportPages(_root, "de").Read("report:start"));

    [Fact]
    public void Read_FallsBackToEnglish() =>
        Assert.Equal("drawing", new ReportPages(_root, "de").Read("report:Cartridge Drawing"));

    [Fact]
    public void Read_Missing_IsNull()
    {
        Assert.Null(new ReportPages(_root, "en").Read("doku:report-info"));
        Assert.Null(new ReportPages(_root, "en").Read("..:..:etc"));
        Assert.Null(new ReportPages(Path.Combine(_root, "nope"), "en").Read("report:start"));
    }

    [Fact]
    public void StartPage_TemplateNoteWins()
    {
        AppendixTab[] plain = [new NoteTab(1, "n", false, true, "x")];
        AppendixTab[] custom = [new NoteTab(1, "n", false, true, "x"), new NoteTab(2, "t", false, false, "my page", true)];
        Assert.Equal(ReportPages.StartId, ReportPages.StartPage(plain));
        Assert.Equal(ReportPages.CustomId, ReportPages.StartPage(custom));
        Assert.Equal("my page", ReportPages.TemplateText(custom));
        Assert.Null(ReportPages.TemplateText(plain));
    }

    [SampleFact]
    public void NoteTab_ReportTemplate_RoundTrips()
    {
        var path = Path.Combine(_root, "t.grtload");
        TestSupport.AppendixFixture.Write(Repo.Load("006"), path,
            """<appendix><note index="1" hasfocus="false" showinreport="false" title="T" reporttemplate="true" text="page" /></appendix>""");
        var doc = GrtLoadFile.Open(path);
        GrtLoadFile.Save(doc, path);
        var note = Assert.IsType<NoteTab>(Assert.Single(LoadAppendix.Read(GrtLoadFile.Open(path))));
        Assert.True(note.ReportTemplate);
    }

    [Fact]
    public void Read_UserCopyWins()
    {
        WithUser().Write("report:start", "mine");
        Assert.Equal("mine", WithUser().Read("report:start"));
        Assert.Equal("en start", new ReportPages(_root, "en").Read("report:start"));
    }

    [Fact]
    public void Read_Order_UserThenShipped_PerLanguage()
    {
        Directory.CreateDirectory(Path.Combine(User, "en", "report"));
        File.WriteAllText(Path.Combine(User, "en", "report", "start.txt"), "user en");
        Assert.Equal("de start", WithUser("de").Read("report:start"));   // shipped de before user en
        Assert.Equal("user en", WithUser("en").Read("report:start"));
        WithUser("de").Write("report:start", "user de");
        Assert.Equal("user de", WithUser("de").Read("report:start"));
        Assert.Equal("user en", WithUser("en").Read("report:start"));
    }

    [Fact]
    public void Write_ReplacesTheFile()
    {
        WithUser().Write("report:start", "first");
        var path = Path.Combine(User, "en", "report", "start.txt");
        Grt.Core.Tests.Atomic.AssertReplaced(path, () => WithUser().Write("report:start", "second"));
        Assert.Equal("second", File.ReadAllText(path));
    }

    [Fact]
    public void Write_NormalizesTheId_InUiLanguage()
    {
        WithUser("de").Write("report:New Page", "x");
        Assert.True(File.Exists(Path.Combine(User, "de", "report", "new_page.txt")));
        Assert.Equal("x", WithUser("de").Read("Report:new page"));
    }

    [Fact]
    public void Restore_BringsTheShippedPageBack()
    {
        var pages = WithUser();
        Assert.False(pages.IsEdited("report:start"));
        pages.Write("report:start", "mine");
        Assert.True(pages.IsEdited("report:start"));
        pages.Restore("report:start");
        Assert.False(pages.IsEdited("report:start"));
        Assert.Equal("en start", pages.Read("report:start"));
        pages.Restore("report:start");   // nothing to restore: no error
    }

    [Fact]
    public void Write_InvalidId_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => WithUser().Write("..:..:etc", "x"));
        Assert.Throws<InvalidOperationException>(() => WithUser().Write("report:", "x"));
        Assert.False(WithUser().IsEdited("..:..:etc"));
        Assert.False(Directory.Exists(User));
    }

    [Fact]
    public void NoUserRoot_ReadOnly()
    {
        var pages = new ReportPages(_root, "en");
        Assert.Throws<InvalidOperationException>(() => pages.Write("report:start", "x"));
        Assert.False(pages.IsEdited("report:start"));
        pages.Restore("report:start");
        Assert.Equal("en start", pages.Read("report:start"));
    }

    [Fact]
    public void Write_ReplacesAnEarlierCopy()
    {
        WithUser().Write("report:start", "one");
        WithUser().Write("report:start", "two");
        Assert.Equal("two", WithUser().Read("report:start"));
        Assert.Single(Directory.GetFiles(Path.Combine(User, "en", "report")));   // no temp file left
    }

    [Fact]
    public void TemplatePosition_IsTheTemplateNotesPosition()
    {
        AppendixTab[] tabs =
        [
            new NoteTab(1, "n", false, true, "x") { Position = 0 },
            new NoteTab(2, "t", false, false, "my page", true) { Position = 3 },
        ];
        Assert.Equal(3, ReportPages.TemplatePosition(tabs));
        Assert.Null(ReportPages.TemplatePosition([tabs[0]]));
    }
}
