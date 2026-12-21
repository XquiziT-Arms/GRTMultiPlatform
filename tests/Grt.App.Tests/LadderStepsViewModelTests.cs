// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.LogicalTree;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using System.Xml.Linq;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's "Loading ladder steps" dialog: custom, uneven ladder steps.</summary>
public class LadderStepsViewModelTests
{
    const double Grain = 0.00006479891;   // kg

    sealed class Fx : IDisposable
    {
        public readonly Workspace Ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
        public readonly LoadDocument Doc;
        public readonly FieldViewModel Mc, Laddermc;

        public Fx()
        {
            Doc = Ws.Open(Samples.Load(Samples.Ladder));   // 006: mc 58.1 gr, laddercnt 5, laddermc 0.1 gr
            Ws.SetUnits(UnitSet.Default);                  // charges in grains
            Mc = Field("mc"); Laddermc = Field("laddermc");
        }

        FieldViewModel Field(string name) => new(Doc,
            FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == name), () => Ws.Units);

        public LadderStepsViewModel Vm() => new(Doc, Mc, Laddermc);

        public IReadOnlyList<double> Grains() =>
            LadderDriver.StepCharges(Doc.ToEngineInputs().P, GrtLoad.LadderSteps(Doc.Snapshot())).Select(c => Math.Round(c / Grain, 6)).ToList();

        public void Dispose() => Ws.Dispose();
    }

    [SampleFact]
    public void UniformLoad_OpensAutomatically_MainRowShowsTheCharge()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        Assert.True(vm.IsAutomatic);
        Assert.False(vm.IsCustom);
        Assert.Equal(fx.Mc.DisplayUnit!.Symbol, vm.Unit);
        Assert.Equal((1, true, "Main charge", ""), (vm.Main.Number, vm.Main.IsMain, vm.Main.Label, vm.Main.GapText));
        Assert.Equal(fx.Mc.ShowBase(fx.Mc.BaseValue!.Value), vm.Main.ChargeText);
    }

    [SampleFact]
    public void Custom_ShowsOneGradationRowPerStep_GapLaddermc()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        Assert.Equal(4, vm.Steps.Count);
        Assert.Equal([2, 3, 4, 5], vm.Steps.Select(r => r.Number));
        Assert.All(vm.Steps, r => Assert.Equal("Gradation", r.Label));
        Assert.All(vm.Steps, r => Assert.Equal(fx.Mc.ShowBase(0.1 * Grain), r.GapText));
        Assert.Equal(fx.Mc.ShowBase(57.7 * Grain), vm.Steps[3].ChargeText);
    }

    [SampleFact]
    public void TypingACharge_SetsTheGap_AndLaterChargesFollow()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[1].ChargeText = "57.5";            // 58.0 → 57.5: gap 0.5
        Assert.Equal(fx.Mc.ShowBase(0.5 * Grain), vm.Steps[1].GapText);
        Assert.Equal(fx.Mc.ShowBase(57.4 * Grain), vm.Steps[2].ChargeText);
    }

    [SampleFact]
    public void TypingAGap_UpdatesTheCharges()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[0].GapText = "1";
        Assert.Equal(fx.Mc.ShowBase(57.1 * Grain), vm.Steps[0].ChargeText);
        Assert.Equal(fx.Mc.ShowBase(56.8 * Grain), vm.Steps[3].ChargeText);
    }

    [SampleFact]
    public void NotANumber_GoesBackToTheStoredValue()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        var was = vm.Steps[0].GapText;
        vm.Steps[0].GapText = "abc";
        Assert.Equal(was, vm.Steps[0].GapText);
    }

    [SampleFact]
    public void ApplyCustom_SavesTheSteps_AndLaddermcIsTheFirstGap_AsOneUndoStep()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[0].GapText = "0.3";
        vm.Steps[2].ChargeText = "57.0";             // 57.7 → 57.0
        Assert.True(vm.Apply());
        Assert.Equal([57.8, 57.7, 57.0, 56.9], fx.Grains());
        Assert.Equal(0.3, Math.Round(fx.Laddermc.BaseValue!.Value / Grain, 6));
        fx.Doc.Undo();
        Assert.Equal([58.0, 57.9, 57.8, 57.7], fx.Grains());
        Assert.Equal(0.1, Math.Round(fx.Laddermc.BaseValue!.Value / Grain, 6));
    }

    [SampleFact]
    public void SavedSteps_OpenCustom()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[3].GapText = "2";
        vm.Apply();
        var again = fx.Vm();
        Assert.True(again.IsCustom);
        Assert.Equal(fx.Mc.ShowBase(2 * Grain), again.Steps[3].GapText);
    }

    [SampleFact]
    public void ApplyAutomatically_ClearsTheSavedSteps()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[3].GapText = "2";
        vm.Apply();
        var back = fx.Vm();
        back.IsAutomatic = true;
        Assert.True(back.Apply());
        Assert.Equal([58.0, 57.9, 57.8, 57.7], fx.Grains());
        Assert.False(fx.Vm().IsCustom);
    }

    [SampleFact]
    public void SwitchingBackAndForth_KeepsTheEditedGaps()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[0].GapText = "0.5";
        vm.IsAutomatic = true;
        vm.IsCustom = true;
        Assert.Equal(fx.Mc.ShowBase(0.5 * Grain), vm.Steps[0].GapText);
    }

    [SampleFact]
    public void NoApply_WritesNothing_AndAutomaticallyOnAUniformLoadWritesNothing()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[0].GapText = "0.5";
        Assert.False(fx.Doc.CanUndo);
        Assert.True(fx.Vm().Apply());
        Assert.False(fx.Doc.CanUndo);
    }

    static XElement GrtSteps(params string[] grams) => new("laddersteps", grams.Select(g => new XElement("var",
        new XAttribute("name", "mcstep"), new XAttribute("value", g), new XAttribute("unit", "g"),
        new XAttribute("type", "decimal"), new XAttribute("descr", ""))));

    [SampleFact]
    public void ApplyWithNoEdits_OnGrtSavedSteps_WritesNothing()
    {
        using var fx = new Fx();
        fx.Doc.SetElement("propellant", GrtSteps("6.479891E-3", "6.479891E-3", "6.479891E-3", "6.479891E-3"));
        int writes = 0;
        fx.Doc.ValueChanged += (_, _, _) => writes++;
        var vm = fx.Vm();
        Assert.True(vm.IsCustom);
        Assert.True(vm.Apply());
        Assert.Equal(0, writes);
    }

    [SampleFact]
    public void Apply_RemovesTheOldEncodedStepsInput_InTheSameUndoStep()
    {
        using var fx = new Fx();
        var file = new XElement("ladderstepsfile", GrtSteps("0.006479891", "0.006479891", "0.006479891", "0.006479891"));
        fx.Doc.Set("propellant", "laddersteps", file.ToString());   // older form: the steps file, URL-encoded
        var vm = fx.Vm();
        Assert.True(vm.IsCustom);
        vm.Steps[0].GapText = "0.5";
        Assert.True(vm.Apply());
        Assert.Null(fx.Doc.Get("propellant", "laddersteps"));
        Assert.Equal([57.6, 57.5, 57.4, 57.3], fx.Grains());
        fx.Doc.Undo();
        Assert.NotNull(fx.Doc.Get("propellant", "laddersteps"));
        Assert.Equal([58.0, 57.9, 57.8, 57.7], fx.Grains());
    }

    [SampleFact]
    public void NoDisplayUnit_TypedValuesAreKg()
    {
        using var fx = new Fx();
        var def = FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "propellant" && f.Name == "mc");
        var bare = new FieldViewModel(fx.Doc, def with { Quantity = null }, () => fx.Ws.Units);
        var vm = new LadderStepsViewModel(fx.Doc, bare, fx.Laddermc) { IsCustom = true };
        Assert.Equal("kg", vm.Unit);
        vm.Steps[0].GapText = "0.0001";
        Assert.Equal(bare.ShowBase(0.0001), vm.Steps[0].GapText);
    }

    [SampleFact]
    public void Locked_Refuses_WithAnError()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        vm.IsCustom = true;
        vm.Steps[0].GapText = "0.5";
        fx.Doc.Locked = true;
        Assert.False(vm.Apply());
        Assert.NotNull(vm.Error);
        fx.Doc.Locked = false;
        Assert.Empty(GrtLoad.LadderSteps(fx.Doc.Snapshot())!);
        Assert.Equal(0.1, Math.Round(fx.Laddermc.BaseValue!.Value / Grain, 6));   // neither write went in
        Assert.False(fx.Doc.CanUndo);
    }

    [SampleFact]
    public void TheStarOnTheLadderGapRow_OpensTheDialog()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        var dialogs = new FakeDialogs();
        using var dvm = new DocumentViewModel(ws, doc, noDb, TestUserDb.Unused(), dialogs, a => a());
        var row = dvm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == "propellant" && f.Def.Name == "laddermc");
        Assert.True(row.HasAssist);
        row.Assist!.Execute(null);
        Assert.Single(dialogs.LadderSteps);
    }

    [SampleAvaloniaFact]
    public void Window_ShowsTheStepRows_InCustomOnly()
    {
        using var fx = new Fx();
        var vm = fx.Vm();
        var w = new LadderStepsWindow { DataContext = vm };
        w.Show();
        var list = w.FindControl<ItemsControl>("StepList")!;
        Assert.False(list.IsVisible);
        vm.IsCustom = true;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(list.IsVisible);
        Assert.Equal(8, list.GetLogicalDescendants().OfType<TextBox>().Count());   // gap + charge for 4 steps
        w.Close();
    }
}
