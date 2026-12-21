// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.LogicalTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The "Show in report" box on the appendix tabs (report sub-project 2).</summary>
public sealed class ShowInReportTests : IDisposable
{
    // no recompute after an edit: these tests never need one, and with the inline post a worker compute's
    // queued report render can land after (and over) the test thread's render (TheOpenReport_FollowsTheBox)
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMinutes(10));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));
    readonly DocumentViewModel _vm;

    public ShowInReportTests()
    {
        _ws.Add(_doc);
        _vm = new DocumentViewModel(_ws, _doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
    }

    public void Dispose() { _vm.Dispose(); _ws.Dispose(); _noDb.Dispose(); }

    AppendixTabViewModel Titled(string title) => _vm.AppendixTabs.Single(t => t.Title == title);
    bool Stored(string title) => LoadAppendix.Read(_doc).Single(t => t.Title == title).ShowInReport;

    [SampleTheory]
    [InlineData("Imported Measurement", true)]
    [InlineData("My Note", false)]
    [InlineData("Pictures", false)]
    public void Ticking_WritesTheTab_AsOneUndoStep(string title, bool show)
    {
        var tab = Titled(title);
        tab.ShowInReport = show;
        Assert.Equal(show, Stored(title));
        Assert.Equal(show, tab.ShowInReport);
        Assert.True(_doc.CanUndo);
    }

    [SampleFact]
    public void Locked_Refuses_AndTheBoxShowsTheStoredValueAgain()
    {
        var tab = Titled("My Note");
        var raised = new List<string?>();
        tab.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        _doc.Locked = true;
        tab.ShowInReport = false;
        Assert.True(Stored("My Note"));
        Assert.True(tab.ShowInReport);
        Assert.Contains(nameof(AppendixTabViewModel.ShowInReport), raised);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void UndoAndRedo_MoveTheBox()
    {
        var tab = Titled("My Note");
        tab.ShowInReport = false;
        _doc.Undo();
        Assert.True(tab.ShowInReport);
        _doc.Redo();
        Assert.False(tab.ShowInReport);
    }

    [SampleFact]
    public void AClosedTab_WritesNothing()
    {
        var tab = Titled("My Note");
        _doc.RemoveAppendixTab(LoadAppendix.Find(_doc, tab.Id)!.Value.Position);
        var undo = _doc.CanUndo;
        tab.ShowInReport = false;
        Assert.DoesNotContain(LoadAppendix.Read(_doc), t => t.Title == "My Note");
        Assert.Equal(undo, _doc.CanUndo);
    }

    [SampleAvaloniaFact]
    public void TheOpenReport_FollowsTheBox()
    {
        ScreenBuildTests.Until(() => !_vm.IsComputing && _vm.Curves.Count > 0); // the first compute is in, so every render below is ours
        var report = new ReportViewModel(_vm, new ReportPages(Path.Combine(AppContext.BaseDirectory, "doku"), "en"));
        report.Navigate("report:default-full");
        bool Shows(string title) => report.Blocks.OfType<DokuHeading>()
            .Any(h => h.Inlines.OfType<DokuText>().Any(t => t.Text.Contains(title)));
        Assert.False(Shows("Imported Measurement"));
        Titled("Imported Measurement").ShowInReport = true;
        Assert.True(Shows("Imported Measurement"));
        Titled("Imported Measurement").ShowInReport = false;
        Assert.False(Shows("Imported Measurement"));
    }

    /// <summary>Picture tabs get a Show in report box like notes (GRT had none); it writes the tab,
    /// which a GMP report design's "Tabs marked Show in report" prints. GRT's own report pages still never print them.</summary>
    [SampleAvaloniaFact]
    public void PicturesTab_AndNoteTab_HaveAShowInReportBox()
    {
        static CheckBox Box(Control view) => Assert.Single(view.GetLogicalDescendants().OfType<CheckBox>());
        var window = new Window
        {
            Content = new StackPanel
            {
                Children =
                {
                    new GalleryTabView { DataContext = Titled("Pictures") },
                    new NoteTabView { DataContext = Titled("My Note") },
                },
            },
        };
        window.Show();
        var panel = (StackPanel)window.Content!;
        var pictures = Box(panel.Children[0]);
        Box(panel.Children[1]);
        bool was = Stored("Pictures");
        Assert.Equal(was, pictures.IsChecked);
        pictures.IsChecked = !was;
        Assert.Equal(!was, Stored("Pictures"));
        window.Close();
    }

    /// <summary>The Pictures tab's title box: Enter renames, Esc puts the stored title back.</summary>
    [SampleAvaloniaFact]
    public void PicturesTab_TitleBox_EnterRenames_EscPutsItBack()
    {
        var view = new GalleryTabView { DataContext = Titled("Pictures") };
        var window = new Window { Content = view };
        window.Show();
        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
        var box = view.TitleBox;
        box.Focus();
        box.SelectAll();
        window.KeyTextInput("Chrono vs Sim");
        Press(PhysicalKey.Enter);
        Assert.Equal("Chrono vs Sim", LoadAppendix.Read(_doc).OfType<GalleryTab>().Single().Title);
        box.SelectAll();
        window.KeyTextInput("Other");
        Press(PhysicalKey.Escape);
        Assert.Equal("Chrono vs Sim", box.Text);
        var items = LoadAppendix.Read(_doc).OfType<GalleryTab>().Single().Items.Count;
        ((GalleryTabViewModel)view.DataContext!).SelectAllCommand.Execute(null);
        box.Focus();
        box.SelectAll();
        Press(PhysicalKey.Backspace);   // empties the box
        Press(PhysicalKey.Backspace);   // nothing left to delete: the pictures stay
        Press(PhysicalKey.Delete);
        Assert.Equal(items, LoadAppendix.Read(_doc).OfType<GalleryTab>().Single().Items.Count);
        window.Close();
    }

    /// <summary>The Pictures tab counts its pictures and files in a box just after the title, which moves right as
    /// the title grows.</summary>
    [SampleAvaloniaFact]
    public void PicturesTab_CountBox_ShowsItemCount_AfterTitle()
    {
        var (view, window) = ShowPictures();
        var items = LoadAppendix.Read(_doc).OfType<GalleryTab>().Single().Items.Count;
        Assert.Equal(items.ToString(), view.CountBox.Text);
        double Left() => view.CountBox.TranslatePoint(new Point(0, 0), view)!.Value.X;
        double TitleRight() => view.TitleBox.TranslatePoint(new Point(view.TitleBox.Bounds.Width, 0), view)!.Value.X;
        var before = Left();
        Assert.True(before >= TitleRight());
        Type(window, view.TitleBox, "Published Load Data with a much longer name");
        window.UpdateLayout();
        Assert.True(Left() > before);
        Assert.True(Left() >= TitleRight());
        window.Close();
    }

    (GalleryTabView View, Window Window) ShowPictures()
    {
        var view = new GalleryTabView { DataContext = Titled("Pictures") };
        var window = new Window { Content = new StackPanel { Children = { view, new Button() } } };
        window.Show();
        return (view, window);
    }

    static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.SelectAll();
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    string PicturesTitle => LoadAppendix.Read(_doc).OfType<GalleryTab>().Single().Title;

    [SampleAvaloniaFact]
    public void PicturesTab_TitleBox_LeavingTheBoxRenames()
    {
        var (view, window) = ShowPictures();
        Type(window, view.TitleBox, "Targets");
        ((Panel)window.Content!).Children[1].Focus();
        Assert.Equal("Targets", PicturesTitle);
        window.Close();
    }

    [SampleAvaloniaFact]
    public void PicturesTab_TitleBox_Locked_KeepsTheTitle()
    {
        var (view, window) = ShowPictures();
        _doc.Locked = true;
        Type(window, view.TitleBox, "Targets");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("Pictures", PicturesTitle);
        Assert.Equal("Pictures", view.TitleBox.Text);
        window.Close();
    }

    /// <summary>A title change underneath (Undo) doesn't wipe what is being typed.</summary>
    [SampleAvaloniaFact]
    public void PicturesTab_TitleBox_UndoWhileTyping_KeepsTheTypedText()
    {
        var (view, window) = ShowPictures();
        Type(window, view.TitleBox, "Targets");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Type(window, view.TitleBox, "Draft");
        _doc.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Pictures", PicturesTitle);
        Assert.Equal("Draft", view.TitleBox.Text);
        window.Close();
    }

    /// <summary>The view switched to another tab while typing: the title goes to the tab it was typed in.</summary>
    [SampleAvaloniaFact]
    public void PicturesTab_TitleBox_SwitchingTabsWhileTyping_RenamesTheTabTypedIn()
    {
        var (view, window) = ShowPictures();
        Type(window, view.TitleBox, "Targets");
        view.DataContext = Titled("My Note");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Targets", PicturesTitle);
        Assert.Equal("My Note", LoadAppendix.Read(_doc).OfType<NoteTab>().Single().Title);
        window.Close();
    }
}
