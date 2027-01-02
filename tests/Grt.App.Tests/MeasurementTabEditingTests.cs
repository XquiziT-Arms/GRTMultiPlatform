// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Import;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

public class MeasurementTabEditingTests
{
    UnitSet _units = UnitSet.Imperial;
    readonly FakeDialogs _dialogs = new();
    readonly LoadDocument _doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
    readonly MeasurementTabViewModel _vm;

    public MeasurementTabEditingTests() =>
        _vm = new(_doc, (MeasurementTab)LoadAppendix.Read(_doc)[0], () => _units, _dialogs, setUnits: u => _units = u);

    MeasurementTab Stored => (MeasurementTab)LoadAppendix.Read(_doc)[0];
    MeasurementRow Row(string property) => _vm.Rows.First(r => r.Property == property);
    static (string, string, string, string) Text(MeasurementRow r) => (r.Property, r.Value, r.Pressure, r.Note);

    [SampleFact]
    public void Velocity_InFtS_StoresMs()
    {
        Assert.True(_vm.Commit(_vm.Rows[2], MeasurementField.Value, "2700"));
        Assert.Equal(822.96, Stored.Charges[0].Shots[0].VelocityMs, 9);
        Assert.Equal("2700.0 ft/s", _vm.Rows[2].Value);
        Assert.True(_doc.CanUndo);
    }

    // Enter goes down the column, Tab right past the cells that take no edits (on to the next line), Shift+Tab
    // back; past the last editable cell there is none (the edit ends and its line stays selected)
    [SampleFact]
    public void NextCell_EnterDown_TabRight_ShiftTabLeft_NoneAfterTheLast()
    {
        var charge = MeasurementTabViewModel.Key(_vm.Rows[1]);
        var shot1 = MeasurementTabViewModel.Key(_vm.Rows[2]);
        var last = MeasurementTabViewModel.Key(_vm.Rows.Last(r => r.IsCharge));
        Assert.Equal((MeasurementRowKind.Charge, 0, -1, -1, MeasurementField.Value), _vm.NextCell(charge, MeasurementField.Name, MeasurementMove.Right));
        Assert.Equal((MeasurementRowKind.Charge, 0, -1, -1, MeasurementField.Note), _vm.NextCell(charge, MeasurementField.Value, MeasurementMove.Right));
        Assert.Equal((MeasurementRowKind.Shot, 0, 0, -1, MeasurementField.Value), _vm.NextCell(charge, MeasurementField.Note, MeasurementMove.Right));
        Assert.Equal((MeasurementRowKind.Charge, 0, -1, -1, MeasurementField.Note), _vm.NextCell(shot1, MeasurementField.Value, MeasurementMove.Left));
        Assert.Equal((MeasurementRowKind.Shot, 0, 1, -1, MeasurementField.Pressure), _vm.NextCell(shot1, MeasurementField.Pressure, MeasurementMove.Down));
        // a charge's name: the next charge's (shots have no editable name); the collapsed second charge's shots are not shown
        Assert.Equal((MeasurementRowKind.Charge, 1, -1, -1, MeasurementField.Name), _vm.NextCell(charge, MeasurementField.Name, MeasurementMove.Down));
        Assert.Null(_vm.NextCell(last, MeasurementField.Value, MeasurementMove.Down));
        Assert.Null(_vm.NextCell(last, MeasurementField.Note, MeasurementMove.Right));
        Assert.Null(_vm.NextCell(charge, MeasurementField.Name, MeasurementMove.Left));
        Assert.True(_vm.CanSelect(_vm.Rows[1]) && _vm.CanSelect(_vm.Rows[2]));
        Assert.False(_vm.CanSelect(_vm.Rows[0]) || _vm.CanSelect(_vm.Rows.First(r => r.IsStat)));
    }

    [SampleFact]
    public void Pressure_InPsi_StoresBar()
    {
        Assert.True(_vm.Commit(_vm.Rows[2], MeasurementField.Pressure, "50000"));
        Assert.Equal(UnitSet.Imperial[Quantity.Pressure].ToBase(50000), Stored.Charges[0].Shots[0].PressureBar, 9);
    }

    [SampleFact]
    public void NameAndNote_AreStored()
    {
        Assert.True(_vm.Commit(_vm.Rows[1], MeasurementField.Name, "40 gr hot"));
        Assert.True(_vm.Commit(_vm.Rows[4], MeasurementField.Note, ""));
        Assert.Equal("40 gr hot", Stored.Charges[0].Name);
        Assert.Equal("", Stored.Charges[0].Shots[2].Note);
    }

    [SampleFact]
    public void ShownText_WritesNothing()
    {
        Assert.True(_vm.Commit(_vm.Rows[2], MeasurementField.Value, "2624.7"));
        Assert.True(_vm.Commit(_vm.Rows[1], MeasurementField.Value, "40.00"));
        Assert.False(_doc.CanUndo);
        Assert.Equal(0.0025919564, Stored.Charges[0].MassKg);
    }

    [SampleTheory]
    [InlineData("12x")]
    [InlineData("-5")]
    [InlineData("1e999")]
    public void Invalid_WritesNothing(string text)
    {
        Assert.False(_vm.Commit(_vm.Rows[2], MeasurementField.Value, text));
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void CommaDecimal_IsAccepted()
    {
        Assert.True(_vm.Commit(_vm.Rows[1], MeasurementField.Value, "2,5"));
        Assert.Equal(UnitCatalog.Grain.ToBase(2.5), Stored.Charges[0].MassKg, 12);
    }

    [SampleFact]
    public void Empty_StoresZero_AndFlagsTheMass()
    {
        Assert.True(_vm.Commit(_vm.Rows[1], MeasurementField.Value, ""));
        Assert.Equal(0, Stored.Charges[0].MassKg);
        Assert.True(_vm.Rows[1].MassMissing);
    }

    [SampleFact]
    public void StaleRow_WritesNothing()
    {
        var old = _vm.Rows[2];
        Assert.True(_vm.Commit(old, MeasurementField.Value, "2700"));
        Assert.True(_vm.Commit(old, MeasurementField.Value, "2800"));
        Assert.Equal(822.96, Stored.Charges[0].Shots[0].VelocityMs, 9);
    }

    [SampleFact]
    public void CanEditCell_PerRowKind()
    {
        var r = _vm.Rows;
        Assert.All(Enum.GetValues<MeasurementField>(), f => Assert.False(_vm.CanEditCell(r[0], f)));
        Assert.Equal([true, true, false, true], Enum.GetValues<MeasurementField>().Select(f => _vm.CanEditCell(r[1], f)));
        Assert.Equal([false, true, true, true], Enum.GetValues<MeasurementField>().Select(f => _vm.CanEditCell(r[2], f)));
        Assert.All(Enum.GetValues<MeasurementField>(), f => Assert.False(_vm.CanEditCell(r[5], f)));
        Assert.Equal("2624.7", MeasurementTabViewModel.EditText(r[2], MeasurementField.Value));
        Assert.Equal("40.0 gr", MeasurementTabViewModel.EditText(r[1], MeasurementField.Name));
    }

    [SampleFact]
    public void AddCharge_ShowsChargeN_WithMassMissing()
    {
        for (var i = 0; i < 3; i++) _vm.AddChargeCommand.Execute(null);   // the 5-charge ladder runs out at the 6th
        var last = _vm.Rows[^1];
        Assert.Equal(("Charge 6", "0.00 gr", "", ""), Text(last));
        Assert.True(last.MassMissing);
        Assert.True(last.IsExpanded);
    }

    [SampleFact]
    public void AddCharge_FillsTheLaddersCharges_LowestFirst_ThenZero()
    {
        // the tab has 3 charges, so +Charge goes on from the ladder's 4th charge
        var masses = Grt.Core.Import.ImportMass.Masses(_doc.Snapshot());
        Assert.Equal(5, masses.Count);
        for (var i = 0; i < 3; i++) _vm.AddChargeCommand.Execute(null);
        Assert.Equal([masses[3], masses[4], 0], Stored.Charges.Skip(3).Select(c => c.MassKg));
        Assert.False(_vm.Rows.Single(r => r.Property == "Charge 4").MassMissing);
    }

    [SampleFact]
    public void AddCharge_WithoutALadder_FillsTheLoadsChargeEveryTime()
    {
        var doc = AppendixFixture.Doc(Samples.First, """<appendix><Measurement index="1" showinreport="false" title="Measurement"/></appendix>""");
        var vm = new MeasurementTabViewModel(doc, (MeasurementTab)LoadAppendix.Read(doc)[0], () => _units, _dialogs);
        var (_, p) = Grt.Engine.GrtLoad.Parse(doc.Snapshot());
        Assert.True(p.mc > 0);
        for (var i = 0; i < 3; i++) vm.AddChargeCommand.Execute(null);
        Assert.Equal([p.mc, p.mc, p.mc], ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges.Select(c => c.MassKg));
    }

    [SampleFact]
    public void Undo_AfterAddCharge_RebuildsTheViewState()
    {
        _vm.ToggleCommand.Execute(_vm.Rows[1]);   // collapse 40.0 gr: its own undo step
        _vm.AddChargeCommand.Execute(null);
        _doc.Undo();
        _vm.Refresh();
        Assert.False(_vm.Rows[1].IsExpanded);   // back to the stored flags, the collapse kept
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal(14, _vm.Rows.Count);
        Assert.True(_vm.Rows[1].IsExpanded);
    }

    // an edit replaces its own line and the lines of its charge that show the new stats, nothing else: the table keeps
    // every other line's controls (a whole new list rebuilt them all, ~130 ms a cell on a big tab)
    [SampleFact]
    public void Commit_ReplacesOnlyTheEditedLine_AndItsChargesStats()
    {
        var before = _vm.Rows.ToList();
        var changes = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
        ((System.Collections.Specialized.INotifyCollectionChanged)_vm.Rows).CollectionChanged += (_, e) => changes.Add(e.Action);
        Assert.True(_vm.Commit(_vm.Rows[3], MeasurementField.Value, "2700"));
        Assert.Equal(before.Count, _vm.Rows.Count);
        var replaced = Enumerable.Range(0, before.Count).Where(i => !ReferenceEquals(before[i], _vm.Rows[i])).ToList();
        Assert.Contains(3, replaced);
        Assert.All(replaced, i => Assert.True(i == 3 || _vm.Rows[i] is { IsStat: true, ChargeIndex: 0 }, $"line {i} {_vm.Rows[i].Property}"));
        Assert.All(changes, a => Assert.Equal(System.Collections.Specialized.NotifyCollectionChangedAction.Replace, a));
        Assert.Equal(replaced.Count, changes.Count);
    }

    [SampleFact]
    public void Undo_BringsTheRowsBack()
    {
        _vm.Commit(_vm.Rows[2], MeasurementField.Value, "2700");
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal("2624.7 ft/s", _vm.Rows[2].Value);
    }

    [SampleFact]
    public void AddShot_ExpandsTheCharge()
    {
        _vm.AddShotCommand.Execute(Row("39.5 gr"));
        Assert.Equal(("Shot #3", "0.0 ft/s", "0 psi", ""), Text(_vm.Rows[15]));
        Assert.Equal("Charge 3", _vm.Rows[16].Property);   // 39.5 gr has Show Summary off
    }

    [SampleFact]
    public void MoveDown_CarriesTheViewState()
    {
        _vm.MoveDownCommand.Execute(_vm.Rows[1]);
        Assert.Equal(["39.5 gr", "40.0 gr", "Charge 3"], Stored.Charges.Select(c => c.Name));
        Assert.False(ShotsShown(_vm.Rows[1]));
        Assert.True(ShotsShown(_vm.Rows[2]));
        Assert.Equal("2624.7 ft/s", _vm.Rows[3].Value);
    }

    /// <summary>Undo and redo of a move put the charges back; the shown shots and summary follow their charges.</summary>
    [SampleFact]
    public void UndoRedo_OfAMove_TheViewStateFollowsTheCharges()
    {
        var before = _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))).ToList();
        _vm.MoveDownCommand.Execute(_vm.Rows[1]);
        var moved = _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))).ToList();
        var rowsMoved = _vm.Rows;
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal(before, _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))));
        _vm.Refresh();   // the document's own DataChanged refresh changes nothing more
        Assert.Equal(before, _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))));
        _doc.Redo();
        _vm.Refresh();
        Assert.Equal(moved, _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))));
        Assert.Equal(rowsMoved, _vm.Rows);
    }

    [SampleFact]
    public void Undo_OfASort_TheViewStateFollowsTheCharges()
    {
        var before = _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))).ToList();
        _vm.SortAscendingCommand.Execute(null);
        _doc.Undo();
        _vm.Refresh();
        Assert.Equal(before, _vm.Rows.Where(r => r.IsCharge).Select(r => (r.Property, Shown: ShotsShown(r))));
    }

    [SampleFact]
    public void MoveUp_OnTheFirstCharge_DoesNothing()
    {
        _vm.MoveUpCommand.Execute(_vm.Rows[1]);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void SortAscending_CarriesTheViewState()
    {
        _vm.SortAscendingCommand.Execute(null);
        Assert.Equal(["39.5 gr", "Charge 3", "40.0 gr"], Stored.Charges.Select(c => c.Name));
        Assert.Equal([false, true, true], _vm.Rows.Where(r => r.IsCharge).Select(ShotsShown));
    }

    [SampleFact]
    public async Task DeleteCharge_WithShots_AsksFirst()
    {
        _dialogs.Confirms.Enqueue(false);
        await _vm.DeleteCommand.ExecuteAsync(_vm.Rows[1]);
        Assert.Equal(["Delete 40.0 gr and its 3 shots?"], _dialogs.Asked);
        Assert.False(_doc.CanUndo);
        _dialogs.Confirms.Enqueue(true);
        await _vm.DeleteCommand.ExecuteAsync(_vm.Rows[1]);
        Assert.Equal(["39.5 gr", "Charge 3"], Stored.Charges.Select(c => c.Name));
        Assert.False(ShotsShown(_vm.Rows[1]));   // 39.5 gr's own view state followed it
    }

    [SampleFact]
    public async Task DeleteEmptyChargeAndShot_DoNotAsk()
    {
        await _vm.DeleteCommand.ExecuteAsync(Row("Charge 3"));
        await _vm.DeleteCommand.ExecuteAsync(_vm.Rows[3]);
        Assert.Empty(_dialogs.Asked);
        Assert.Equal(2, Stored.Charges.Count);
        Assert.Equal([800.0, 900.0], Stored.Charges[0].Shots.Select(s => s.VelocityMs));
    }

    [SampleFact]
    public void ToggleExcluded_PutsTheShotBackIntoTheStats()
    {
        _vm.ToggleExcludedCommand.Execute(_vm.Rows[4]);
        Assert.False(_vm.Rows[4].IsExcluded);
        Assert.Equal(("avg", "2745.0 ft/s", "-", ""), Text(_vm.Rows[6]));   // after the tracking diagram
    }

    [SampleFact]
    public void AllShotsExcluded_NoStats()
    {
        _vm.ToggleExcludedCommand.Execute(_vm.Rows[2]);
        _vm.ToggleExcludedCommand.Execute(_vm.Rows[3]);
        Assert.Equal(8, _vm.Rows.Count);
        Assert.Equal("39.5 gr", _vm.Rows[6].Property);   // after the tracking diagram
    }

    [SampleFact]
    public void ToggleSummary_HidesTheStats_StoresIt()
    {
        _vm.ToggleSummaryCommand.Execute(_vm.Rows[1]);
        Assert.Equal(8, _vm.Rows.Count);   // the tracking diagram stays
        Assert.False(Stored.Charges[0].ShowStats);
        var hidden = _vm.Rows.Count(r => r.ChargeIndex == 0);
        _doc.Undo();
        _vm.Refresh();
        Assert.True(Stored.Charges[0].ShowStats);
        Assert.True(_vm.Rows.Count(r => r.ChargeIndex == 0) > hidden);   // the stats are back
        Assert.False(_doc.CanUndo);   // one undo step
    }

    [SampleFact]
    public void ToggleShotsAndSummary_AreIndependent()
    {
        int Count(Func<MeasurementRow, bool> kind) => _vm.Rows.Count(r => r.ChargeIndex == 0 && kind(r));
        var stats = Count(r => r.IsStat);
        Assert.True(stats > 0 && Count(r => r.IsShot) > 0);
        _vm.ToggleShotsCommand.Execute(_vm.Rows[1]);   // summary only
        Assert.Equal(0, Count(r => r.IsShot));
        Assert.Equal(stats, Count(r => r.IsStat));
        _vm.ToggleSummaryCommand.Execute(_vm.Rows[1]);   // neither
        Assert.Equal(0, Count(r => r.IsShot || r.IsStat));
        _vm.ToggleShotsCommand.Execute(_vm.Rows[1]);   // shots only
        Assert.True(Count(r => r.IsShot) > 0);
        Assert.Equal(0, Count(r => r.IsStat));
    }

    /// <summary>The charge's content button: Both → Shots only → Summary only → Both, each click one undo step, kept in
    /// the file's expanded / expandedstats; the menu no longer offers Show shots / Show summary.</summary>
    [SampleFact]
    public void CycleContent_BothShotsSummaryBoth_StoredAsOneUndoStep()
    {
        int Count(Func<MeasurementRow, bool> kind) => _vm.Rows.Count(r => r.ChargeIndex == 0 && kind(r));
        var stats = Count(r => r.IsStat);
        var shots = Count(r => r.IsShot);
        Assert.True(stats > 0 && shots > 0);
        Assert.Equal(ChargeContent.Both, _vm.Rows[1].Content);
        Assert.Equal("Shots and summary shown. Click: shots only", _vm.Rows[1].ContentTip);
        Assert.DoesNotContain(_vm.MenuFor(_vm.Rows[1]), i => i.Command == _vm.ToggleShotsCommand || i.Command == _vm.ToggleSummaryCommand);

        _vm.CycleContentCommand.Execute(_vm.Rows[1]);
        Assert.Equal(ChargeContent.ShotsOnly, _vm.Rows[1].Content);
        Assert.Equal((shots, 0), (Count(r => r.IsShot), Count(r => r.IsStat)));
        Assert.True(Stored.Charges[0].Expanded);
        Assert.False(Stored.Charges[0].ShowStats);

        _vm.CycleContentCommand.Execute(_vm.Rows[1]);
        Assert.Equal(ChargeContent.SummaryOnly, _vm.Rows[1].Content);
        Assert.Equal((0, stats), (Count(r => r.IsShot), Count(r => r.IsStat)));
        Assert.False(Stored.Charges[0].Expanded);
        Assert.True(Stored.Charges[0].ShowStats);

        _vm.CycleContentCommand.Execute(_vm.Rows[1]);
        Assert.Equal(ChargeContent.Both, _vm.Rows[1].Content);
        Assert.True(Stored.Charges[0].Expanded && Stored.Charges[0].ShowStats);

        _doc.Undo();   // one click = one undo step: back to summary only
        _vm.Refresh();
        Assert.Equal(ChargeContent.SummaryOnly, _vm.Rows[1].Content);
    }

    /// <summary>A file saved with neither shots nor summary shows a faded button; a click shows both.</summary>
    [SampleFact]
    public void CycleContent_Neither_GoesToBoth()
    {
        _vm.ToggleShotsCommand.Execute(_vm.Rows[1]);
        _vm.ToggleSummaryCommand.Execute(_vm.Rows[1]);
        Assert.Equal(ChargeContent.Neither, _vm.Rows[1].Content);
        _vm.CycleContentCommand.Execute(_vm.Rows[1]);
        Assert.Equal(ChargeContent.Both, _vm.Rows[1].Content);
    }

    [SampleFact]
    public void CycleContent_Locked_ChangesTheViewOnly()
    {
        _doc.Locked = true;
        _vm.Refresh();
        _vm.CycleContentCommand.Execute(_vm.Rows[1]);
        Assert.Equal(ChargeContent.ShotsOnly, _vm.Rows[1].Content);
        Assert.True(Stored.Charges[0].ShowStats);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void ToggleShotsAndSummary_Locked_StillToggleTheView()
    {
        _doc.Locked = true;
        _vm.Refresh();
        var before = _vm.Rows.Count;
        _vm.ToggleShotsCommand.Execute(_vm.Rows[1]);
        Assert.True(_vm.Rows.Count < before);
        _vm.ToggleSummaryCommand.Execute(_vm.Rows[1]);
        Assert.True(Stored.Charges[0].Expanded);
        Assert.True(Stored.Charges[0].ShowStats);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void ToggleShots_StoresExpanded_AndAReopenShowsIt()
    {
        var before = _vm.Rows.Count;
        _vm.ToggleShotsCommand.Execute(_vm.Rows[1]);
        Assert.False(Stored.Charges[0].Expanded);
        Assert.True(_vm.Rows.Count < before);
        var reopened = new MeasurementTabViewModel(_doc, Stored, () => _units, _dialogs);
        Assert.Equal(_vm.Rows.Count, reopened.Rows.Count);
        _doc.Undo();
        _vm.Refresh();
        Assert.True(Stored.Charges[0].Expanded);
        Assert.Equal(before, _vm.Rows.Count);   // the view follows the undo
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void Menus_PerRow()
    {
        string[] sort = ["Sort ascending", "Sort descending", "Paste", "Import", "Chrono vs. simulation…"];
        Assert.Equal(sort, _vm.MenuFor(null).Select(i => AltText.Plain(i.Header)));
        Assert.Equal(sort, _vm.MenuFor(_vm.Rows[0]).Select(i => AltText.Plain(i.Header)));
        var charge = _vm.MenuFor(_vm.Rows[1]);
        // 40.0 gr has a tracking point, so it offers its tracking diagram
        // Show shots / Show summary are the charge's content button now
        Assert.Equal(["\"40.0 gr\": Show tracking diagram", "Move Up", "Move Down",
                "Sort ascending", "Sort descending", "Cut", "Copy", "Paste", "Delete", "Import", "Chrono vs. simulation…"],
            charge.Select(i => AltText.Plain(i.Header)));
        Assert.Equal([true, false, true, true, true, true, true, false, true, true, false], charge.Select(i => i.IsEnabled));   // nothing copied yet
        Assert.Equal([true, null, null, null, null, null, null, null, null, null, null], charge.Select(i => i.IsChecked));
        Assert.Equal(charge.Select(i => AltText.Plain(i.Header)), _vm.MenuFor(_vm.Rows[6]).Select(i => AltText.Plain(i.Header)));   // a stats row
        Assert.False(_vm.MenuFor(Row("Charge 3"))[1].IsEnabled);   // Move Down on the last charge (no tracks: no diagram item)
        var shot = _vm.MenuFor(_vm.Rows[4]);
        Assert.Equal(["\"40.0 gr\": Show tracking diagram", "Leave out of the summary",
                "Cut", "Copy", "Paste", "Delete", "Import", "Chrono vs. simulation…"],
            shot.Select(i => AltText.Plain(i.Header)));
        Assert.True(shot[1].IsChecked);
    }

    /// <summary>"Put the chart in the report": only on a shot with tracking
    /// points, after "Leave out of the summary" with separators around it, checked by showtrackdiagraminreport.</summary>
    [SampleFact]
    public void Menu_ShotWithTracks_OffersShowDiagramInReport()
    {
        var shot = _vm.MenuFor(_vm.Rows[2]);
        Assert.Equal(["\"40.0 gr\": Show tracking diagram", "Leave out of the summary",
                "-", "Put the chart in the report", "-", "Cut", "Copy", "Paste", "Delete", "Import", "Chrono vs. simulation…"],
            shot.Select(i => AltText.Plain(i.Header)));
        Assert.Equal(false, shot[3].IsChecked);   // the fixture's shot has showtrackdiagraminreport="false"
        Assert.True(shot[3].IsEnabled);
        Assert.Same(_vm.ToggleDiagramInReportCommand, shot[3].Command);
        Assert.Null(shot[2].Command);
        Assert.DoesNotContain(_vm.MenuFor(_vm.Rows[3]), i => i.Header == "Put the chart in the report");   // no tracks
        Assert.DoesNotContain(_vm.MenuFor(_vm.Rows[1]), i => i.Header == "Put the chart in the report");   // the charge
        _doc.Locked = true;
        Assert.False(_vm.MenuFor(_vm.Rows[2])[3].IsEnabled);
    }

    [SampleFact]
    public void ToggleDiagramInReport_FlipsTheFlag_OneUndoStep()
    {
        _vm.ToggleDiagramInReportCommand.Execute(_vm.Rows[2]);
        Assert.True(Stored.Charges[0].Shots[0].ShowTrackDiagramInReport);
        Assert.Equal("true", (string?)LoadAppendix.Element(_doc, MeasurementFixture.Position)!
            .Elements("charge").First().Elements("shot").First().Attribute("showtrackdiagraminreport"));
        Assert.True(_vm.MenuFor(_vm.Rows[2])[3].IsChecked);
        Assert.True(_doc.Changed);
        _vm.ToggleDiagramInReportCommand.Execute(_vm.Rows[2]);
        Assert.False(Stored.Charges[0].Shots[0].ShowTrackDiagramInReport);
        _doc.Undo();
        Assert.True(Stored.Charges[0].Shots[0].ShowTrackDiagramInReport);
        _doc.Undo();
        Assert.False(Stored.Charges[0].Shots[0].ShowTrackDiagramInReport);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void ToggleDiagramInReport_ShotWithoutTracksOrLocked_WritesNothing()
    {
        _vm.ToggleDiagramInReportCommand.Execute(_vm.Rows[3]);
        _doc.Locked = true;
        _vm.ToggleDiagramInReportCommand.Execute(_vm.Rows[2]);
        _doc.Locked = false;
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void Import_TenDevices_EachAsksWithItsText()
    {
        ImportDevice[] devices = [ImportDevice.Caldwell, ImportDevice.LabradarFile, ImportDevice.LabradarFolder, ImportDevice.MagnetoSpeed,
            ImportDevice.ProChrono, ImportDevice.GarminXero, ImportDevice.FxConnect, ImportDevice.Athlon, ImportDevice.GRTrace, ImportDevice.PressureTrace];
        foreach (var d in devices) _ = _vm.ImportAsync(d);
        Assert.Equal(["Import Caldwell readings (*.csv)…", "Import Labradar file (*.csv)…", "Add Labradar measurements",
            "Import MagnetoSpeed readings (*.csv)…", "Import ProChrono readings…", "Add Garmin Xero measurements (*.csv, *.xls, *.xlsx)…",
            "Add FX Chronograph measurements (*.csv)…", "Add Athlon Rangecraft measurements (*.xlsx)…", "Add GRTrace measurements", "Import PressureTrace II readings"],
            _dialogs.ImportTitles);
    }

    [SampleFact]
    public void Menu_Import_OnEveryRow_ThePlusMenusDevices_WithBrowseOrAGalleryFile()
    {
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("chrono.CSV", "x"u8.ToArray()));
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("shot.ptc", "x"u8.ToArray()));
        Assert.All(_vm.Rows.Prepend(null), r =>
        {
            var menu = _vm.MenuFor(r);
            Assert.Equal("Import", AltText.Plain(menu[^2].Header));   // then Chrono vs Sim.. last
            Assert.Equal("Chrono vs. simulation…", AltText.Plain(menu[^1].Header));
        });
        var import = _vm.MenuFor(_vm.Rows[1])[^2];
        Assert.True(import.IsEnabled);
        Assert.Null(import.Command);
        // the "+" tab menu's wording and order
        Assert.Equal(["Import Caldwell readings (*.csv)…", "Import Labradar file (*.csv)…", "Import Labradar folder (with radar tracking data)…",
                "Import MagnetoSpeed readings (*.csv)…", "Import ProChrono readings…", "Add Garmin Xero measurements (*.csv, *.xls, *.xlsx)…",
                "Add FX Chronograph measurements (*.csv)…", "Add Athlon Rangecraft measurements (*.xlsx)…", "Add ShotMarker strings (*.csv, *.tar)…",
                "-", "Add GRTrace measurements",
                "Import PressureTrace II readings"],
            import.Children!.Select(i => AltText.Plain(i.Header)));
        var caldwell = import.Children![0];
        Assert.Null(caldwell.Command);
        var (browse, gallery) = (caldwell.Children![0], caldwell.Children[1]);
        Assert.Equal("Browse…", browse.Header);
        Assert.Same(_vm.ImportCommand, browse.Command);
        Assert.Equal(ImportDevice.Caldwell, browse.Parameter);
        Assert.Equal("Open a file from the gallery", gallery.Header);
        Assert.True(gallery.IsEnabled);
        var pick = Assert.Single(gallery.Children!);
        Assert.Equal("chrono.CSV", pick.Header);
        Assert.Same(_vm.ImportFromGalleryCommand, pick.Command);
        Assert.Equal(ImportDevice.Caldwell, Assert.IsType<GalleryImport>(pick.Parameter).Device);
        Assert.Equal(["shot.ptc"], import.Children[^1].Children![1].Children!.Select(i => i.Header));
        var grtrace = import.Children[^2].Children![1];
        Assert.False(grtrace.IsEnabled);   // no .grtrace in the gallery
        // LabRadar Folder picks a folder: one item
        var folder = import.Children[2];
        Assert.Null(folder.Children);
        Assert.Same(_vm.ImportCommand, folder.Command);
        Assert.Equal(ImportDevice.LabradarFolder, folder.Parameter);
        _doc.Locked = true;
        Assert.False(_vm.MenuFor(_vm.Rows[1])[^2].IsEnabled);
    }

    [SampleFact]
    public async Task Import_Browse_AddsBelowTheChargesAlreadyInTheTab_OneUndo()
    {
        var file = Path.Combine(Path.GetTempPath(), $"gmp-221-{Guid.NewGuid():N}.csv");
        File.WriteAllText(file, ImportFixtures.Caldwell);
        try
        {
            _dialogs.ImportFiles.Enqueue([file]);
            await _vm.ImportCommand.ExecuteAsync(ImportDevice.Caldwell);
        }
        finally
        {
            File.Delete(file);
        }
        Assert.Equal(["Import Caldwell readings (*.csv)…"], _dialogs.ImportTitles);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "Caldwell 1", "Caldwell 2"], Stored.Charges.Select(c => c.Name));
        Assert.Contains(_vm.Rows, r => r.Property == "Caldwell 2");
        Assert.Single(LoadAppendix.Read(_doc).OfType<MeasurementTab>());   // into this tab, no new one
        _doc.Undo();
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Stored.Charges.Select(c => c.Name));
    }

    [SampleFact]
    public async Task Import_FromTheGallery_AddsBelowTheChargesAlreadyInTheTab_WithoutAFileDialog()
    {
        GalleryEdit.AddPicturesTab(_doc, "Files", GalleryEdit.File("a.csv", System.Text.Encoding.UTF8.GetBytes(ImportFixtures.Caldwell)));
        var pick = _vm.MenuFor(null)[^2].Children![0].Children![1].Children!.Single();
        await _vm.ImportFromGalleryCommand.ExecuteAsync(pick.Parameter);
        Assert.Empty(_dialogs.ImportTitles);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3", "Caldwell 1", "Caldwell 2"], Stored.Charges.Select(c => c.Name));
        Assert.Empty(_dialogs.Errors);
    }

    [SampleFact]
    public void Menu_EmptyTab_AfterPaste()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), "<appendix><Measurement index=\"1\" title=\"M\" /></appendix>");
        var vm = new MeasurementTabViewModel(doc, (MeasurementTab)LoadAppendix.Read(doc)[0], () => _units, _dialogs);
        Assert.Equal(["Sort ascending", "Sort descending", "Paste", "Import", "Chrono vs. simulation…"], vm.MenuFor(null).Select(i => AltText.Plain(i.Header)));
        Assert.False(vm.MenuFor(null).Single(i => AltText.Plain(i.Header) == "Chrono vs. simulation…").IsEnabled);   // nothing measured
    }

    [SampleFact]
    public void ChronoVsSim_OffWithoutSettings()
    {
        Assert.False(_vm.MenuFor(_vm.Rows[1]).Single(i => AltText.Plain(i.Header) == "Chrono vs. simulation…").IsEnabled);
        _vm.ChronoVsSimCommand.Execute(null);
        Assert.Empty(_dialogs.ChronoVsSims);
    }

    [SampleFact]
    public async Task ChronoVsSim_OpensTheWindow_OnTheMeasuredCharges()
    {
        var vm = new MeasurementTabViewModel(_doc, Stored, () => _units, _dialogs, settings: () => new Grt.Engine.Settings());
        var item = vm.MenuFor(null).Single(i => AltText.Plain(i.Header) == "Chrono vs. simulation…");
        Assert.True(item.IsEnabled);
        item.Command!.Execute(item.Parameter);
        var window = Assert.Single(_dialogs.ChronoVsSims);
        Assert.EndsWith(".grtload", window.Title);
        Assert.Equal("ft/s", window.VelocityUnit);
        await window.Ready;
        Assert.Equal(["40.0 gr", "39.5 gr"], window.Rows.Select(r => r.Name));   // Charge 3 has no velocities
    }

    [SampleFact]
    public async Task ChronoVsSim_Save_PutsEachPictureInANewChronoVsSimTab()
    {
        var vm = new MeasurementTabViewModel(_doc, Stored, () => _units, _dialogs, settings: () => new Grt.Engine.Settings());
        vm.ChronoVsSimCommand.Execute(null);
        var window = Assert.Single(_dialogs.ChronoVsSims);
        await window.Ready;
        Assert.True(window.CanSave);
        var before = LoadAppendix.Read(_doc).OfType<GalleryTab>().Count();
        window.Save(Png(40, 30));
        Assert.Equal(Strings.Get("ChronoVsSim_Saved"), window.SaveStatus);
        var tab = LoadAppendix.Read(_doc).OfType<GalleryTab>().Last();
        Assert.Equal("Chrono vs Sim", tab.Title);
        var item = Assert.Single(tab.Items);
        Assert.Equal("Chrono vs Sim V₀.jpg", item.Name);
        Assert.Equal((40, 30), (item.Width, item.Height));

        // a second save, with a Chrono vs Sim tab already there, makes another one
        window.Save(Png(30, 20));
        var tabs = LoadAppendix.Read(_doc).OfType<GalleryTab>().ToList();
        Assert.Equal(before + 2, tabs.Count);
        Assert.Equal(["Chrono vs Sim", "Chrono vs Sim"], tabs.TakeLast(2).Select(t => t.Title));
        Assert.Equal((40, 30), (Assert.Single(tabs[^2].Items).Width, tabs[^2].Items[0].Height));
        Assert.Equal((30, 20), (Assert.Single(tabs[^1].Items).Width, tabs[^1].Items[0].Height));

        _doc.Locked = true;
        window.Save(Png(40, 30));
        Assert.Equal(Strings.Get("ChronoVsSim_NotSaved"), window.SaveStatus);
    }

    static byte[] Png(int w, int h)
    {
        using var b = new SkiaSharp.SKBitmap(w, h);
        b.Erase(SkiaSharp.SKColors.Red);
        using var data = b.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [SampleFact]
    public void Locked_NothingWrites()
    {
        _doc.Locked = true;
        _vm.Refresh();
        Assert.False(_vm.CanEditCell(_vm.Rows[1], MeasurementField.Name));
        Assert.True(_vm.Commit(_vm.Rows[1], MeasurementField.Name, "x"));   // closes the box, writes nothing
        _vm.AddChargeCommand.Execute(null);
        _vm.SortDescendingCommand.Execute(null);
        _vm.ToggleExcludedCommand.Execute(_vm.Rows[4]);
        Assert.All(_vm.MenuFor(_vm.Rows[1]).Skip(3).Where(i => AltText.Plain(i.Header) is not ("Copy" or "Chrono vs. simulation…")), i => Assert.False(i.IsEnabled));
        Assert.False(_vm.MenuFor(_vm.Rows[1])[1].IsEnabled);   // Show Tracking Diagram writes
        _doc.Locked = false;
        Assert.False(_doc.CanUndo);
        Assert.Equal(["40.0 gr", "39.5 gr", "Charge 3"], Stored.Charges.Select(c => c.Name));
    }

    [SampleFact]
    public void Sort_OnAStaleTab_OrdersByTheDocumentsMasses()
    {
        // The document changes behind the view model (no Refresh): "39.5 gr" becomes the heaviest charge
        var tab = LoadAppendix.Element(_doc, MeasurementFixture.Position)!;
        _doc.SetAppendixTab(MeasurementFixture.Position, MeasurementEdit.SetChargeMass(tab, 1, 0.1));
        _vm.SortAscendingCommand.Execute(null);
        Assert.Equal(["Charge 3", "40.0 gr", "39.5 gr"], Stored.Charges.Select(c => c.Name));
        Assert.Equal([true, true, false], _vm.Rows.Where(r => r.IsCharge).Select(ShotsShown));
    }

    [SampleFact]
    public void FailedMove_LeavesTheViewStateAlone()
    {
        // Charge 3 is deleted behind the view model; its stale row still moves up, so the document write throws
        var tab = LoadAppendix.Element(_doc, MeasurementFixture.Position)!;
        _doc.SetAppendixTab(MeasurementFixture.Position, MeasurementEdit.DeleteCharge(tab, 2));
        _vm.MoveUpCommand.Execute(Row("Charge 3"));   // writes nothing, does not throw
        _vm.ToggleCommand.Execute(_vm.Rows.First(r => r.IsShot && r.HasTrack));   // rebuilds the rows from the view state
        Assert.Equal([true, false, true], _vm.Rows.Where(r => r.IsCharge).Select(ShotsShown));
    }

    [SampleFact]
    public void Chart_PictureFollowsTheTab()
    {
        var p = _vm.Picture!;
        Assert.Equal("Imported Sessions", p.Title);
        Assert.Equal(3, p.Charges.Count);
        Assert.Equal(ChartMode.VP, p.Mode);
        Assert.Equal(["v:p", "v~p", "v", "p"], _vm.ModeButtons.Select(b => b.Label));
        Assert.Equal(["40.00", "39.50", "39.50"], _vm.ChargeButtons.Select(b => b.Label));
        _vm.Commit(_vm.Rows[2], MeasurementField.Value, "2700");
        Assert.Equal(822.96, _vm.Picture!.Charges[0].Shots[0].VelocityMs, 9);
    }

    [SampleFact]
    public void Chart_ModeAndFocus()
    {
        _vm.SetModeCommand.Execute(_vm.ModeButtons[2]);
        Assert.Equal(ChartMode.V, _vm.Picture!.Mode);
        Assert.True(_vm.ModeButtons[2].IsSelected);
        _vm.FocusChargeCommand.Execute(_vm.ChargeButtons[0]);   // one selection over the strip, as GRT's ChartFocusIdx
        Assert.Equal(0, _vm.Picture!.Focus);
        Assert.Equal("40.0 gr - hot day", _vm.Picture.Title);
        Assert.Equal([true, false, false], _vm.ChargeButtons.Select(b => b.IsSelected));
        Assert.All(_vm.ModeButtons, b => Assert.False(b.IsSelected));
        _vm.FocusChargeCommand.Execute(_vm.ChargeButtons[0]);   // a second press keeps it
        Assert.Equal(0, _vm.Picture!.Focus);
        _vm.FocusChargeCommand.Execute(_vm.ChargeButtons[1]);
        Assert.Equal("39.5 gr", _vm.Picture!.Title);   // no note, no " - "
        _vm.SetModeCommand.Execute(_vm.ModeButtons[1]);
        Assert.Equal(-1, _vm.Picture!.Focus);
        Assert.Equal("Imported Sessions", _vm.Picture.Title);
        Assert.Equal([false, true, false, false], _vm.ModeButtons.Select(b => b.IsSelected));
        Assert.All(_vm.ChargeButtons, b => Assert.False(b.IsSelected));
        _vm.FocusChargeCommand.Execute(_vm.ChargeButtons[1]);
        Assert.False(_doc.CanUndo);   // mode and focus are view state, never written
        _vm.SortAscendingCommand.Execute(null);
        Assert.Equal(-1, _vm.Focus);
    }

    [SampleFact]
    public void StaleRows_OnEveryCommand_WriteNothingAndDoNotThrow()
    {
        // Charge 3 is deleted behind the view model; its rows are still shown
        var tab = LoadAppendix.Element(_doc, MeasurementFixture.Position)!;
        _doc.SetAppendixTab(MeasurementFixture.Position, MeasurementEdit.DeleteCharge(tab, 2));
        var after = LoadAppendix.Element(_doc, MeasurementFixture.Position)!.ToString();
        var charge = Row("Charge 3");
        var shot = _vm.Rows.First(r => r.IsShot && r.ChargeIndex == 0 && r.ShotIndex == 2);
        _vm.AddShotCommand.Execute(charge);
        _vm.MoveUpCommand.Execute(charge);
        _vm.MoveDownCommand.Execute(charge);
        // and the third shot of charge 1 is deleted behind it
        _doc.SetAppendixTab(MeasurementFixture.Position, MeasurementEdit.DeleteShot(LoadAppendix.Element(_doc, MeasurementFixture.Position)!, 0, 2));
        after = LoadAppendix.Element(_doc, MeasurementFixture.Position)!.ToString();
        _vm.ToggleExcludedCommand.Execute(shot);
        Assert.Equal(after, LoadAppendix.Element(_doc, MeasurementFixture.Position)!.ToString());
    }

    [SampleFact]
    public void LockArrivingDuringTheEdit_WritesNothing_AndDoesNotRunOnWritten()
    {
        var before = LoadAppendix.Element(_doc, MeasurementFixture.Position)!.ToString();
        var ran = false;
        var ok = _vm.Write(t =>
        {
            _doc.Locked = true;   // after the CanEdit check
            return MeasurementEdit.AddCharge(t);
        }, () => ran = true);
        Assert.False(ok);
        Assert.False(ran);
        Assert.Equal(before, LoadAppendix.Element(_doc, MeasurementFixture.Position)!.ToString());
    }

    // GRT's ruler on a charge's mass and a shot's velocity and pressure cycles that cell's unit key
    [SampleTheory]
    [InlineData(1, MeasurementField.Value, "charge", Quantity.Mass, " g")]
    [InlineData(2, MeasurementField.Value, "velocity", Quantity.Velocity, " m/s")]
    [InlineData(2, MeasurementField.Pressure, "pressure", Quantity.Pressure, " bar")]
    public void Ruler_CyclesTheCellsUnitKey(int row, MeasurementField field, string key, Quantity q, string shown)
    {
        Assert.True(_vm.HasRuler(_vm.Rows[row], field));
        _vm.CycleUnit(_vm.Rows[row], field);
        Assert.NotNull(_units.Chosen(key, q));
        _vm.Refresh();
        var r = _vm.Rows[row];
        Assert.EndsWith(shown, field == MeasurementField.Pressure ? r.Pressure : r.Value);
        Assert.False(_doc.CanUndo);   // units are not part of the load
    }

    [SampleFact]
    public void Ruler_OnlyOnMassVelocityAndPressure()
    {
        Assert.False(_vm.HasRuler(_vm.Rows[0], MeasurementField.Value));
        Assert.False(_vm.HasRuler(_vm.Rows[1], MeasurementField.Pressure));
        Assert.False(_vm.HasRuler(_vm.Rows[2], MeasurementField.Note));
        Assert.False(_vm.HasRuler(_vm.Rows.First(r => r.IsStat), MeasurementField.Value));
    }

    [SampleFact]
    public void VelocityAndPressureKeys_DriveTheTableAndChart()
    {
        _units = UnitSet.Imperial.With("velocity", UnitCatalog.MetrePerSecond).With("pressure", UnitCatalog.Bar);
        _vm.Refresh();
        Assert.Equal("800.0 m/s", _vm.Rows[2].Value);
        Assert.Equal("0 bar", _vm.Rows[2].Pressure);
        Assert.Equal("40.00 gr", _vm.Rows[1].Value);
        Assert.True(_vm.Commit(_vm.Rows[2], MeasurementField.Value, "820"));
        Assert.Equal(820, Stored.Charges[0].Shots[0].VelocityMs, 9);
    }

    // GRT's blue "..." on a charge's or shot's note opens "Edit value: <name>"
    [SampleFact]
    public async Task EditNote_AsksInTheTextEditor_AndStoresTheAnswer()
    {
        _dialogs.OnEditText = t => t + "\nwindy";
        await _vm.EditNoteCommand.ExecuteAsync(_vm.Rows[1]);
        Assert.Equal(("Edit value: 40.0 gr", "hot day"), _dialogs.TextEdits.Single());
        Assert.Equal("hot day\nwindy", Stored.Charges[0].Note);
        await _vm.EditNoteCommand.ExecuteAsync(_vm.Rows[2]);
        Assert.Equal("Edit value: Shot #1", _dialogs.TextEdits[1].Title);
        Assert.Equal("\nwindy", Stored.Charges[0].Shots[0].Note);
    }

    [SampleFact]
    public async Task EditNote_CancelOrStatsRow_WritesNothing()
    {
        await _vm.EditNoteCommand.ExecuteAsync(_vm.Rows[1]);   // OnEditText null: cancel
        await _vm.EditNoteCommand.ExecuteAsync(_vm.Rows.First(r => r.IsStat));
        Assert.Single(_dialogs.TextEdits);
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void EditMarks_FollowTheEditableCells()
    {
        foreach (var r in _vm.Rows)
            foreach (var f in Enum.GetValues<MeasurementField>())
                Assert.Equal(_vm.CanEditCell(r, f), r.IsEditable(f));
        Assert.True(_vm.Rows[1].HasNoteButton);
        Assert.True(_vm.Rows[2].HasNoteButton);
        Assert.False(_vm.Rows.First(r => r.IsStat).HasNoteButton);
    }

    [SampleFact]
    public void Bands_AlternateShotsAndStats_AsGrt()
    {
        Assert.Equal([false, true, false], _vm.Rows.Where(r => r.IsShot).Select(r => r.IsOdd));
        Assert.Equal([false, true, false, true, false, true], _vm.Rows.Where(r => r.IsStat).Select(r => r.IsOdd));
        Assert.Equal([false, true, false], _vm.Rows.Where(r => r.IsCharge).Select(r => r.IsOdd));
    }

    // The fold arrow: the charge down to its name line, whatever Show Shots / Show Summary say; they are not changed
    [SampleFact]
    public void Arrow_FoldsToTheNameLine_UnfoldFollowsTheTicks()
    {
        var all = _vm.Rows.ToList();
        _vm.ToggleSummaryCommand.Execute(Charge(0));   // shots only
        var shotsOnly = _vm.Rows.ToList();

        _vm.ToggleCommand.Execute(Charge(0));
        Assert.DoesNotContain(_vm.Rows, r => r.ChargeIndex == 0 && !r.IsCharge);   // shots, stats and diagram
        Assert.False(Charge(0).IsExpanded);
        Assert.True(Stored.Charges[0].Folded);
        Assert.True(Stored.Charges[0].Expanded);
        Assert.False(Stored.Charges[0].ShowStats);
        // the ticks still work on their own while folded, and show at the unfold
        _vm.ToggleSummaryCommand.Execute(Charge(0));
        Assert.DoesNotContain(_vm.Rows, r => r.ChargeIndex == 0 && r.IsStat);

        _vm.ToggleCommand.Execute(Charge(0));
        Assert.False(Stored.Charges[0].Folded);
        Assert.Equal(all, _vm.Rows);
        Assert.NotEqual(shotsOnly, all);
    }

    [SampleFact]
    public void Folded_IsStored_AReopenShowsIt_UndoUnfolds()
    {
        var before = _vm.Rows.Count;
        _vm.ToggleCommand.Execute(Charge(0));
        var reopened = new MeasurementTabViewModel(_doc, Stored, () => _units, _dialogs);
        Assert.Equal(_vm.Rows, reopened.Rows);
        _doc.Undo();
        _vm.Refresh();
        Assert.False(Stored.Charges[0].Folded);
        Assert.Equal(before, _vm.Rows.Count);
        Assert.False(_doc.CanUndo);   // one undo step
    }

    // A file from before the fold arrow had its own state: no "folded", so the two ticks alone decide, as before
    [SampleFact]
    public void OldFile_WithoutFolded_OpensAsBefore_AndUnfoldingLeavesNoAttribute()
    {
        Assert.All(Stored.Charges, c => Assert.False(c.Folded));
        Assert.All(_vm.Rows.Where(r => r.IsCharge), r => Assert.True(r.IsExpanded));
        Assert.Contains(_vm.Rows, r => r.ChargeIndex == 0 && r.IsShot);
        Assert.DoesNotContain(_vm.Rows, r => r.ChargeIndex == 1 && !r.IsCharge);   // both ticks off in the file
        _vm.ToggleCommand.Execute(Charge(0));
        _vm.ToggleCommand.Execute(Charge(0));
        Assert.Null(LoadAppendix.Element(_doc, MeasurementFixture.Position)!.Elements("charge").First().Attribute("folded"));
    }

    [SampleFact]
    public void CollapseAll_ExpandAll_EveryCharge_OneUndoStepEach()
    {
        var before = _vm.Rows.ToList();
        _vm.ToggleCommand.Execute(Charge(1));   // a mix
        _vm.CollapseAllCommand.Execute(null);
        Assert.Equal([MeasurementRowKind.Header, MeasurementRowKind.Charge, MeasurementRowKind.Charge, MeasurementRowKind.Charge],
            _vm.Rows.Select(r => r.Kind));
        Assert.All(Stored.Charges, c => Assert.True(c.Folded));
        _vm.ExpandAllCommand.Execute(null);
        Assert.Equal(before, _vm.Rows);
        Assert.All(Stored.Charges, c => Assert.False(c.Folded));

        _doc.Undo();   // the unfold, in one step
        _vm.Refresh();
        Assert.All(Stored.Charges, c => Assert.True(c.Folded));
        Assert.Equal(4, _vm.Rows.Count);
    }

    // one button: while any charge is open it collapses them all, when all are collapsed it expands them
    [SampleFact]
    public void ToggleAll_CollapsesWhileAnyIsOpen_ThenExpands()
    {
        Assert.False(_vm.AllCollapsed);
        Assert.Equal(Strings.Get("Meas_CollapseAll"), _vm.ToggleAllTip);
        _vm.ToggleCommand.Execute(Charge(1));   // a mix: still "collapse all"
        Assert.False(_vm.AllCollapsed);
        _vm.ToggleAllCommand.Execute(null);
        Assert.True(_vm.AllCollapsed);
        Assert.All(Stored.Charges, c => Assert.True(c.Folded));
        Assert.Equal(Strings.Get("Meas_ExpandAll"), _vm.ToggleAllTip);
        _vm.ToggleAllCommand.Execute(null);
        Assert.False(_vm.AllCollapsed);
        Assert.All(Stored.Charges, c => Assert.False(c.Folded));
    }

    [SampleFact]
    public void CollapseAll_NothingToDo_NoUndoStep_LockedOnlyTheView()
    {
        _vm.ExpandAllCommand.Execute(null);
        Assert.False(_doc.CanUndo);
        _doc.Locked = true;
        _vm.Refresh();
        _vm.CollapseAllCommand.Execute(null);
        Assert.Equal(4, _vm.Rows.Count);
        _vm.Refresh();
        Assert.Equal(4, _vm.Rows.Count);   // kept
        Assert.All(Stored.Charges, c => Assert.False(c.Folded));
        Assert.False(_doc.CanUndo);
    }

    [SampleFact]
    public void Folded_GoesWithItsCharge_AndAGivenShotUnfoldsIt()
    {
        _vm.ToggleCommand.Execute(Charge(0));
        _vm.MoveDownCommand.Execute(Charge(0));
        Assert.Equal([true, false, true], _vm.Rows.Where(r => r.IsCharge).Select(r => r.IsExpanded));
        _vm.AddShotCommand.Execute(Charge(1));
        Assert.True(Charge(1).IsExpanded);
        Assert.False(Stored.Charges[1].Folded);
        Assert.Equal(4, _vm.Rows.Count(r => r.ChargeIndex == 1 && r.IsShot));
    }

    MeasurementRow Charge(int c) => _vm.Rows.Single(r => r.IsCharge && r.ChargeIndex == c);
    MeasurementRow Shot(int c, int s) => _vm.Rows.Single(r => r.IsShot && r.ChargeIndex == c && r.ShotIndex == s);
    (MeasurementRowKind, int, int, int)[] Keys(params MeasurementRow[] rows) => rows.Select(MeasurementTabViewModel.Key).ToArray();

    // Shift+click: every shot from the line last clicked, both ends included, across charges, in table order
    [SampleFact]
    public void ShiftSelect_Shots_FromTheLastClicked_EitherWay()
    {
        _vm.ToggleShotsCommand.Execute(Charge(1));
        _vm.SelectOnly(MeasurementTabViewModel.Key(Shot(0, 1)));
        Assert.True(_vm.SelectRange(Shot(1, 1)));
        Assert.Equal(Keys(Shot(0, 1), Shot(0, 2), Shot(1, 0), Shot(1, 1)), _vm.Selection);
        Assert.True(_vm.SelectRange(Shot(0, 0)));   // the start stays
        Assert.Equal(Keys(Shot(0, 0), Shot(0, 1)), _vm.Selection);
        // Ctrl+click as before; the next range starts at it
        _vm.ToggleInSelection(Shot(1, 0));
        Assert.Equal(Keys(Shot(0, 0), Shot(0, 1), Shot(1, 0)), _vm.Selection);
        Assert.True(_vm.SelectRange(Shot(1, 1)));
        Assert.Equal(Keys(Shot(1, 0), Shot(1, 1)), _vm.Selection);
    }

    [SampleFact]
    public void ShiftSelect_Charges_AndNoneWithoutAStartOfItsKind()
    {
        Assert.False(_vm.SelectRange(Shot(0, 0)));   // nothing clicked yet
        _vm.SelectOnly(MeasurementTabViewModel.Key(Charge(2)));
        Assert.False(_vm.SelectRange(Shot(0, 0)));   // one kind at a time
        Assert.Equal(Keys(Charge(2)), _vm.Selection);
        Assert.True(_vm.SelectRange(Charge(0)));
        Assert.Equal(Keys(Charge(0), Charge(1), Charge(2)), _vm.Selection);
        Assert.False(_vm.SelectRange(_vm.Rows[0]));

        // a start the fold hid: a plain click again
        _vm.SelectOnly(MeasurementTabViewModel.Key(Shot(0, 0)));
        _vm.ToggleCommand.Execute(Charge(0));
        _vm.ToggleShotsCommand.Execute(Charge(1));
        Assert.False(_vm.SelectRange(Shot(1, 0)));
        _vm.SelectOnly(null);
        Assert.False(_vm.SelectRange(Shot(1, 0)));
    }

    // the charge's content button shows its shots (IsExpanded says whether the charge is folded)
    static bool ShotsShown(MeasurementRow charge) => charge.Content is ChargeContent.Both or ChargeContent.ShotsOnly;
}
