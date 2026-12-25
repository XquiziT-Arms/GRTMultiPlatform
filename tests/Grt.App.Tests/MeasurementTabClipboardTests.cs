// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

public class MeasurementTabClipboardTests
{
    readonly FakeDialogs _dialogs = new();
    readonly MeasurementClipboard _clipboard = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
    readonly MeasurementTabViewModel _vm;

    public MeasurementTabClipboardTests() => _vm = Vm(_doc, UnitSet.Imperial);

    MeasurementTabViewModel Vm(LoadDocument doc, UnitSet units) =>
        new(doc, (MeasurementTab)LoadAppendix.Read(doc)[0], () => units, _dialogs, _clipboard);

    static MeasurementTab StoredIn(LoadDocument doc) => (MeasurementTab)LoadAppendix.Read(doc)[0];
    MeasurementTab Stored => StoredIn(_doc);
    IEnumerable<string> Names => Stored.Charges.Select(c => c.Name);
    IEnumerable<double> Velocities(int c) => Stored.Charges[c].Shots.Select(s => s.VelocityMs);
    string Xml => LoadAppendix.Element(_doc, MeasurementFixture.Position)!.ToString();
    MeasurementRow Row(string property) => _vm.Rows.First(r => r.Property == property);
    MeasurementRow Charge(int c) => _vm.Rows.First(r => r.IsCharge && r.ChargeIndex == c);
    MeasurementRow Shot(int c, int s) => _vm.Rows.First(r => r.IsShot && r.ChargeIndex == c && r.ShotIndex == s);
    MeasurementMenuItem Item(MeasurementRow row, string header) => _vm.MenuFor(row).Single(i => AltText.Plain(i.Header) == header);

    // Ctrl+click picks several shots; Exclude, Copy, Delete and Paste act on all of them
    [SampleFact]
    public void CtrlSelectedShots_ExcludeCopyDeletePaste_ActOnThemAll()
    {
        _vm.SelectOnly(MeasurementTabViewModel.Key(Shot(0, 0)));
        _vm.ToggleInSelection(Shot(0, 2));
        Assert.Equal([true, false, true], new[] { Shot(0, 0), Shot(0, 1), Shot(0, 2) }.Select(_vm.IsInSelection));
        Assert.False(_vm.IsSelected(Shot(0, 2)));   // several selected: a click on one selects it alone, opens nothing

        Assert.Equal([false, false, true], Stored.Charges[0].Shots.Select(s => s.Excluded));
        _vm.ToggleExcludedCommand.Execute(Shot(0, 0));   // both follow the one clicked
        Assert.Equal([true, false, true], Stored.Charges[0].Shots.Select(s => s.Excluded));
        _vm.ToggleExcludedCommand.Execute(Shot(0, 2));
        Assert.Equal([false, false, false], Stored.Charges[0].Shots.Select(s => s.Excluded));
        Assert.Equal(2, _vm.Selection.Count);   // kept: the lines are where they were

        _vm.CopyCommand.Execute(Shot(0, 0));
        Assert.Equal(2, _clipboard.Items.Count);
        Assert.True(_clipboard.IsShot);

        _vm.DeleteCommand.Execute(Shot(0, 2));
        Assert.Equal([810.0], Velocities(0));
        Assert.Empty(_vm.Selection);
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal([800.0, 810.0, 900.0], Velocities(0));   // one undo step

        _vm.PasteCommand.Execute(Shot(0, 0));
        Assert.Equal([800.0, 800.0, 900.0, 810.0, 900.0], Velocities(0));   // both, in their order, after the shot
        // a shot not in the selection acts alone
        _vm.SelectOnly(MeasurementTabViewModel.Key(Shot(0, 0)));
        _vm.ToggleInSelection(Shot(0, 1));
        _vm.DeleteCommand.Execute(Shot(0, 4));
        Assert.Equal([800.0, 800.0, 900.0, 810.0], Velocities(0));
    }

    [SampleFact]
    public async Task CtrlSelectedCharges_CutAskNothing_DeleteAsksOnce_PasteBringsThemAll()
    {
        _vm.SelectOnly(MeasurementTabViewModel.Key(Charge(0)));
        _vm.ToggleInSelection(Charge(1));
        // one kind at a time: a shot starts a new selection, and a second Ctrl+click takes a line out again
        _vm.ToggleInSelection(Shot(0, 0));
        Assert.Equal([MeasurementTabViewModel.Key(Shot(0, 0))], _vm.Selection);
        _vm.SelectOnly(MeasurementTabViewModel.Key(Charge(0)));
        _vm.ToggleInSelection(Charge(2));
        _vm.ToggleInSelection(Charge(1));
        _vm.ToggleInSelection(Charge(2));
        Assert.Equal(2, _vm.Selection.Count);
        Assert.False(Item(Charge(1), "Move Up").IsEnabled);   // one charge moves at a time

        _dialogs.Confirms.Enqueue(false);
        await _vm.DeleteCommand.ExecuteAsync(Charge(1));
        Assert.Equal(["Delete 2 charges and their 5 shots?"], _dialogs.Asked);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Names);

        _vm.CutCommand.Execute(Charge(0));
        Assert.Equal(["Charge 3"], Names);
        Assert.Single(_dialogs.Asked);
        Assert.Equal(2, _clipboard.Items.Count);
        _vm.PasteCommand.Execute(Charge(0));
        Assert.Equal(["Charge 3", "40.0 gr", "39.5 gr"], Names);
        Assert.Equal([800.0, 810.0, 900.0], Velocities(1));
    }

    [SampleFact]
    public void Copy_WritesNothing_AndStoresADetachedCopy()
    {
        _vm.CopyCommand.Execute(Row("40.0 gr"));
        Assert.False(_doc.CanUndo);
        Assert.True(_clipboard.IsCharge);
        Assert.Null(_clipboard.Item!.Parent);
        Assert.NotEmpty(_clipboard.Item.Descendants("track"));
    }

    [SampleTheory]
    [InlineData(1)]   // the charge row
    [InlineData(3)]   // one of its shots
    [InlineData(6)]   // its avg row, after its tracking diagram
    public void PasteCharge_GoesAfterTheRowsCharge(int row)
    {
        _vm.CopyCommand.Execute(Row("Charge 3"));
        _vm.PasteCommand.Execute(_vm.Rows[row]);
        Assert.Equal(["40.0 gr", "Charge 3", "39.5 gr", "Charge 3"], Names);
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Names);   // one undo step
    }

    [SampleFact]
    public void PasteShot_OnAShot_GoesAfterIt()
    {
        _vm.CopyCommand.Execute(Shot(0, 0));
        Assert.True(_clipboard.IsShot);
        _vm.PasteCommand.Execute(Shot(0, 1));
        Assert.Equal([800.0, 810.0, 800.0, 900.0], Velocities(0));
    }

    [SampleFact]
    public void PasteShot_OnACharge_AppendsAndShowsTheShots()
    {
        _vm.CopyCommand.Execute(Shot(0, 0));
        _vm.PasteCommand.Execute(Row("39.5 gr"));   // collapsed
        Assert.Equal([790.0, 794.0, 800.0], Velocities(1));
        Assert.True(ShotsShown(Row("39.5 gr")));
        _vm.PasteCommand.Execute(Row("Charge 3"));
        Assert.Equal([800.0], Velocities(2));
    }

    [SampleFact]
    public void PastedCharge_ShowsShotsAndSummary()
    {
        _vm.CopyCommand.Execute(Row("39.5 gr"));   // stored expanded="false"
        _vm.PasteCommand.Execute(Row("Charge 3"));
        Assert.True(ShotsShown(Charge(3)));
        Assert.Contains(_vm.Rows, r => r.IsShot && r.ChargeIndex == 3);
        Assert.Contains(_vm.Rows, r => r.IsStat && r.ChargeIndex == 3);
        Assert.False(ShotsShown(Charge(1)));   // the original keeps its view state
    }

    [SampleFact]
    public void PastedCharge_StoresShotsAndSummaryOn_AReopenShowsThem()
    {
        _vm.CopyCommand.Execute(Row("39.5 gr"));   // stored expanded="false" expandedstats="false"
        _vm.PasteCommand.Execute(Row("Charge 3"));
        Assert.Equal((true, true), (Stored.Charges[3].Expanded, Stored.Charges[3].ShowStats));
        Assert.Equal((false, false), (Stored.Charges[1].Expanded, Stored.Charges[1].ShowStats));   // the original as it was
        var reopened = Vm(_doc, UnitSet.Imperial);
        Assert.Equal(_vm.Rows.Select(r => (r.Kind, r.ChargeIndex)), reopened.Rows.Select(r => (r.Kind, r.ChargeIndex)));
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Names);   // one undo step
    }

    [SampleFact]
    public void PastedCharge_IntoAnEmptyTab_StoresShotsAndSummaryOn()
    {
        var empty = EmptyTab(_doc, UnitSet.Imperial);
        _vm.CopyCommand.Execute(Row("39.5 gr"));
        empty.PasteCommand.Execute(null);
        var pasted = Last(_doc).Charges.Single();
        Assert.Equal((true, true), (pasted.Expanded, pasted.ShowStats));
    }

    [SampleFact]
    public void PasteShotAndAddShot_OnACollapsedCharge_StoreItsShotsShown()
    {
        _vm.CopyCommand.Execute(Shot(0, 0));
        _vm.PasteCommand.Execute(Row("39.5 gr"));   // stored expanded="false"
        Assert.True(Stored.Charges[1].Expanded);
        _doc.Undo();
        _vm.Refresh();
        Assert.False(Stored.Charges[1].Expanded);   // one undo step
        Assert.False(ShotsShown(Row("39.5 gr")));
        _vm.AddShotCommand.Execute(Row("39.5 gr"));
        Assert.True(Stored.Charges[1].Expanded);
        Assert.True(ShotsShown(Row("39.5 gr")));
    }

    [SampleFact]
    public void PasteTwice_GivesIndependentCopies()
    {
        _vm.CopyCommand.Execute(Row("Charge 3"));
        _vm.PasteCommand.Execute(Row("Charge 3"));
        _vm.PasteCommand.Execute(Charge(3));
        Assert.True(_vm.Commit(Charge(3), MeasurementField.Name, "A"));
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "A", "Charge 3"], Names);
    }

    [SampleFact]
    public void Copy_IsASnapshot()
    {
        _vm.CopyCommand.Execute(Row("40.0 gr"));
        Assert.True(_vm.Commit(Row("40.0 gr"), MeasurementField.Name, "renamed"));
        _vm.PasteCommand.Execute(Row("Charge 3"));
        Assert.Equal(["renamed", "39.5 gr", "Charge 3", "40.0 gr"], Names);
    }

    [SampleFact]
    public void CutCharge_WithShots_DoesNotAsk_UndoBringsItBack()
    {
        _vm.CutCommand.Execute(Row("40.0 gr"));
        Assert.Empty(_dialogs.Asked);
        Assert.Equal(["39.5 gr", "Charge 3"], Names);
        Assert.True(_clipboard.IsCharge);
        Assert.False(ShotsShown(_vm.Rows[1]));   // 39.5 gr's own view state followed it
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Names);
        _vm.PasteCommand.Execute(Row("Charge 3"));
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "40.0 gr"], Names);
    }

    [SampleFact]
    public void CutShot_IsOneUndoStep()
    {
        _vm.CutCommand.Execute(Shot(0, 1));
        Assert.Equal([800.0, 900.0], Velocities(0));
        Assert.True(_clipboard.IsShot);
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal([800.0, 810.0, 900.0], Velocities(0));
    }

    [SampleFact]
    public void Paste_DisabledWithNothingStored()
    {
        Assert.False(Item(_vm.Rows[1], "Paste").IsEnabled);
        _vm.PasteCommand.Execute(_vm.Rows[1]);
        Assert.False(_doc.CanUndo);
        _vm.CopyCommand.Execute(Shot(0, 0));
        Assert.True(Item(_vm.Rows[1], "Paste").IsEnabled);
    }

    [SampleFact]
    public void Locked_CutAndPasteDisabled_CopyWorks()
    {
        _vm.CopyCommand.Execute(Row("Charge 3"));
        var before = Xml;
        _doc.Locked = true;
        _vm.Refresh();
        Assert.False(Item(_vm.Rows[1], "Cut").IsEnabled);
        Assert.False(Item(_vm.Rows[1], "Paste").IsEnabled);
        Assert.True(Item(_vm.Rows[1], "Copy").IsEnabled);
        _vm.PasteCommand.Execute(_vm.Rows[1]);
        _vm.CutCommand.Execute(Shot(0, 1));
        _vm.CopyCommand.Execute(Shot(0, 1));
        Assert.True(_clipboard.IsShot);
        _doc.Locked = false;
        Assert.Equal(before, Xml);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void StaleRow_CutAndPaste_WriteNothing()
    {
        _vm.CopyCommand.Execute(Shot(0, 0));
        var stored = _clipboard.Item;
        var charge = Row("Charge 3");
        // Charge 3 is deleted behind the view model; its row is still shown
        var tab = LoadAppendix.Element(_doc, MeasurementFixture.Position)!;
        _doc.SetAppendixTab(MeasurementFixture.Position, MeasurementEdit.DeleteCharge(tab, 2));
        var after = Xml;
        _vm.PasteCommand.Execute(charge);
        _vm.CutCommand.Execute(charge);
        Assert.Equal(after, Xml);
        Assert.Same(stored, _clipboard.Item);
    }

    [SampleFact]
    public void CopyInOneLoad_PasteInAnother_KeepsSiValues()
    {
        var other = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var vm2 = Vm(other, UnitSet.Metric);
        _vm.CopyCommand.Execute(Shot(0, 0));
        vm2.PasteCommand.Execute(vm2.Rows.First(r => r.IsCharge && r.ChargeIndex == 2));
        Assert.Equal([800.0], StoredIn(other).Charges[2].Shots.Select(s => s.VelocityMs));
        Assert.False(_doc.CanUndo);
    }

    MeasurementTabViewModel EmptyTab(LoadDocument doc, UnitSet units)
    {
        doc.AddAppendixTab(MeasurementEdit.NewTab());
        return new(doc, (MeasurementTab)LoadAppendix.Read(doc).Single(t => t.Title == "Measurement"), () => units, _dialogs, _clipboard);
    }

    static MeasurementTab Last(LoadDocument doc) => (MeasurementTab)LoadAppendix.Read(doc).Single(t => t.Title == "Measurement");

    [SampleFact]
    public void PasteCharge_IntoAnEmptyTab_AddsItAndShowsItsShots()
    {
        var empty = EmptyTab(_doc, UnitSet.Imperial);
        _vm.CopyCommand.Execute(Row("40.0 gr"));
        var paste = empty.MenuFor(null).Single(i => AltText.Plain(i.Header) == "Paste");
        Assert.True(paste.IsEnabled);
        paste.Command!.Execute(paste.Parameter);
        Assert.Equal(["40.0 gr"], Last(_doc).Charges.Select(c => c.Name));
        Assert.Contains(empty.Rows, r => r.IsShot && r.ChargeIndex == 0);
        _doc.Undo();
        Assert.Empty(Last(_doc).Charges);   // one undo step
    }

    [SampleFact]
    public void PasteShot_IntoAnEmptyTab_StaysGrey()
    {
        var empty = EmptyTab(_doc, UnitSet.Imperial);
        Assert.False(empty.MenuFor(null).Single(i => AltText.Plain(i.Header) == "Paste").IsEnabled);   // nothing stored
        _vm.CopyCommand.Execute(Shot(0, 0));
        Assert.False(empty.MenuFor(null).Single(i => AltText.Plain(i.Header) == "Paste").IsEnabled);
        empty.PasteCommand.Execute(null);
        Assert.Empty(Last(_doc).Charges);
    }

    [SampleFact]
    public void PasteCharge_FromAnotherLoad_IntoAnEmptyTab()
    {
        var other = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var empty = EmptyTab(other, UnitSet.Metric);
        _vm.CopyCommand.Execute(Row("40.0 gr"));
        empty.PasteCommand.Execute(null);
        var pasted = Last(other).Charges.Single();
        Assert.Equal((Stored.Charges[0].Name, Stored.Charges[0].MassKg), (pasted.Name, pasted.MassKg));
        Assert.Equal(Stored.Charges[0].Shots.Select(s => s.VelocityMs), pasted.Shots.Select(s => s.VelocityMs));
        other.Undo();
        Assert.Empty(Last(other).Charges);
        Assert.False(_doc.CanUndo);
    }

    // the charge's "Show Shots" tick (IsExpanded says whether the charge is folded)
    bool ShotsShown(MeasurementRow charge) => _vm.MenuFor(charge).Single(i => i.Command == _vm.ToggleShotsCommand).IsChecked == true;
}
