// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Several lines of a database window selected with Ctrl+click or Shift+Up/Down, then
/// Copy, Delete, Move or Copy to Gordon's side for all of them at once.</summary>
public sealed class Issue278Tests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtapp-278-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Gordon's side as plain files in the user folder: four Hodgdon and Alliant powders, two bullets, a caliber.</summary>
    ReloadingDb Db()
    {
        var plain = ReloadingDb.PlainFolder(_user.Dir);
        using (var db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_dir,
            "INSERT INTO caliber(id,cipname,mode) VALUES(1,'.308 Win','');" +
            "INSERT INTO projectile(id,mname,pname,mode,caliber) VALUES(3,'Sierra','MK 168','',.308),(5,'Sierra','MK 140','',.264);" +
            "INSERT INTO propellant(id,mname,pname,mode) VALUES(1,'Alliant','RL15',''),(2,'Alliant','RL16','')," +
            "(4,'Hodgdon','H4350',''),(8,'Hodgdon','H4831','');")))
            db.SavePlainFiles(plain);
        return ReloadingDb.Open(plain);
    }

    void Own(string table, string maker, params string[] names)
    {
        foreach (var name in names)
            _user.Db.Add(table, DbEntry.Blank(table).With(table == "caliber" ? "standard" : "mname", maker).With(DbEntry.NameColumn(table), name));
    }

    DbPickerViewModel Window(ReloadingDb db, bool editing = true, string table = "propellant", bool standalone = true) =>
        DbPickerViewModel.Create(db, _user.Db, table, _dialogs, () => UnitSet.Metric, standalone,
            new DbEditMode { Check = _ => true, On = editing });

    static void Pick(DbPickerViewModel vm, Func<PickerRow, bool> rows)
    {
        var picked = vm.Rows.Where(rows).ToList();
        vm.SelectedRow = picked[0];
        vm.SelectedRows = picked;
    }

    static Func<PickerRow, bool> Named(params string[] names) => r => r.Item is { } i && names.Contains(i.Name);

    string[] OwnNames(string table = "propellant") =>
        [.. _user.Db.Entries(table).Select(e => e.Get(DbEntry.NameColumn(table))).Order(StringComparer.Ordinal)];

    static string[] GordonsNames(ReloadingDb db) => [.. db.SearchPropellants("").Select(i => i.Name).Order(StringComparer.Ordinal)];

    static DbWindow Show(DbPickerViewModel vm)
    {
        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    static void Click(DbWindow w, PickerRow row, RawInputModifiers keys = RawInputModifiers.None)
    {
        var list = w.FindControl<ListBox>("List")!;
        var item = list.ContainerFromItem(row)!;
        var p = item.TranslatePoint(new Point(60, item.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left, keys);
        w.MouseUp(p, MouseButton.Left, keys);
        Dispatcher.UIThread.RunJobs();
    }

    static void Press(DbWindow w, PhysicalKey key, RawInputModifiers keys = RawInputModifiers.None)
    {
        w.KeyPressQwerty(key, keys);
        w.KeyReleaseQwerty(key, keys);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Ctrl, or Cmd where the platform's command key is that.</summary>
    static RawInputModifiers Command(DbWindow w) =>
        Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control;

    static string[] Highlighted(DbPickerViewModel vm) => [.. vm.SelectedRows.Select(r => r.Item?.Name ?? r.Maker).Order(StringComparer.Ordinal)];

    [AvaloniaFact]
    public async Task CtrlClick_SelectsSeveralLines_AndMoveTakesThemAll()
    {
        using var db = Db();
        Own("propellant", "Mine", "A", "B", "C");
        var vm = Window(db);
        vm.Toggle(vm.Rows.First(r => r.Maker == "Mine"));
        var w = Show(vm);
        PickerRow Row(string name) => vm.Rows.First(Named(name));

        Click(w, Row("A"));
        Click(w, Row("C"), Command(w));
        Assert.Equal(["A", "C"], Highlighted(vm));
        Click(w, Row("B"), Command(w));
        Assert.Equal(["A", "B", "C"], Highlighted(vm));
        Click(w, Row("B"), Command(w));   // again: off
        Assert.Equal(["A", "C"], Highlighted(vm));
        Assert.True(vm.MoveToGordonsCommand.CanExecute(null));

        await vm.MoveToGordonsCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Errors);
        Assert.Equal(["B"], OwnNames());
        Assert.Equal(["A", "C", "H4350", "H4831", "RL15", "RL16"], GordonsNames(db));

        _dialogs.Confirms.Enqueue(true);
        await vm.UndoGordonsCommand.ExecuteAsync(null);   // one step takes the whole move back
        Assert.Contains("Move to Gordon's side: A, … (2)", Assert.Single(_dialogs.Asked));
        Assert.Equal(["A", "B", "C"], OwnNames());
        Assert.Equal(["H4350", "H4831", "RL15", "RL16"], GordonsNames(db));
        w.Close();
    }

    [AvaloniaFact]
    public void ShiftArrows_SelectAdjacentLines_BothWays_AndAPlainArrowStartsAgain()
    {
        using var db = Db();
        Own("propellant", "Mine", "A", "B", "C", "D");
        var vm = Window(db, editing: false);   // every user, not only with Edit database on
        vm.Toggle(vm.Rows.First(r => r.Maker == "Mine"));
        var w = Show(vm);

        Click(w, vm.Rows.First(Named("B")));
        Press(w, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Assert.Equal(["B", "C"], Highlighted(vm));
        Press(w, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Assert.Equal(["B", "C", "D"], Highlighted(vm));
        Press(w, PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        Press(w, PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        Assert.Equal(["B"], Highlighted(vm));
        Press(w, PhysicalKey.ArrowUp, RawInputModifiers.Shift);   // above where it started
        Assert.Equal(["A", "B"], Highlighted(vm));
        Assert.True(vm.IsMulti);
        Press(w, PhysicalKey.ArrowDown);
        Assert.Single(vm.SelectedRows);
        Assert.False(vm.IsMulti);
        w.Close();
    }

    [AvaloniaFact]
    public void CtrlClickOnAMaker_SelectsIt_WithoutOpeningIt()
    {
        using var db = Db();
        var vm = Window(db);
        var w = Show(vm);
        Click(w, vm.Rows.First(r => r.Maker == "Alliant"), Command(w));
        Click(w, vm.Rows.First(r => r.Maker == "Hodgdon"), Command(w));
        Assert.Equal(["Alliant", "Hodgdon"], Highlighted(vm));
        Assert.All(vm.Rows, r => Assert.False(r.IsExpanded));
        Click(w, vm.Rows.First(r => r.Maker == "Alliant"));   // a plain click opens, as before
        Assert.Contains(vm.Rows, r => r.Item?.Name == "RL15");
        w.Close();
    }

    [Fact]
    public async Task CopyToGordons_Delete_AndDeleteFromGordons_TakeOnlyTheirOwnSide()
    {
        using var db = Db();
        Own("propellant", "Hodgdon", "A", "B", "C");
        var vm = Window(db);
        vm.Toggle(vm.Rows.First(r => r.Maker == "Hodgdon"));

        Pick(vm, Named("A", "B", "H4350"));
        await vm.CopyToGordonsCommand.ExecuteAsync(null);
        Assert.Equal(["A", "B", "C"], OwnNames());
        Assert.Equal(["A", "B", "H4350", "H4831", "RL15", "RL16"], GordonsNames(db));

        Pick(vm, r => r.Item is { User: not null, Name: "A" or "B" } or { User: null, Name: "H4831" });
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        var asked = Assert.Single(_dialogs.Asked);
        Assert.StartsWith("Delete 2 of your own entries?", asked);
        Assert.EndsWith("\n\nA\nB", asked);
        Assert.Equal(["C"], OwnNames());
        Assert.Equal(6, GordonsNames(db).Length);

        _dialogs.Asked.Clear();
        Pick(vm, Named("A", "B", "C", "H4831"));
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);
        Assert.StartsWith("Delete 3 entries from Gordon's side?", Assert.Single(_dialogs.Asked));
        Assert.Equal(["C"], OwnNames());
        Assert.Equal(["H4350", "RL15", "RL16"], GordonsNames(db));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Copy_AddsACopyOfEach_FromBothSides()
    {
        using var db = Db();
        Own("propellant", "Hodgdon", "A");
        var vm = Window(db, editing: false);
        vm.Toggle(vm.Rows.First(r => r.Maker == "Hodgdon"));
        Pick(vm, Named("A", "H4350"));
        await vm.CopyCommand.ExecuteAsync(null);
        Assert.Equal(["A", "A Copy1", "H4350 Copy1"], OwnNames());
        Assert.Equal(1, vm.Tab);
        Assert.False(vm.IsMulti);
    }

    /// <summary>Shift+Down across an open maker's line takes the highlighted entries, not the whole maker; a closed maker
    /// or caliber stands for its listed entries.</summary>
    [Fact]
    public async Task AGroupLine_CountsWhenClosed_NotWhenOpen()
    {
        using var db = Db();
        Own("projectile", "Sierra", "X", "Y");
        Own("projectile", "Mine", "Z");
        var vm = Window(db, table: "projectile");
        vm.Toggle(vm.Rows.First(r => r.Maker == "Sierra"));
        vm.Toggle(vm.Rows.First(r => r is { Maker: "Sierra", Level: 1, Group: "?" }));

        // the open maker and its open "?" group, with X only: Y is not highlighted
        Pick(vm, r => r.Maker == "Sierra" && (r.IsExpanded || r.Item?.Name == "X"));
        Assert.Equal(3, vm.SelectedRows.Count);
        await vm.MoveToGordonsCommand.ExecuteAsync(null);
        Assert.Equal(["Y", "Z"], OwnNames("projectile"));

        // closed: the maker "Mine" and one caliber of Sierra
        Pick(vm, r => r is { Maker: "Mine", IsMaker: true } or { Maker: "Sierra", Group: "0.264", IsMaker: true });
        Assert.True(vm.DeleteCommand.CanExecute(null));
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteGordonsCommand.ExecuteAsync(null);
        Assert.Contains("MK 140", Assert.Single(_dialogs.Asked));
        Assert.Empty(db.SearchProjectiles("MK 140"));
        Assert.Single(db.SearchProjectiles("MK 168"));
        Assert.Empty(_dialogs.Errors);
    }

    [AvaloniaFact]
    public void WhatNeedsOneEntry_IsOff_WhileSeveralAreSelected()
    {
        using var db = Db();
        Own("propellant", "Hodgdon", "A", "B");
        var vm = Window(db, standalone: false);
        vm.Toggle(vm.Rows.First(r => r.Maker == "Hodgdon"));
        Pick(vm, Named("A", "B"));
        Assert.False(vm.EditCommand.CanExecute(null));
        Assert.False(vm.CanChoose);
        Pick(vm, Named("H4350", "H4831"));
        Assert.False(vm.EditGordonsCommand.CanExecute(null));
        Assert.False(vm.MoveToGordonsCommand.CanExecute(null));   // nothing of the user's own
        Pick(vm, Named("A"));
        Assert.True(vm.EditCommand.CanExecute(null));
        Assert.True(vm.CanChoose);

        Own("caliber", "CIP", "My Wildcat");
        var calibers = Window(db, table: "caliber");
        Pick(calibers, _ => true);
        Assert.False(calibers.CanDesign);
        Assert.True(calibers.MoveToGordonsCommand.CanExecute(null));
        Pick(calibers, Named("My Wildcat"));
        Assert.True(calibers.CanDesign);
    }

    [Fact]
    public async Task ExportSelected_WritesThemAll()
    {
        using var db = Db();
        Own("propellant", "Hodgdon", "A", "B");
        var vm = Window(db);
        vm.Toggle(vm.Rows.First(r => r.Maker == "Hodgdon"));
        Pick(vm, Named("A", "H4350"));
        var path = Path.Combine(_dir, "some.propellant");
        _dialogs.UserFileSaves.Enqueue(path);
        await vm.ExportSelectedCommand.ExecuteAsync(null);
        Assert.Equal(["A", "H4350"], UserDbFile.Read(path).Select(r => r.Entry.Get("pname")).Order(StringComparer.Ordinal));
        Assert.Equal("propellant", Assert.Single(_dialogs.UserFileNames));
    }
}
