// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Editing report pages: the shipped pages (doku/ in the test output) and a temp user folder.</summary>
public sealed class ReportEditTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _user = Path.Combine(Path.GetTempPath(), "grt-userpages-" + Guid.NewGuid().ToString("N"));
    readonly FakeDialogs _dialogs = new();
    readonly ReportPages _pages;

    public ReportEditTests() => _pages = new(Shipped, "en", _user);

    public void Dispose()
    {
        _ws.Dispose();
        _noDb.Dispose();
        if (Directory.Exists(_user)) Directory.Delete(_user, true);
        if (File.Exists(_user)) File.Delete(_user);
    }

    static string Shipped => Path.Combine(AppContext.BaseDirectory, "doku");
    static string ShippedStart => File.ReadAllText(Path.Combine(Shipped, "en", "report", "start.txt"));
    string UserStart => Path.Combine(_user, "en", "report", "start.txt");

    const string Template =
        """<appendix><note index="1" hasfocus="false" showinreport="false" title="T" reporttemplate="true" text="My%20page" /></appendix>""";

    ReportViewModel Report(LoadDocument? doc = null) => new(Load(doc ?? GrtLoadFile.Open(Samples.First)), _pages);

    DocumentViewModel Load(LoadDocument doc) => new(_ws, doc, _noDb, TestUserDb.Unused(), _dialogs, a => a());

    static LoadDocument TemplateDoc() => AppendixFixture.Doc(Samples.First, Template);

    static string Shown(ReportViewModel r) =>
        string.Concat(r.Blocks.OfType<DokuParagraph>().SelectMany(p => p.Inlines).OfType<DokuText>().Select(t => t.Text));

    static string NoteText(LoadDocument d) => LoadAppendix.Read(d).OfType<NoteTab>().Single().Text;

    [SampleAvaloniaFact]
    public void EditText_IsThePageSource()
    {
        var r = Report();
        Assert.False(r.IsTemplatePage);
        Assert.Equal(ShippedStart, r.EditText());
        Assert.False(r.CanRestore);
    }

    [SampleAvaloniaFact]
    public void EditText_MissingPage_IsEmpty()
    {
        var r = Report();
        r.Navigate("report:no-such-page");
        Assert.Equal("", r.EditText());
    }

    [SampleAvaloniaFact]
    public void SavePage_WritesTheUserCopy_AndRedraws()
    {
        var r = Report();
        r.SavePage(r.Document, r.CurrentId, "Hello there");
        Assert.Equal("Hello there", File.ReadAllText(UserStart));
        Assert.Equal("Hello there", Shown(r));
        Assert.True(r.CanRestore);
        Assert.Equal("Hello there", r.EditText());
    }

    [SampleAvaloniaFact]
    public void SavePage_MissingPage_CreatesIt()
    {
        var r = Report();
        r.Navigate("report:no-such-page");
        r.SavePage(r.Document, r.CurrentId, "New page");
        Assert.Equal("New page", Shown(r));
        Assert.True(File.Exists(Path.Combine(_user, "en", "report", "no-such-page.txt")));
    }

    [SampleAvaloniaFact]
    public void RestorePage_BringsTheOriginalBack()
    {
        var r = Report();
        r.SavePage(r.Document, r.CurrentId, "Hello there");
        r.RestorePage(r.CurrentId);
        Assert.False(File.Exists(UserStart));
        Assert.Equal(ShippedStart, r.EditText());
        Assert.False(r.CanRestore);
        Assert.NotEqual("Hello there", Shown(r));
    }

    [SampleAvaloniaFact]
    public void TemplatePage_SaveWritesTheNote()
    {
        var doc = TemplateDoc();
        var r = Report(doc);
        Assert.True(r.IsTemplatePage);
        Assert.False(r.CanRestore);
        Assert.Equal("My page", r.EditText());
        r.SavePage(r.Document, ReportPages.CustomId, "New text");
        Assert.Equal("New text", NoteText(doc));
        Assert.True(doc.Changed);
        Assert.Equal("New text", Shown(r));
        Assert.False(Directory.Exists(_user));   // nothing in the user folder
    }

    [SampleAvaloniaFact]
    public void TemplatePage_NoteGone_Throws()
    {
        var doc = TemplateDoc();
        var r = Report(doc);
        doc.RemoveAppendixTab(0);
        var e = Assert.Throws<InvalidOperationException>(() => r.SavePage(r.Document, ReportPages.CustomId, "x"));
        Assert.Equal(Strings.Get("Report_TemplateGone"), e.Message);
    }

    [SampleAvaloniaFact]
    public void Editor_OpensOnTheShownPage()
    {
        var e = new PageEditViewModel(Report());
        Assert.Equal(ReportPages.StartId, e.PageId);
        Assert.Equal("Edit: report:start", e.Title);
        Assert.Equal(ShippedStart, e.Text);
        Assert.False(e.IsDirty);
        Assert.True(e.ShowRestore);
        Assert.False(e.CanRestore);
    }

    [SampleAvaloniaFact]
    public async Task Save_WritesAndClearsDirty()
    {
        var r = Report();
        var e = new PageEditViewModel(r) { Text = "Edited" };
        Assert.True(e.IsDirty);
        Assert.True(await e.SaveAsync());
        Assert.False(e.IsDirty);
        Assert.Equal("Edited", Shown(r));
    }

    [SampleAvaloniaFact]
    public async Task Save_Fails_ShowsWhyAndKeepsText()
    {
        File.WriteAllText(_user, "");   // the user folder is a file: nothing can be written below it
        var e = new PageEditViewModel(Report()) { Text = "Edited" };
        Assert.False(await e.SaveAsync());
        Assert.StartsWith("Could not save report:start:", Assert.Single(_dialogs.Errors));
        Assert.Equal("Edited", e.Text);
        Assert.True(e.IsDirty);
    }

    [SampleAvaloniaFact]
    public async Task Save_TemplateWhileLocked_ShowsErrorAndKeepsText()
    {
        var doc = TemplateDoc();
        var e = new PageEditViewModel(Report(doc)) { Text = "Edited" };
        doc.Locked = true;
        Assert.False(await e.SaveAsync());
        Assert.Single(_dialogs.Errors);
        Assert.True(e.IsDirty);
        doc.Locked = false;
        Assert.Equal("My page", NoteText(doc));
    }

    [SampleAvaloniaFact]
    public async Task Save_TemplateAfterSwitchingLoads_WritesTheEditedLoad()
    {
        var (a, b) = (TemplateDoc(), TemplateDoc());
        var r = Report(a);
        var e = new PageEditViewModel(r) { Text = "Edited" };
        r.Retarget(Load(b));   // the user picked another tab while the editor was open
        Assert.True(await e.SaveAsync());
        Assert.Equal("Edited", NoteText(a));
        Assert.Equal("My page", NoteText(b));
        Assert.False(b.Changed);
    }

    [SampleAvaloniaFact]
    public async Task Save_TemplateAfterLoadClosed_ShowsWhy()
    {
        var (a, b) = (TemplateDoc(), TemplateDoc());
        var r = Report(a);
        var e = new PageEditViewModel(r) { Text = "Edited" };
        var closed = r.Document;
        r.Retarget(Load(b));
        closed.Dispose();   // the edited load's tab was closed
        Assert.False(await e.SaveAsync());
        Assert.Contains(Strings.Get("Report_TemplateGone"), Assert.Single(_dialogs.Errors));
        Assert.Equal("My page", NoteText(b));
    }

    [SampleAvaloniaFact]
    public async Task Save_TemplateGone_ShowsWhy()
    {
        var doc = TemplateDoc();
        var e = new PageEditViewModel(Report(doc)) { Text = "Edited" };
        doc.RemoveAppendixTab(0);
        Assert.False(await e.SaveAsync());
        Assert.Contains(Strings.Get("Report_TemplateGone"), Assert.Single(_dialogs.Errors));
    }

    [SampleAvaloniaFact]
    public void Editor_OnTemplatePage_HasNoRestore()
    {
        var e = new PageEditViewModel(Report(TemplateDoc()));
        Assert.False(e.ShowRestore);
        Assert.Equal("My page", e.Text);
    }

    [SampleAvaloniaFact]
    public async Task CanClose_Unchanged_DoesNotAsk()
    {
        var e = new PageEditViewModel(Report());
        Assert.True(await e.CanCloseAsync());
        Assert.Empty(_dialogs.Asked);
    }

    [SampleAvaloniaFact]
    public async Task CanClose_Changed_Cancel_StaysOpen()
    {
        var e = new PageEditViewModel(Report()) { Text = "Edited" };
        Assert.False(await e.CanCloseAsync());   // FakeDialogs answers Cancel by default
        Assert.Equal("report:start", Assert.Single(_dialogs.Asked));
        Assert.False(File.Exists(UserStart));
    }

    [SampleAvaloniaFact]
    public async Task CanClose_Changed_Discard_WritesNothing()
    {
        _dialogs.PageSaves.Enqueue(SaveChoice.Discard);
        var e = new PageEditViewModel(Report()) { Text = "Edited" };
        Assert.True(await e.CanCloseAsync());
        Assert.False(File.Exists(UserStart));
    }

    [SampleAvaloniaFact]
    public async Task CanClose_Changed_Save_Writes()
    {
        _dialogs.PageSaves.Enqueue(SaveChoice.Save);
        var e = new PageEditViewModel(Report()) { Text = "Edited" };
        Assert.True(await e.CanCloseAsync());
        Assert.Equal("Edited", File.ReadAllText(UserStart));
    }

    [SampleAvaloniaFact]
    public async Task Restore_AsksFirst()
    {
        var r = Report();
        r.SavePage(r.Document, r.CurrentId, "Mine");
        var e = new PageEditViewModel(r);
        Assert.True(e.CanRestore);
        _dialogs.Confirms.Enqueue(false);
        Assert.False(await e.RestoreAsync());
        Assert.True(File.Exists(UserStart));
        _dialogs.Confirms.Enqueue(true);
        Assert.True(await e.RestoreAsync());
        Assert.False(File.Exists(UserStart));
        Assert.Equal(ShippedStart, r.EditText());
    }
}
