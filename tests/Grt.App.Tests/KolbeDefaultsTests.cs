// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Kolbe powders list's "Kolbe defaults" box, the defaults locked unless Extras ▸
/// Edit database… is on, where each base comes from, and the file a tester checks: Export defaults… and Import….</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class KolbeDefaultsTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static readonly PowderName H4350 = new("Hodgdon", "H4350");
    // without a starting Ba: a fitted powder keeps its fit's base while it has one
    static readonly PowderName Hp38 = new("Hodgdon", "HP-38");
    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly PowderName Unknown = new("Norma", "Unknown 1");
    static readonly PowderName Mine = new("Nobody", "Powder X");
    static readonly PowderName MyCopy = new("Hodgdon", "HP-38 (calibrated 2026-12-01)");
    static readonly IReadOnlyList<(PowderName, double)> Db = [(H4350, 3700), (Hp38, 3800), (N170, 3800), (Unknown, 4200)];
    static readonly IReadOnlyList<(PowderName, double)> All = [.. Db, (Mine, 3900), (MyCopy, 3000)];

    Bnp1PowderStore Store()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, "bnp1-powders.json"));
        store.BaseTable = Bnp1BaseTable.Load(TableFile);   // never the user's real folder
        return store;
    }

    string TableFile => Path.Combine(_dir, Bnp1BaseTable.FileName);

    static Bnp1PowdersViewModel List(Bnp1PowderStore store, FakeDialogs? dialogs = null, DbEditMode? edit = null) =>
        new(() => All, store, dialogs ?? new FakeDialogs()) { DbPowders = () => Db, Edit = edit };

    static Bnp1PowderRowViewModel Row(Bnp1PowdersViewModel vm, PowderName p) => vm.AllRows.Single(r => r.Row.Powder.Equals(p) && !r.IsOwn);

    [Fact]
    public void KolbeDefaults_ShowsOnlyShippedRows_AndExcludesOnlyMine()
    {
        var store = Store();
        store.Set(N170, new Bnp1Entry(Bnp1Base.Single, 0.4, "user", null, DateTime.UtcNow));
        var vm = List(store);
        Assert.Equal(7, vm.Rows.Count);   // N170 twice: its default and your line
        vm.KolbeDefaults = true;
        Assert.Equal(["H4350", "HP-38", "N170", "Unknown 1"], vm.Rows.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(vm.Rows, r => r.IsOwn);
        vm.OnlyMine = true;
        Assert.False(vm.KolbeDefaults);
        Assert.Equal(["N170"], vm.Rows.Select(r => r.Name));
        vm.KolbeDefaults = true;
        Assert.False(vm.OnlyMine);
        Assert.DoesNotContain(vm.Rows, r => r.IsOwn);
        vm.KolbeDefaults = false;
        Assert.Equal(7, vm.Rows.Count);
    }

    [Fact]
    public void BaseFrom_SaysWhereEachBaseComesFrom()
    {
        var vm = List(Store());
        Assert.Equal("Charlie", Row(vm, Hp38).BaseFromText);
        Assert.Equal("Charlie", Row(vm, H4350).BaseFromText);   // A tester checked every row of the table
        Assert.Equal("Charlie", Row(vm, N170).BaseFromText);
        Assert.Equal("Unverified", Row(vm, Unknown).BaseFromText);
        Assert.Equal("As HP-38", Row(vm, MyCopy).BaseFromText);
        Assert.Equal(1, Row(vm, MyCopy).BaseIndex);   // its parent's double, though its Qex says single
        Assert.Equal("Guessed (Qex)", Row(vm, Mine).BaseFromText);
        Assert.Equal(1, Row(vm, Hp38).BaseIndex);
        Assert.Equal(0, Row(vm, H4350).BaseIndex);
    }

    [Fact]
    public void Defaults_AreLocked_WithoutEditDatabase_AndEditableWithIt()
    {
        var store = Store();
        var edit = new DbEditMode();
        var vm = List(store, edit: edit);
        var h = Row(vm, H4350);
        Assert.True(h.IsLocked);
        Assert.False(h.CanEditBa);
        Assert.False(h.CanEditBase);
        Assert.Equal("Kolbe default: turn on Extras ▸ Edit database… to change it", h.BaseTip);
        Assert.Equal(h.BaseTip, h.BaBoxTip);
        h.BaText = "0.6";
        Assert.Null(store.Saved("hodgdon|h4350"));   // nothing saved
        Assert.NotEqual("0.6", Row(vm, H4350).BaText);
        Row(vm, Hp38).BaseIndex = 0;
        Assert.False(File.Exists(TableFile));
        Assert.True(vm.ImportCommand.CanExecute(null));   // Import is for every user
        // not shipped: still yours to change (a copy, your own propellant)
        Assert.False(Row(vm, Mine).IsLocked);
        Assert.True(Row(vm, Mine).CanEditBa);

        edit.On = true;   // Extras ▸ Edit database… with the password
        Assert.False(Row(vm, H4350).IsLocked);
        Assert.True(Row(vm, H4350).CanEditBase);
        Assert.True(vm.ImportCommand.CanExecute(null));
        Row(vm, Hp38).BaseIndex = 0;   // the base table, in the user's copy
        Assert.Equal(Bnp1Base.Single, Bnp1BaseTable.Load(TableFile).Find(Hp38)!.Base);
        Assert.Equal(Bnp1BaseTable.EditedSource, Bnp1BaseTable.Load(TableFile).Find(Hp38)!.Source);
        Assert.Equal(0, Row(vm, Hp38).BaseIndex);
        Assert.Equal(Bnp1BaseTable.EditedSource, Row(vm, Hp38).BaseFromText);
        Assert.Equal(Bnp1Base.Single, store.BaseFor(MyCopy, 3000).Base);   // the copy follows its parent
        Row(vm, H4350).BaText = "0.6";   // a Ba with Edit database on: the default itself
        Assert.Null(store.Saved("hodgdon|h4350"));
        Assert.True(store.IsDefaultEdited(H4350));
        Assert.Equal(Bnp1Book.FromBookBa(0.6), store.Default(H4350)!.Ba, 10);
        Assert.Equal(Bnp1Book.FromBookBa(0.6), store.Get(H4350)!.Ba, 10);

        edit.On = false;
        Assert.True(Row(vm, H4350).IsLocked);   // still a default
        edit.On = true;
        var dialogs = new FakeDialogs();
        dialogs.Confirms.Enqueue(true);
        var vm2 = List(store, dialogs, edit);
        vm2.Selected = [Row(vm2, H4350)];
        vm2.BackToStartingCommand.Execute(null);   // the value GMP came with
        Assert.False(store.IsDefaultEdited(H4350));
        Assert.Equal(Bnp1Book.Get(H4350)!.Ba, store.Get(H4350)!.Ba);
        vm.Detach();
        vm2.Detach();
    }

    [Fact]
    public void Export_WritesTheDatabasesPowders_ForExcel()
    {
        var dialogs = new FakeDialogs();
        var path = Path.Combine(_dir, "out.csv");
        dialogs.ExportSaves.Enqueue(path);
        var vm = List(Store(), dialogs);
        vm.ExportCommand.Execute(null);
        Assert.Equal("csv", dialogs.ExportNames.Single().Item2);
        Assert.StartsWith("Kolbe powder bases ", dialogs.ExportNames.Single().Item1);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var lines = File.ReadAllText(path).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(string.Join(',', Bnp1BaseCheck.Header.Select(CsvText.Quote)), lines[0]);
        Assert.Equal(["Hodgdon,H4350", "Hodgdon,HP-38", "Norma,Unknown 1", "Vihtavuori,N170"],
            lines.Skip(1).Select(l => string.Join(',', l.Split(',').Take(2))));   // the database's only, sorted
    }

    [Fact]
    public void Import_PreviewsEveryChange_ThenAppliesOnlyThose()
    {
        var store = Store();
        var dialogs = new FakeDialogs();
        var edit = new DbEditMode { On = true };
        var path = Path.Combine(_dir, "checked.csv");
        dialogs.ExportSaves.Enqueue(path);
        var vm = List(store, dialogs, edit);
        vm.ExportCommand.Execute(null);

        // the round trip changes nothing
        dialogs.ImportFiles.Enqueue([path]);
        vm.ImportCommand.Execute(null);
        Assert.Equal("The file changes nothing.", Assert.Single(dialogs.Infos));
        Assert.Empty(dialogs.Asked);

        // A tester marks Norma Unknown 1 single in his column
        var lines = File.ReadAllText(path).TrimStart('﻿').Split("\r\n").ToList();
        int i = lines.FindIndex(l => l.StartsWith("Norma,Unknown 1,", StringComparison.Ordinal));
        lines[i] = lines[i][..^1] + "Single,";
        File.WriteAllText(path, string.Join("\r\n", lines), Bnp1BaseCheck.Encoding);
        dialogs.ImportFiles.Enqueue([path]);
        dialogs.Confirms.Enqueue(false);   // Cancel: nothing changes
        vm.ImportCommand.Execute(null);
        var asked = Assert.Single(dialogs.Asked);
        Assert.Contains("Apply these 1 changes?", asked);
        Assert.Contains($"Norma Unknown 1: {Strings.Get("Label_Bnp1Double")} → {Strings.Get("Label_Bnp1Single")}", asked);
        Assert.False(File.Exists(TableFile));

        dialogs.ImportFiles.Enqueue([path]);
        dialogs.Confirms.Enqueue(true);
        vm.ImportCommand.Execute(null);
        var table = Bnp1BaseTable.Load(TableFile);
        Assert.Equal(new Bnp1BaseRow(Unknown, Bnp1Base.Single, Bnp1BaseTable.CharlieSource, ""), table.Find(Unknown));
        Assert.Equal(Bnp1BaseTable.Shipped().Rows.Count + 1, table.Rows.Count);   // that row only
        Assert.Equal(0, Row(vm, Unknown).BaseIndex);
        Assert.Equal("Charlie", Row(vm, Unknown).BaseFromText);
        Assert.Empty(store.OwnEntries());   // no Ba changed

        // a file that is neither of the two
        File.WriteAllText(path, "a,b\n1,2");
        dialogs.ImportFiles.Enqueue([path]);
        vm.ImportCommand.Execute(null);
        Assert.Contains("is not a Kolbe powders file", Assert.Single(dialogs.Errors));
    }

    [AvaloniaFact]
    public void MainWindow_GivesTheListEditDatabase_AndTheWindowLocksBoxes()
    {
        using var noDb = ReloadingDb.Open(Path.Combine(_dir, "no-such.db"));
        var dialogs = new FakeDialogs();
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var main = new MainWindowViewModel(ws, noDb, TestUserDb.Unused(), dialogs, a => a()) { Bnp1Store = Store() };
        main.OpenBnp1PowdersCommand.Execute(null);
        var opened = Assert.Single(dialogs.Bnp1Powders);
        Assert.Same(main.DbEdit, opened.Edit);
        opened.Detach();

        var vm = List(Store(), edit: new DbEditMode());
        var w = new Bnp1PowdersWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal("Kolbe defaults", w.FindControl<CheckBox>("KolbeDefaultsBox")!.Content);
            Assert.True(w.FindControl<Button>("ImportButton")!.IsEffectivelyEnabled);   // For every user
            Assert.True(w.FindControl<Button>("ExportButton")!.IsEffectivelyEnabled);
            var list = w.FindControl<ListBox>("List")!;
            list.ScrollIntoView(Row(vm, H4350));
            Dispatcher.UIThread.RunJobs();
            var item = (Control)list.ContainerFromItem(Row(vm, H4350))!;
            var boxes = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(item).OfType<Control>().ToList();
            var baseBox = boxes.OfType<ComboBox>().Single(b => b.Name == "BaseBox");
            Assert.False(baseBox.IsHitTestVisible);   // read-only, not greyed
            Assert.Equal(Strings.Get("Bnp1List_Locked"), ToolTip.GetTip(baseBox));
            Assert.True(boxes.OfType<TextBox>().Single(b => b.Name == "BaBox").IsReadOnly);
            Assert.Equal(0, baseBox.SelectedIndex);
            vm.Edit!.On = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(baseBox.IsHitTestVisible);
            Assert.True(w.FindControl<Button>("ImportButton")!.IsEffectivelyEnabled);
        }
        finally { w.Close(); vm.Detach(); }
    }
}
