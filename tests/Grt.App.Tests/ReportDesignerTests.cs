// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Report Designer window's model, and report designs shown in the report window.</summary>
public sealed class ReportDesignerTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "gmp-reports-" + Guid.NewGuid().ToString("N"));
    readonly ReportDesigns _store;
    readonly FakeDialogs _dialogs = new();

    public ReportDesignerTests() => _store = new ReportDesigns(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    ReportDesignerViewModel Designer(string? initial = null) => new(_store, _dialogs, () => null, initial);

    [Fact]
    public void Opens_TheBuiltIn_ReadOnly()
    {
        var vm = Designer();
        Assert.Equal(ReportDesigns.BuiltInName, vm.Current);
        Assert.True(vm.IsReadOnly);
        Assert.Equal(ReportDesigns.BuiltIn().Sections.Count, vm.Sections.Count);
        vm.AddSectionCommand.Execute(null);
        Assert.Equal(ReportDesigns.BuiltIn().Sections.Count, vm.Sections.Count);
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task New_Add_Save_RoundTrips()
    {
        var vm = Designer();
        int changed = 0;
        vm.Changed = () => changed++;
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("Rd_NewName"), vm.Current);
        Assert.False(vm.IsReadOnly);
        Assert.Contains(vm.Current, vm.Names);

        vm.Search = "pressure";
        var pick = vm.Picker.First(r => r.Def?.Key == "result:MaxPressure");
        Assert.True(vm.Picker[0].IsGroup);
        vm.Add(pick);
        Assert.True(vm.IsDirty);
        var item = Assert.Single(vm.SelectedSection!.Items);
        item.Label = "Pmax";
        item.Decimals = "2";
        vm.SelectedSection.Columns = 5;
        Assert.Equal(ReportSection.MaxColumns, vm.SelectedSection.Columns);

        Assert.True(await vm.SaveAsync());
        Assert.False(vm.IsDirty);
        var saved = _store.Load(vm.Current)!;
        var s = Assert.Single(saved.Sections);
        Assert.Equal(3, s.Columns);
        var i = Assert.Single(s.Items);
        Assert.Equal(("result:MaxPressure", "Pmax", (int?)2), (i.Key, i.Label, i.Decimals));
        Assert.True(changed >= 2);
    }

    /// <summary>A section's label and value widths; blank is automatic, odd text is ignored, numbers 1-100.</summary>
    [Fact]
    public async Task SectionWidths_AreSaved()
    {
        var vm = Designer();
        await vm.NewCommand.ExecuteAsync(null);
        var sec = vm.SelectedSection!;
        Assert.Equal(("", ""), (sec.LabelWidth, sec.ValueWidth));
        sec.LabelWidth = " 25 ";
        Assert.True(vm.IsDirty);
        sec.ValueWidth = "abc";
        Assert.Equal(((int?)25, (int?)null), (sec.ToSection().LabelWidth, sec.ToSection().ValueWidth));
        sec.ValueWidth = "300";
        Assert.Equal(100, sec.ToSection().ValueWidth);
        sec.ValueWidth = "0";
        Assert.Null(sec.ToSection().ValueWidth);
        sec.ValueWidth = "40";
        Assert.True(await vm.SaveAsync());
        var saved = _store.Load(vm.Current)!.Sections[0];
        Assert.Equal(((int?)25, (int?)40), (saved.LabelWidth, saved.ValueWidth));
        var again = Designer(vm.Current).SelectedSection!;
        Assert.Equal(("25", "40"), (again.LabelWidth, again.ValueWidth));
    }

    /// <summary>The "Start on a new page" tick is a change, is saved, and opens again ticked.</summary>
    [Fact]
    public async Task SectionNewPage_IsSaved()
    {
        var vm = Designer();
        await vm.NewCommand.ExecuteAsync(null);
        var sec = vm.SelectedSection!;
        Assert.False(sec.NewPage);
        Assert.True(await vm.SaveAsync());
        Assert.False(vm.IsDirty);
        sec.NewPage = true;
        Assert.True(vm.IsDirty);
        Assert.True(await vm.SaveAsync());
        Assert.True(_store.Load(vm.Current)!.Sections[0].NewPage);
        Assert.True(Designer(vm.Current).SelectedSection!.NewPage);
    }

    /// <summary>An item's "Start on a new page" tick is a change, shows in the list, is saved and opens again ticked.</summary>
    [Fact]
    public async Task ItemNewPage_IsSaved()
    {
        var vm = Designer();
        await vm.DuplicateCommand.ExecuteAsync(null);
        var sec = vm.Sections.First(s => s.Items.Count > 1);
        vm.SelectedSection = sec;
        var item = sec.Items[1];
        Assert.True(await vm.SaveAsync());
        Assert.False(vm.IsDirty);
        var shown = item.Shown;
        item.NewPage = true;
        Assert.True(vm.IsDirty);
        Assert.NotEqual(shown, item.Shown);
        Assert.Contains(Strings.Get("Rd_NewPage"), item.Shown);
        Assert.True(await vm.SaveAsync());
        var at = vm.Sections.IndexOf(sec);
        Assert.True(_store.Load(vm.Current)!.Sections[at].Items[1].NewPage);
        Assert.False(_store.Load(vm.Current)!.Sections[at].Items[0].NewPage);
        Assert.True(Designer(vm.Current).Sections[at].Items[1].NewPage);
    }

    /// <summary>The marked tabs' "Start each tab on a new page" tick is a change, shows in the list, is saved and opens
    /// again ticked; only that item has it.</summary>
    [Fact]
    public async Task EachTabNewPage_IsSaved()
    {
        var vm = Designer();
        await vm.DuplicateCommand.ExecuteAsync(null);
        var sec = vm.Sections.First(s => s.Items.Any(i => i.IsMarkedTabs));
        vm.SelectedSection = sec;
        var item = sec.Items.Single(i => i.IsMarkedTabs);
        Assert.DoesNotContain(vm.Sections.SelectMany(s => s.Items), i => i != item && i.IsMarkedTabs);
        Assert.True(await vm.SaveAsync());
        Assert.False(vm.IsDirty);
        Assert.DoesNotContain(Strings.Get("Rd_EachTabNewPage"), item.Shown);
        item.EachTabNewPage = true;
        Assert.True(vm.IsDirty);
        Assert.EndsWith("· " + Strings.Get("Rd_EachTabNewPage"), item.Shown);
        Assert.True(await vm.SaveAsync());
        var at = vm.Sections.IndexOf(sec);
        Assert.True(_store.Load(vm.Current)!.Sections[at].Items[0].EachTabNewPage);
        Assert.True(Designer(vm.Current).Sections[at].Items[0].EachTabNewPage);
    }

    /// <summary>A design made when "pictures marked" was offered still lists it by name, and it can be removed; the
    /// values to add no longer include it.</summary>
    [Fact]
    public void PicturesMarked_IsNotOffered_ButAnEarlierDesignShowsIt()
    {
        _store.Save(new ReportDesign
        {
            Name = "Old",
            Sections = [new ReportSection { Heading = "P", Items = [new ReportItem { Key = "pictures:marked" }] }],
        });
        var vm = Designer("Old");
        Assert.DoesNotContain(vm.Picker, r => r.Def?.Key == "pictures:marked");
        var item = Assert.Single(vm.SelectedSection!.Items);
        Assert.True(item.IsKnown);
        Assert.False(item.IsMarkedTabs);
        Assert.Equal("Pictures marked Show in report  (Pictures)", item.Shown);
        vm.SelectedItem = item;
        vm.RemoveItemCommand.Execute(null);
        Assert.Empty(vm.SelectedSection.Items);
    }

    [Fact]
    public async Task Duplicate_MakesAnEditableCopy()
    {
        var vm = Designer();
        await vm.DuplicateCommand.ExecuteAsync(null);
        Assert.Equal(ReportDesigns.BuiltInName + " copy", vm.Current);
        Assert.False(vm.IsReadOnly);
        Assert.Equal(ReportDesigns.BuiltIn().Sections.Count, vm.Sections.Count);
    }

    [Fact]
    public async Task Rename_And_Delete()
    {
        _store.Create("A");
        var vm = Designer("A");
        vm.NameText = "B";
        await vm.RenameCommand.ExecuteAsync(null);
        Assert.Equal("B", vm.Current);
        Assert.Equal([.. ReportDesigns.BuiltInNames, "B"], vm.Names);

        _dialogs.Confirms.Enqueue(false);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.True(_store.Exists("B"));
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.False(_store.Exists("B"));
        Assert.Equal(ReportDesigns.BuiltInName, vm.Current);
        Assert.Contains(Strings.Format("Rd_DeleteAsk", "B"), _dialogs.Asked);
    }

    [Fact]
    public async Task Rename_ToATakenName_ShowsWhy()
    {
        _store.Create("A");
        _store.Create("B");
        var vm = Designer("A");
        vm.NameText = "B";
        await vm.RenameCommand.ExecuteAsync(null);
        Assert.Equal("A", vm.Current);
        Assert.Equal("A", vm.NameText);
        Assert.Equal([Strings.Format("Cd_Duplicate", "B")], _dialogs.Errors);
    }

    /// <summary>The usual naming mistakes are said in the GUI's language, not as the store's English
    /// exception.</summary>
    [Theory]
    [InlineData("b", "Cd_Duplicate", "b")]
    [InlineData(ReportDesigns.BuiltInName, "Cd_Duplicate", ReportDesigns.BuiltInName)]
    [InlineData("CON", "Rd_Reserved", "CON")]
    [InlineData("...", "Rd_NeedsName", "")]
    public async Task Rename_Mistakes_AreTranslated(string to, string key, string shown)
    {
        _store.Create("A");
        _store.Create("B");
        var vm = Designer("A");
        vm.NameText = to;
        await vm.RenameCommand.ExecuteAsync(null);
        Assert.Equal("A", vm.Current);
        Assert.Equal([Strings.Format(key, shown)], _dialogs.Errors);
    }

    [Fact]
    public async Task Switching_WithEdits_Asks()
    {
        _store.Create("A");
        _store.Create("B");
        var vm = Designer("A");
        vm.AddSectionCommand.Execute(null);
        Assert.True(vm.IsDirty);

        _dialogs.PageSaves.Enqueue(SaveChoice.Cancel);
        Assert.False(await vm.SelectAsync("B"));
        Assert.Equal("A", vm.Current);
        Assert.Equal("A", vm.SelectedName);

        _dialogs.PageSaves.Enqueue(SaveChoice.Save);
        Assert.True(await vm.SelectAsync("B"));
        Assert.Equal("B", vm.Current);
        Assert.Equal(2, _store.Load("A")!.Sections.Count);

        vm.RemoveSectionCommand.Execute(null);
        _dialogs.PageSaves.Enqueue(SaveChoice.Discard);
        Assert.True(await vm.CanCloseAsync());
        Assert.Single(_store.Load("B")!.Sections);
    }

    [Fact]
    public void Items_MoveAndRemove()
    {
        _store.Save(new ReportDesign
        {
            Name = "A",
            Sections = [new ReportSection { Items = [new() { Key = "field:caliber.oal" }, new() { Key = "future:x" }] }],
        });
        var vm = Designer("A");
        var s = vm.Sections[0];
        Assert.Contains("future:x", s.Items[1].Name);
        Assert.False(s.Items[1].IsKnown);
        vm.SelectedSection = s;
        vm.SelectedItem = s.Items[1];
        vm.ItemUpCommand.Execute(null);
        Assert.Equal("future:x", s.Items[0].Key);
        vm.RemoveItemCommand.Execute(null);
        Assert.Equal("field:caliber.oal", Assert.Single(s.Items).Key);
        // an unknown key is kept as it is
        Assert.Equal("future:x", Designer("A").Design().Sections[0].Items[1].Key);
    }

    [Fact]
    public async Task Show_WithoutALoad_SaysSo()
    {
        _store.Create("A");
        var vm = Designer("A");
        string? shown = null;
        vm.ShowReport = n => shown = n;
        await vm.ShowCommand.ExecuteAsync(null);
        Assert.Null(shown);
        Assert.Equal([Strings.Get("Rd_NoLoad")], _dialogs.Errors);
    }

    [Fact]
    public async Task PendingName_IsDirty_AndSaveRenames()
    {
        _store.Create("A");
        var vm = Designer("A");
        vm.NameText = "B";
        Assert.True(vm.IsDirty);
        Assert.True(await vm.SaveAsync());
        Assert.Equal("B", vm.Current);
        Assert.False(_store.Exists("A"));
        Assert.True(_store.Exists("B"));
        Assert.False(vm.IsDirty);
        vm.NameText = "C";
        vm.NameText = "B";
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task RenameAndDelete_TellTheReport()
    {
        _store.Create("A");
        var vm = Designer("A");
        var moves = new List<(string, string?)>();
        vm.Moved = (from, to) => moves.Add((from, to));
        vm.NameText = "B";
        await vm.RenameCommand.ExecuteAsync(null);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal([("A", (string?)"B"), ("B", null)], moves);
    }

    /// <summary>A group heading isn't something to print, so it can't be picked.</summary>
    [Fact]
    public void Picker_GroupHeading_CantBePicked()
    {
        var vm = Designer();
        Assert.True(vm.Picker[0].IsGroup);
        vm.SelectedPick = vm.Picker[0];
        Assert.Null(vm.SelectedPick);
        var value = vm.Picker[1];
        vm.SelectedPick = value;
        Assert.Same(value, vm.SelectedPick);
    }

    [AvaloniaFact]
    public void Lists_KeepTheirSelection_AfterUpDown()
    {
        _store.Save(new ReportDesign
        {
            Name = "A",
            Sections =
            [
                new ReportSection { Heading = "One", Items = [new() { Key = "field:caliber.oal" }, new() { Key = "field:caliber.casevol" }] },
                new ReportSection { Heading = "Two" },
            ],
        });
        var vm = Designer("A");
        var w = new ReportDesignerWindow { DataContext = vm };
        w.Show();
        var sections = w.FindControl<ListBox>("SectionList")!;
        var items = w.FindControl<ListBox>("ItemList")!;
        vm.SelectedSection = vm.Sections[1];
        vm.SectionUpCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("Two", vm.SelectedSection?.Heading);
        Assert.Same(vm.Sections[0], sections.SelectedItem);

        vm.SelectedSection = vm.Sections[1];
        vm.SelectedItem = vm.SelectedSection!.Items[1];
        vm.ItemUpCommand.Execute(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("field:caliber.casevol", vm.SelectedItem?.Key);
        Assert.Same(vm.SelectedSection.Items[0], items.SelectedItem);
        w.Close();
    }

    // In a narrow window the heading box was drawn over the Heading and Pairs per row labels.
    [AvaloniaTheory]
    [InlineData(640.0, 14.0)]
    [InlineData(640.0, 20.0)]
    [InlineData(1000.0, 14.0)]
    [InlineData(1000.0, 20.0)]
    public void SectionSettings_DoNotOverlap_InANarrowWindow(double width, double fontSize)
    {
        _store.Save(new ReportDesign { Name = "A", Sections = [new ReportSection { Heading = "Steps" }] });
        var vm = Designer("A");
        vm.SelectedSection = vm.Sections[0];
        var w = new ReportDesignerWindow { DataContext = vm, Width = width, FontSize = fontSize };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string[] names = ["HeadingLabel", "HeadingBox", "ColumnsLabel", "ColumnsBox", "LabelWidthLabel", "LabelWidthBox",
                          "ValueWidthLabel", "ValueWidthBox"];
        var boxes = names.Select(n =>
        {
            var c = w.FindControl<Control>(n)!;
            var at = c.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value;
            return (n, rect: new Avalonia.Rect(at, c.Bounds.Size));
        }).ToArray();
        var list = w.FindControl<ListBox>("SectionList")!;
        var listAt = list.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value;
        double left = listAt.X, right = listAt.X + list.Bounds.Width;
        foreach (var (n, r) in boxes)
        {
            Assert.True(r.Width > 0, $"{n} has no width");
            Assert.True(r.X >= left - 0.5 && r.Right <= right + 0.5, $"{n} {r} sticks out of the section pane {left}..{right}");
        }
        for (var i = 0; i < boxes.Length; i++)
            for (var j = i + 1; j < boxes.Length; j++)
                Assert.False(boxes[i].rect.Intersects(boxes[j].rect), $"{boxes[i].n} {boxes[i].rect} overlaps {boxes[j].n} {boxes[j].rect}");
        Assert.True(w.FindControl<TextBox>("HeadingBox")!.Bounds.Width >= 60, "heading box too narrow to type in");
        w.Close();
    }

    // Review: the same for the rest of the middle pane: the toolbars, the item Label/Decimals row and the Name row
    // ran under the value picker or over each other in a narrow window.
    [AvaloniaTheory]
    [InlineData(640.0, 14.0)]
    [InlineData(640.0, 20.0)]
    [InlineData(1000.0, 14.0)]
    [InlineData(1000.0, 20.0)]
    public void MiddlePane_ToolbarsAndRows_DoNotOverlap_InANarrowWindow(double width, double fontSize)
    {
        _store.Save(new ReportDesign
        {
            Name = "A",
            Sections = [new ReportSection { Heading = "Steps", Items = [new() { Key = "field:caliber.oal" }] }],
        });
        var vm = Designer("A");
        vm.SelectedSection = vm.Sections[0];
        vm.SelectedItem = vm.SelectedSection.Items[0];
        var w = new ReportDesignerWindow { DataContext = vm, Width = width, FontSize = fontSize };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var list = w.FindControl<ListBox>("SectionList")!;
        var listAt = list.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value;
        double left = listAt.X, right = listAt.X + list.Bounds.Width;
        string[][] groups =
        [
            ["AddSectionButton", "RemoveSectionButton", "SectionUpButton", "SectionDownButton"],
            ["ItemLabelLabel", "LabelBox", "DecimalsLabel", "DecimalsBox"],
            ["ItemUpButton", "ItemDownButton", "RemoveItemButton"],
            ["NameLabel", "NameBox", "RenameButton"],
        ];
        var all = new List<(string n, Avalonia.Rect rect)>();
        foreach (var group in groups)
            foreach (var n in group)
            {
                var c = w.FindControl<Control>(n)!;
                Assert.True(c.IsEffectivelyVisible, $"{n} not shown");
                var at = c.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value;
                var r = new Avalonia.Rect(at, c.Bounds.Size);
                Assert.True(r.Width > 0, $"{n} has no width");
                Assert.True(r.X >= left - 0.5 && r.Right <= right + 0.5, $"{n} {r} sticks out of the middle pane {left}..{right}");
                all.Add((n, r));
            }
        for (var i = 0; i < all.Count; i++)
            for (var j = i + 1; j < all.Count; j++)
                Assert.False(all[i].rect.Intersects(all[j].rect), $"{all[i].n} {all[i].rect} overlaps {all[j].n} {all[j].rect}");
        Assert.True(w.FindControl<TextBox>("LabelBox")!.Bounds.Width >= 60, "label box too narrow to type in");
        Assert.True(w.FindControl<TextBox>("NameBox")!.Bounds.Width >= 60, "name box too narrow to type in");
        w.Close();
    }

    [AvaloniaFact]
    public async Task Dialogs_OpenDesigner_SwitchesToTheAskedDesign()
    {
        _store.Create("A");
        _store.Create("B");
        var main = new Window();
        main.Show();
        var dialogs = new Dialogs(() => main);
        int made = 0;
        var vm = Designer("A");
        dialogs.ShowReportDesigner(() => { made++; return vm; }, "A");
        dialogs.ShowReportDesigner(() => { made++; return Designer(); }, "B");
        await Task.Yield();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, made);
        Assert.Equal("B", vm.Current);
        main.Close();
    }

    ReportDesignerViewModel DirtyDesigner()
    {
        _store.Create("A");
        var vm = Designer("A");
        vm.AddSectionCommand.Execute(null);
        Assert.True(vm.IsDirty);
        return vm;
    }

    static void Pump()
    {
        for (var i = 0; i < 20; i++) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Quit / the main window's close ask an open designer with unsaved edits (its own owner's only):
    /// Cancel stops, Don't save goes on.</summary>
    [AvaloniaFact]
    public async Task Dialogs_ConfirmToolWindows_AsksADirtyDesigner_CancelStops()
    {
        var main = new Window { DataContext = new object() };
        main.Show();
        var dialogs = new Dialogs(() => main);
        dialogs.ShowReportDesigner(DirtyDesigner, null);
        Pump();
        Assert.False(await dialogs.ConfirmToolWindowsAsync(main.DataContext));   // Cancel (the default)
        Assert.Single(_dialogs.Asked);
        Assert.True(await dialogs.ConfirmToolWindowsAsync(new object()));   // another window's: not asked
        Assert.Single(_dialogs.Asked);
        _dialogs.PageSaves.Enqueue(SaveChoice.Discard);
        Assert.True(await dialogs.ConfirmToolWindowsAsync(main.DataContext));
        Assert.Equal(2, _dialogs.Asked.Count);
        main.Close();
        Pump();
    }

    /// <summary>The designer's owner closing (or the app quitting) closes it without asking: the main window asked.</summary>
    [AvaloniaFact]
    public void Designer_OwnerClosing_ClosesIt_WithoutAsking()
    {
        var owner = new Window();
        owner.Show();
        var w = new ReportDesignerWindow { DataContext = DirtyDesigner() };
        w.Show(owner);
        Pump();
        owner.Close();
        Pump();
        Assert.False(owner.IsVisible);
        Assert.False(w.IsVisible);
        Assert.Empty(_dialogs.Asked);
    }

    [SampleFact]
    public async Task Show_HandsTheDesignOn()
    {
        _store.Create("A");
        var vm = new ReportDesignerViewModel(_store, _dialogs, () => GrtLoadFile.Open(Samples.First), "A");
        string? shown = null;
        vm.ShowReport = n => shown = n;
        await vm.ShowCommand.ExecuteAsync(null);
        Assert.Equal("A", shown);
    }

    [AvaloniaFact]
    public void Window_Opens()
    {
        _store.Create("A");
        var w = new ReportDesignerWindow { DataContext = Designer("A") };
        w.Show();
        w.Close();
    }

    [SampleAvaloniaFact]
    public void MainWindow_DesignerShowsTheReport()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, noDb, TestUserDb.Unused(), _dialogs, a => Avalonia.Threading.Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Designs = _store };
        w.Show();
        ws.Open(Samples.First);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (vm.Selected == null && DateTime.UtcNow < deadline) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _store.Create("A");

        w.OpenReportDesigner(null);
        var designer = Assert.Single(_dialogs.ReportDesigners);
        Assert.Equal(Strings.Get("Rd_SecFile"), designer.Sections[0].Heading);
        Assert.Equal(ReportDesigns.BuiltInName, designer.Current);
        designer.ShowReport!("A");
        var report = Assert.IsType<ReportViewModel>(w.Report!.DataContext);
        Assert.Equal("A", report.CurrentDesign);

        report.DesignerCommand.Execute(null);
        Assert.Equal("A", _dialogs.ReportDesigners[1].Current);
        _store.Create("B");
        _dialogs.ReportDesigners[1].Changed!();
        Assert.Contains("B", report.DesignNames);
        w.Report.Close();
        w.Close();
    }

    [SampleAvaloniaFact]
    public void ReportWindow_ShowsADesign()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        _store.Save(new ReportDesign { Name = "Mine", Sections = [new ReportSection { Heading = "My heading", Items = [new() { Key = "field:caliber.oal" }] }] });
        var doc = new DocumentViewModel(ws, GrtLoadFile.Open(Samples.First), noDb, TestUserDb.Unused(), _dialogs, a => a());
        var pages = new ReportPages(Path.Combine(AppContext.BaseDirectory, "doku"), "en", Path.Combine(_folder, "pages"));
        var r = new ReportViewModel(doc, pages, _store);
        Assert.Equal([.. ReportDesigns.BuiltInNames, "Mine"], r.DesignNames);
        Assert.False(r.IsDesignPage);

        r.SelectedDesign = "Mine";
        Assert.True(r.IsDesignPage);
        Assert.Equal("Mine", r.CurrentDesign);
        Assert.False(r.CanRestore);
        Assert.Equal("My heading", string.Concat(Assert.IsType<DokuHeading>(r.Blocks[0]).Inlines.OfType<DokuText>().Select(t => t.Text)).Trim());
        Assert.IsType<DokuTable>(r.Blocks[1]);

        string? opened = "none";
        r.OpenDesigner = n => opened = n;
        r.EditPageCommand.Execute(null);
        Assert.Equal("Mine", opened);

        // renamed or deleted in the designer: the report follows
        r.DesignMoved("Mine", "Ours");
        Assert.Equal("Ours", r.CurrentDesign);
        Assert.Equal(ReportDesigns.PageId("Ours"), r.CurrentId);
        r.DesignMoved("Other", null);
        Assert.Equal("Ours", r.CurrentDesign);
        r.DesignMoved("ours", null);
        Assert.False(r.IsDesignPage);
        r.ShowDesign("Mine");

        r.BackCommand.Execute(null);
        Assert.False(r.IsDesignPage);
        Assert.Null(r.SelectedDesign);

        _store.Delete("Mine");
        r.ShowDesign("Mine");
        r.RefreshDesigns();
        Assert.Equal([.. ReportDesigns.BuiltInNames], r.DesignNames);
        Assert.Contains("design:Mine", string.Concat(r.Blocks.OfType<DokuParagraph>().SelectMany(p => p.Inlines).OfType<DokuText>().Select(t => t.Text)));
    }

    // Text the design can't use is flagged instead of silently meaning automatic / the old decimals
    [AvaloniaFact]
    public async Task BadWidthOrDecimals_IsFlagged()
    {
        var vm = Designer();
        await vm.NewCommand.ExecuteAsync(null);
        var sec = vm.SelectedSection!;
        Assert.False(sec.LabelWidthInvalid);
        var raised = new List<string?>();
        sec.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        sec.LabelWidth = "12.5";
        Assert.True(sec.LabelWidthInvalid);
        Assert.Contains(nameof(sec.LabelWidthInvalid), raised);
        sec.LabelWidth = " 25 ";
        Assert.False(sec.LabelWidthInvalid);
        sec.ValueWidth = "0";
        Assert.True(sec.ValueWidthInvalid);
        sec.ValueWidth = "";
        Assert.False(sec.ValueWidthInvalid);
        vm.Search = "pressure";
        vm.Add(vm.Picker.First(r => r.Def?.Key == "result:MaxPressure"));
        var item = Assert.Single(sec.Items);
        Assert.True(item.HasDecimals);
        item.Decimals = "x";
        Assert.True(item.DecimalsInvalid);
        item.Decimals = "3";
        Assert.False(item.DecimalsInvalid);
        Assert.Equal(3, item.ToItem().Decimals);
        item.Decimals = "";
        Assert.False(item.DecimalsInvalid);
    }
    /// <summary>With designs the report toolbar is wider than a narrow window; it wraps, so Design and
    /// Report Designer stay on screen.</summary>
    [SampleAvaloniaFact]
    public void ReportToolbar_Wraps_InANarrowWindow()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        _store.Save(new ReportDesign { Name = "Mine", Sections = [] });
        var doc = new DocumentViewModel(ws, GrtLoadFile.Open(Samples.First), noDb, TestUserDb.Unused(), _dialogs, a => a());
        var pages = new ReportPages(Path.Combine(AppContext.BaseDirectory, "doku"), "en", Path.Combine(_folder, "pages"));
        var w = new ReportWindow { DataContext = new ReportViewModel(doc, pages, _store), Width = 480, Height = 600 };
        w.Show();
        w.UpdateLayout();
        var bar = w.FindControl<WrapPanel>("Toolbar")!;
        var designer = w.FindControl<Button>("DesignerButton")!;
        Assert.True(designer.IsVisible);
        foreach (var c in bar.Children.Where(c => c.IsVisible))
            Assert.True(c.Bounds.Right <= bar.Bounds.Width + 0.5, $"{c.GetType().Name} ends at {c.Bounds.Right:0} of {bar.Bounds.Width:0} px");
        Assert.True(bar.Bounds.Height > designer.Bounds.Height * 1.5, "the toolbar did not wrap");
        w.Close();
    }
}
