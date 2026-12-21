// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Kolbe powders list marks the user's own propellants (calibrated and fitted
/// copies) and can delete them, edits a Kolbe default's note with Edit database on, imports a checked file for every user
/// (after saying it overwrites), and shows locked rows read-only instead of faded.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class UserPropellantListTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _user.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static readonly PowderName H4350 = new("Hodgdon", "H4350");
    static readonly PowderName H110 = new("Hodgdon", "H110");
    static readonly PowderName Unknown = new("Norma", "Unknown 1");
    static readonly PowderName Calibrated = new("Hodgdon", "H4350 (calibrated 2026-12-01)");
    static readonly PowderName Sierra = new("Hodgdon", "H4831SC (Sierra 180)");
    static readonly IReadOnlyList<(PowderName, double)> Db = [(H4350, 3700), (H110, 3800), (Unknown, 4200)];

    Bnp1PowderStore Store()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, "bnp1-powders.json"));
        store.BaseTable = Bnp1BaseTable.Load(TableFile);   // never the user's real folder
        return store;
    }

    string TableFile => Path.Combine(_dir, Bnp1BaseTable.FileName);

    void AddPropellant(PowderName p) =>
        _user.Db.Add("propellant", UserEntry.FromValues([("mname", p.Maker), ("pname", p.Name), ("Qex", "3700")]));

    /// <summary>The list as the main window opens it: the database's powders and the user's propellants, read each time.</summary>
    Bnp1PowdersViewModel List(Bnp1PowderStore store, FakeDialogs? dialogs = null, DbEditMode? edit = null) =>
        new(() => [.. Db, .. Bnp1PowderList.UserPropellants(_user.Db).Where(p => !Db.Any(d => d.Item1.Equals(p))).Select(p => (p, 3700.0))],
            store, dialogs ?? new FakeDialogs())
        { DbPowders = () => Db, Edit = edit, User = _user.Db };

    /// <summary>The powder's own row; a User line's only where it is all there is.</summary>
    static Bnp1PowderRowViewModel Row(Bnp1PowdersViewModel vm, PowderName p) => vm.AllRows.Where(r => r.Row.Powder.Equals(p)).OrderBy(r => r.IsOwn).First();

    [Fact]
    public void YourPropellants_AreMarked_AndShownByOnlyMine()
    {
        AddPropellant(Calibrated);
        AddPropellant(Sierra);
        AddPropellant(H4350);   // a user copy under a database name is still the database's powder
        var vm = List(Store());
        var cal = Row(vm, Calibrated);
        Assert.True(cal.IsUserPropellant);
        Assert.False(cal.IsOwn);
        Assert.Equal("Your propellant", cal.SourceText);
        Assert.Equal(Strings.Get("Bnp1List_SeededTip"), cal.SourceTip);   // still seeded per load
        Assert.Equal("", cal.BaText);
        Assert.False(Row(vm, H4350).IsUserPropellant);
        Assert.Equal("Seeded per load", Row(vm, Unknown).SourceText);   // a database powder without a starting value

        vm.OnlyMine = true;
        Assert.Equal([Calibrated.Name, Sierra.Name], vm.Rows.Select(r => r.Name).Order(StringComparer.Ordinal));
        vm.KolbeDefaults = true;
        Assert.DoesNotContain(vm.Rows, r => r.IsUserPropellant);
        vm.Detach();
    }

    [Fact]
    public void DeletePropellant_RemovesYourEntryAndKolbeBa_NeverADatabasePowder()
    {
        AddPropellant(Calibrated);
        AddPropellant(Sierra);
        var store = Store();
        store.Set(Calibrated, new Bnp1Entry(Bnp1Base.Single, 0.5, "fitted", null, DateTime.UtcNow));
        store.Set(H4350, new Bnp1Entry(Bnp1Base.Single, 0.6, "user", null, DateTime.UtcNow));
        var dialogs = new FakeDialogs();
        var vm = List(store, dialogs);

        vm.Selected = [Row(vm, H4350)];
        Assert.False(vm.DeletePropellantCommand.CanExecute(null));   // a database powder: never deleted
        vm.Selected = [Row(vm, H4350), Row(vm, Calibrated)];
        Assert.True(vm.DeletePropellantCommand.CanExecute(null));

        vm.DeletePropellantCommand.Execute(null);   // Cancel: nothing goes
        var asked = Assert.Single(dialogs.Asked);
        Assert.Contains(Strings.Format("Bnp1List_DeleteAsk", 1), asked);
        Assert.Contains(Calibrated.ToString(), asked);
        Assert.DoesNotContain("\n" + H4350 + "\n", asked + "\n");
        Assert.Equal(2, _user.Db.Entries("propellant").Count);

        dialogs.Confirms.Enqueue(true);
        vm.DeletePropellantCommand.Execute(null);
        Assert.Equal([Sierra.Name], _user.Db.Entries("propellant").Select(e => e.Get("pname")));
        Assert.Null(store.Saved(Bnp1PowderStore.KeyOf(Calibrated)));
        Assert.NotNull(store.Saved(Bnp1PowderStore.KeyOf(H4350)));   // the database powder's own Ba stays
        Assert.DoesNotContain(vm.AllRows, r => r.Row.Powder.Equals(Calibrated));
        Assert.Contains(vm.AllRows, r => r.Row.Powder.Equals(H4350));
        Assert.True(Row(vm, Sierra).IsUserPropellant);
        Assert.Null(vm.Error);
        vm.Detach();
    }

    [Fact]
    public void Import_IsForEveryone_AndSaysItOverwritesFirst()
    {
        var store = Store();
        var dialogs = new FakeDialogs();
        var edit = new DbEditMode();
        var path = Path.Combine(_dir, "checked.csv");
        dialogs.ExportSaves.Enqueue(path);
        var vm = List(store, dialogs, edit);
        Assert.True(vm.ImportCommand.CanExecute(null));
        vm.ExportCommand.Execute(null);
        var lines = File.ReadAllText(path).TrimStart('﻿').Split("\r\n").ToList();
        int i = lines.FindIndex(l => l.StartsWith("Norma,Unknown 1,", StringComparison.Ordinal));
        lines[i] = lines[i][..^1] + "Single,";
        File.WriteAllText(path, string.Join("\r\n", lines), Bnp1BaseCheck.Encoding);

        dialogs.ImportFiles.Enqueue([path]);
        dialogs.Confirms.Enqueue(true);
        vm.ImportCommand.Execute(null);   // Edit database off
        var asked = Assert.Single(dialogs.Asked);
        Assert.StartsWith(Strings.Get("Bnp1List_ImportOverwrite") + "\n\n" + Strings.Format("Bnp1List_ImportAsk", 1), asked);
        Assert.Equal(Bnp1Base.Single, Bnp1BaseTable.Load(TableFile).Find(Unknown)!.Base);   // the same apply path
        Assert.Equal(0, Row(vm, Unknown).BaseIndex);

        // with Edit database on the question is as before
        lines[i] = lines[i][..^",Single,".Length] + ",Double,";
        File.WriteAllText(path, string.Join("\r\n", lines), Bnp1BaseCheck.Encoding);
        edit.On = true;
        dialogs.ImportFiles.Enqueue([path]);
        dialogs.Confirms.Enqueue(false);
        vm.ImportCommand.Execute(null);
        Assert.StartsWith(Strings.Format("Bnp1List_ImportAsk", 1), dialogs.Asked[1]);
        vm.Detach();
    }

    [Fact]
    public void Note_IsEditedWithEditDatabase_AndSavedInTheTable()
    {
        var store = Store();
        var edit = new DbEditMode();
        var vm = List(store, edit: edit);
        var h = Row(vm, H110);
        Assert.Equal("Ball type", h.NoteText);
        Assert.False(h.CanEditNote);
        h.NoteText = "Ball type, test";   // locked: nothing saved
        Assert.False(File.Exists(TableFile));
        Assert.Equal("Ball type", Row(vm, H110).NoteText);

        edit.On = true;
        Assert.True(Row(vm, H110).CanEditNote);
        Row(vm, H110).NoteText = "Ball type, spherical";
        var row = Bnp1BaseTable.Load(TableFile).Find(H110)!;
        Assert.Equal(new Bnp1BaseRow(H110, Bnp1Base.Double, Bnp1BaseTable.CharlieSource, "Ball type, spherical"), row);   // base and source kept
        Assert.Equal("Ball type, spherical", Row(vm, H110).NoteText);
        Assert.Equal("Charlie", Row(vm, H110).BaseFromText);
        Assert.Equal(Bnp1BaseTable.Shipped().Rows.Count, Bnp1BaseTable.Load(TableFile).Rows.Count);
        vm.Detach();
    }

    [AvaloniaFact]
    public void LockedRows_AreReadOnly_NotFaded_AndBaseShowsInFull()
    {
        AddPropellant(Calibrated);
        var vm = List(Store(), edit: new DbEditMode());
        var w = new Bnp1PowdersWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var delete = w.FindControl<Button>("DeleteButton")!;
            Assert.Equal("Delete propellant…", delete.Content);
            Assert.False(delete.IsEffectivelyEnabled);
            var list = w.FindControl<ListBox>("List")!;
            list.ScrollIntoView(Row(vm, H110));
            Dispatcher.UIThread.RunJobs();
            var controls = ((Control)list.ContainerFromItem(Row(vm, H110))!).GetVisualDescendants().OfType<Control>().ToList();
            var baseBox = controls.OfType<ComboBox>().Single(b => b.Name == "BaseBox");
            var baBox = controls.OfType<TextBox>().Single(b => b.Name == "BaBox");
            Assert.True(baseBox.IsEffectivelyEnabled);
            Assert.False(baseBox.IsHitTestVisible);
            Assert.False(baseBox.Focusable);
            Assert.True(baBox.IsEffectivelyEnabled);
            Assert.True(baBox.IsReadOnly);
            Assert.Equal(Strings.Get("Bnp1List_Locked"), ToolTip.GetTip(baBox));
            Assert.Equal(Strings.Get("Bnp1List_Locked"), ToolTip.GetTip(baseBox));
            var noteBlock = controls.OfType<TextBlock>().Single(b => b.Name == "NoteBlock");
            var noteBox = controls.OfType<TextBox>().Single(b => b.Name == "NoteBox");
            Assert.True(noteBlock.IsVisible);
            Assert.False(noteBox.IsVisible);
            Assert.Equal("Ball type", noteBlock.Text);

            // "Double base" is not cut
            var shown = baseBox.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Strings.Get("Label_Bnp1Double"));
            var full = new TextBlock { Text = shown.Text, FontSize = shown.FontSize, FontFamily = shown.FontFamily, FontWeight = shown.FontWeight };
            full.Measure(Size.Infinity);
            Assert.True(shown.Bounds.Width + 0.5 >= full.DesiredSize.Width, $"{shown.Bounds.Width} < {full.DesiredSize.Width}");

            vm.Edit!.On = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(baseBox.IsHitTestVisible);
            Assert.False(baBox.IsReadOnly);
            Assert.True(noteBox.IsVisible);
            Assert.False(noteBlock.IsVisible);

            list.SelectedItems!.Add(Row(vm, Calibrated));
            Dispatcher.UIThread.RunJobs();
            Assert.True(delete.IsEffectivelyEnabled);
        }
        finally { w.Close(); vm.Detach(); }
    }
}
