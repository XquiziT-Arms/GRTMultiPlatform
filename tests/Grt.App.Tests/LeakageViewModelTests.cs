// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public sealed class LeakageViewModelTests : IDisposable
{
    /// <summary>A: gap at 50.514 mm, 0.15 wide; B: round hole at 300 mm, ∅ 2. Dz 6.7056, xe 599.9988, path from 40.5094 mm.</summary>
    const string Leak031 = "031 leak gap and round hole";
    const string NoLeaks = "000 6.5 CM 144 H4350";
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    public void Dispose() => _ws.Dispose();

    LoadDocument Open(string name = Leak031) => _ws.Open(Samples.Load(name));
    LeakageViewModel Metric(LoadDocument doc) => new(doc, UnitCatalog.Millimetre, UnitCatalog.SquareMillimetre, _dialogs);
    LeakageViewModel Imperial(LoadDocument doc) => new(doc, UnitCatalog.Inch, UnitCatalog.SquareInch, _dialogs);
    /// <summary>The load's leaks as the solver reads them; null when it has no group.</summary>
    static List<Leak>? Leaks(LoadDocument doc) => doc.ToEngineInputs().W.Leakage;
    static string Err(params string[] keys) => string.Join("\n", keys.Select(k => Strings.Get("Leak_Err_" + k)));

    [SampleFact]
    public void Opens_031_Metric()
    {
        var vm = Metric(Open());
        Assert.Equal(["A", "B"], vm.Items.Select(i => i.Name));
        Assert.Equal(["Cylinder gap", "Round hole"], vm.Items.Select(i => i.TypeName));
        Assert.Equal(["50.514", "300"], vm.Items.Select(i => i.PositionText));
        Assert.Equal(["0.15", "2"], vm.Items.Select(i => i.WidthText));
        Assert.Equal(["0", "0"], vm.Items.Select(i => i.HeightText));
        Assert.Equal(["3.16", "3.142"], vm.Items.Select(i => i.AreaText));   // 2π·3.3528·0.15 = 3.15994, π·1² (Stage A)
        Assert.All(vm.Items, i => { Assert.False(i.HasError); Assert.Equal("", i.ErrorText); });
        Assert.Equal(("mm", "mm²"), (vm.Items[0].LengthUnit, vm.Items[0].AreaUnit));
        Assert.Same(vm.Items[0], vm.Selected);
        Assert.True(vm.IsNotesPage);
    }

    [SampleFact]
    public void Opens_031_Imperial()
    {
        var vm = Imperial(Open());
        Assert.Equal(["1.9887", "11.811"], vm.Items.Select(i => i.PositionText));
        Assert.Equal(["0.0059", "0.0787"], vm.Items.Select(i => i.WidthText));
        Assert.Equal(["0.0049", "0.0049"], vm.Items.Select(i => i.AreaText));
        Assert.Equal(("in", "in²"), (vm.Items[0].LengthUnit, vm.Items[0].AreaUnit));
    }

    [SampleFact]
    public void Notes_GateTheEditor()
    {
        var vm = Metric(Open());
        Assert.False(vm.NextCommand.CanExecute(null));
        vm.Understood = true;
        Assert.True(vm.NextCommand.CanExecute(null));
        vm.NextCommand.Execute(null);
        Assert.True(vm.IsEditorPage);
        Assert.False(vm.IsNotesPage);
        vm.ShowInfoCommand.Execute(null);
        Assert.Equal(0, vm.Page);
        Assert.True(vm.Understood);
    }

    [SampleFact]
    public void Add_NamesInOrder_AppendsAndSelects()
    {
        var vm = Metric(Open(NoLeaks));
        Assert.Empty(vm.Items);
        Assert.Null(vm.Selected);
        vm.AddCommand.Execute(Leak.Gap);
        vm.AddCommand.Execute(Leak.HoleRound);
        Assert.Equal(["A", "B"], vm.Items.Select(i => i.Name));
        Assert.Same(vm.Items[1], vm.Selected);
        Assert.Equal("Round hole", vm.Selected!.TypeName);
        Assert.Equal(Err("position", "width"), vm.Selected.ErrorText);   // a new leak is all zeros
        Assert.True(vm.Selected.HasError);
    }

    [SampleFact]
    public void ChangeType_Recomputes()
    {
        var vm = Metric(Open());
        vm.Select(1);
        vm.Selected!.WidthText = "4";
        Assert.Equal("12.566", vm.Selected.AreaText);
        vm.ChangeTypeCommand.Execute(Leak.HoleSquare);
        Assert.Equal("Square hole", vm.Selected.TypeName);
        Assert.Equal(Err("height"), vm.Selected.ErrorText);
        Assert.Equal("0", vm.Selected.AreaText);
        vm.Selected.HeightText = "1";
        Assert.Equal("4", vm.Selected.AreaText);
        Assert.False(vm.Selected.HasError);
    }

    [SampleFact]
    public async Task Delete_OnlyAfterTheConfirm_ThenSelectsTheNext()
    {
        var vm = Metric(Open());
        _dialogs.Confirms.Enqueue(false);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal("Delete A?", Assert.Single(_dialogs.Asked));
        Assert.Equal(2, vm.Items.Count);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["B"], vm.Items.Select(i => i.Name));
        Assert.Same(vm.Items[0], vm.Selected);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(vm.Items);
        Assert.Null(vm.Selected);
        Assert.False(vm.HasSelected);
    }

    [SampleFact]
    public async Task Delete_TheLast_SelectsThePrevious()
    {
        var vm = Metric(Open());
        vm.Select(1);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal("A", vm.Selected!.Name);
    }

    [SampleFact]
    public void Boxes_NumberEmptyJunk()
    {
        var a = Metric(Open()).Items[0];
        a.WidthText = "0,25";
        Assert.Equal(0.00025, a.Leak.Width, 12);
        Assert.False(a.WidthInvalid);
        a.WidthText = "abc";
        Assert.True(a.WidthInvalid);
        Assert.Equal(0.00025, a.Leak.Width, 12);   // the value is kept
        a.WidthText = "";
        Assert.False(a.WidthInvalid);
        Assert.Equal(0, a.Leak.Width);
        Assert.Equal(Err("width"), a.ErrorText);
        a.WidthText = "0.2";
        Assert.Equal(0.0002, a.Leak.Width, 12);
        Assert.False(a.HasError);
    }

    [SampleFact]
    public void Position_OutsideTheBulletPath_IsAnError()
    {
        var a = Metric(Open()).Items[0];
        a.PositionText = "30";        // the path starts at 48.514 − 8.0046 = 40.5094 mm
        Assert.Equal(Err("position"), a.ErrorText);
        a.PositionText = "599.95";    // + 0.15 runs past the muzzle at 599.9988
        Assert.Equal(Err("position"), a.ErrorText);
        a.PositionText = "41";
        Assert.False(a.HasError);
    }

    [SampleFact]
    public void Picture_FollowsTheSelectionAndTheEdits()
    {
        var vm = Metric(Open());
        var p = vm.Picture!;
        Assert.Equal(0.0067056, p.Dz, 9);
        Assert.Equal(0.5999988, p.Xe, 9);
        Assert.Equal(0.0405094, p.PathStart, 9);
        Assert.Equal(0, p.Selected);
        Assert.Equal(["A", "B"], p.Leaks.Select(l => l.Name));
        vm.Select(1);
        Assert.Equal(1, vm.Picture!.Selected);
        vm.Items[1].Name = "Port";
        vm.Items[1].PositionText = "30";
        Assert.Equal("Port", vm.Picture!.Leaks[1].Name);
        Assert.Equal(0.03, vm.Picture.Leaks[1].Position, 12);
        Assert.True(vm.Picture.Leaks[1].HasError);
        vm.Select(7);
        Assert.Equal(1, vm.Picture!.Selected);   // out of range: unchanged
    }

    /// <summary>GRT leaves leaks with errors out of the simulation; the editor says so.</summary>
    [SampleFact]
    public void ErrorNote_CountsLeaksWithErrors()
    {
        var vm = Metric(Open());
        Assert.Equal("", vm.ErrorNote);
        vm.AddCommand.Execute(Leak.Gap);   // a new leak is all zeros
        Assert.Equal(Strings.Format("Leak_ErrorsIgnored", 1), vm.ErrorNote);
        vm.Items[^1].WidthText = "1";
        vm.Items[^1].PositionText = "30";
        if (!vm.Items[^1].HasError) Assert.Equal("", vm.ErrorNote);
    }

    [SampleFact]
    public void Edits_StayInTheEditor_UntilApply()
    {
        var doc = Open();
        var vm = Metric(doc);
        vm.Items[0].WidthText = "1";
        vm.Items[0].Name = "Gap";
        vm.AddCommand.Execute(Leak.Gap);
        Assert.Equal(2, Leaks(doc)!.Count);
        Assert.Equal(0.00015, Leaks(doc)![0].Width, 12);
        Assert.False(doc.CanUndo);
    }

    [SampleFact]
    public void Apply_WritesTheGroup_AndOneUndoTakesItBack()
    {
        var doc = Open();
        var vm = Metric(doc);
        vm.Items[1].WidthText = "4";
        vm.AddCommand.Execute(Leak.Slot);
        vm.Apply();
        var leaks = Leaks(doc)!;
        Assert.Equal(["A", "B", "C"], leaks.Select(l => l.Name));
        Assert.Equal(0.004, leaks[1].Width, 12);
        Assert.Equal(Leak.Slot, leaks[2].Type);
        Assert.True(doc.Changed);
        doc.Undo();
        Assert.Equal(["A", "B"], Leaks(doc)!.Select(l => l.Name));
        Assert.Equal(0.002, Leaks(doc)![1].Width, 12);
        Assert.False(doc.CanUndo);
    }

    [SampleFact]
    public async Task Apply_EmptyList_RemovesTheGroup()
    {
        var doc = Open();
        var vm = Metric(doc);
        _dialogs.Confirms.Enqueue(true);
        _dialogs.Confirms.Enqueue(true);
        await vm.DeleteCommand.ExecuteAsync(null);
        await vm.DeleteCommand.ExecuteAsync(null);
        vm.Apply();
        Assert.Null(Leaks(doc));
        doc.Undo();
        Assert.Equal(2, Leaks(doc)!.Count);
        Assert.False(doc.CanUndo);
    }

    [SampleFact]
    public void Box_BackToItsShownText_KeepsTheStoredValue()
    {
        var doc = Open();
        var vm = Imperial(doc);
        var a = vm.Items[0];
        a.PositionText = "1.99";
        a.PositionText = "1.9887";         // as shown: 50.514 mm, not 1.9887 in (50.51298 mm)
        Assert.Equal(0.050514, a.Leak.Position, 12);
        a.WidthText = "";
        a.WidthText = "0.0059";            // likewise 0.15 mm
        Assert.Equal(0.00015, a.Leak.Width, 12);
        Assert.Equal("", a.ErrorText);
        vm.Apply();
        Assert.False(doc.CanUndo);         // nothing changed
    }

    [SampleFact]
    public async Task Apply_NoChange_WritesNothing()
    {
        var doc = Open();
        Imperial(doc).Apply();             // the boxes show 1.9887 in; untouched, 50.514 mm is not rewritten
        var vm = Metric(doc);
        vm.Items[1].WidthText = "4";
        vm.Items[1].WidthText = "2";       // and back
        vm.Apply();
        Assert.False(doc.CanUndo);
        Assert.False(doc.Changed);

        var none = Open(NoLeaks);
        var added = Metric(none);
        added.AddCommand.Execute(Leak.Gap);
        _dialogs.Confirms.Enqueue(true);
        await added.DeleteCommand.ExecuteAsync(null);
        added.Apply();                     // no group before, none after
        Assert.False(none.CanUndo);
        Assert.Null(Leaks(none));
    }

    [Fact]
    public void NoCaliber_OpensAndSaves_TheLeakShowsTheError()
    {
        var doc = LoadDocument.CreateEmpty();
        var vm = Metric(doc);
        Assert.Equal(0, vm.Picture!.Dz);
        vm.AddCommand.Execute(Leak.Gap);
        Assert.Contains(Strings.Get("Leak_Err_Dz"), vm.Selected!.ErrorText);
        vm.Apply();
        Assert.Single(Leaks(doc)!);
    }
}
