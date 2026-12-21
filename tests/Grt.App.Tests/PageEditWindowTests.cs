// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

public sealed class PageEditWindowTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly string _user = Path.Combine(Path.GetTempPath(), "grt-userpages-" + Guid.NewGuid().ToString("N"));
    readonly FakeDialogs _dialogs = new();
    readonly ReportPages _pages;

    public PageEditWindowTests() => _pages = new(Path.Combine(AppContext.BaseDirectory, "doku"), "en", _user);

    public void Dispose()
    {
        _ws.Dispose();
        _noDb.Dispose();
        if (Directory.Exists(_user)) Directory.Delete(_user, true);
    }

    ReportViewModel Report(LoadDocument? doc = null) =>
        new(new DocumentViewModel(_ws, doc ?? GrtLoadFile.Open(Samples.First), _noDb, TestUserDb.Unused(), _dialogs, a => a()), _pages);

    static PageEditWindow Open(PageEditViewModel e)
    {
        var w = new PageEditWindow { DataContext = e };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    static void Click(Window w, string button)
    {
        w.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [SampleAvaloniaFact]
    public void Shows_TheText_InAnEditableBox()
    {
        var e = new PageEditViewModel(Report());
        var w = Open(e);
        var box = w.FindControl<TextBox>("Source")!;
        Assert.Equal(e.Text, box.Text);
        Assert.True(box.AcceptsReturn);
        Assert.True(box.AcceptsTab);
        Assert.Equal("Edit: report:start", w.Title);
        Assert.True(w.FindControl<Button>("RestoreButton")!.IsVisible);
        Assert.False(w.FindControl<Button>("RestoreButton")!.IsEnabled);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void Save_WritesClosesAndRedraws()
    {
        var r = Report();
        var w = Open(new PageEditViewModel(r));
        w.FindControl<TextBox>("Source")!.Text = "Typed here";
        Click(w, "SaveButton");
        Assert.False(w.IsVisible);
        Assert.Equal("Typed here", _pages.Read(ReportPages.StartId));
        Assert.Equal("Typed here", r.EditText());
    }

    [SampleAvaloniaFact]
    public void Cancel_WithChanges_AsksAndStaysOpen()
    {
        var w = Open(new PageEditViewModel(Report()));
        w.FindControl<TextBox>("Source")!.Text = "Typed here";
        Click(w, "CancelButton");   // FakeDialogs answers Cancel
        Assert.True(w.IsVisible);
        Assert.Equal("report:start", Assert.Single(_dialogs.Asked));
        _dialogs.PageSaves.Enqueue(SaveChoice.Discard);
        w.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        Assert.False(_pages.IsEdited(ReportPages.StartId));
    }

    [SampleAvaloniaFact]
    public void Cancel_Unchanged_ClosesWithoutAsking()
    {
        var w = Open(new PageEditViewModel(Report()));
        Click(w, "CancelButton");
        Assert.False(w.IsVisible);
        Assert.Empty(_dialogs.Asked);
    }

    [SampleAvaloniaFact]
    public void TemplatePage_HidesRestore()
    {
        var doc = AppendixFixture.Doc(Samples.First,
            """<appendix><note index="1" hasfocus="false" showinreport="false" title="T" reporttemplate="true" text="My%20page" /></appendix>""");
        var w = Open(new PageEditViewModel(Report(doc)));
        Assert.False(w.FindControl<Button>("RestoreButton")!.IsVisible);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void ReportWindow_EditThisPage_OpensTheEditor()
    {
        var r = Report();
        var rw = new ReportWindow { DataContext = r };
        rw.Show();
        Dispatcher.UIThread.RunJobs();
        var edit = rw.FindControl<Button>("EditButton")!;
        Assert.Equal("Edit this Page", edit.Content);
        edit.Command!.Execute(edit.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        var editor = Assert.Single(_dialogs.PageEditors);
        Assert.Equal(r.EditText(), editor.Text);
        rw.Close();
    }
}
