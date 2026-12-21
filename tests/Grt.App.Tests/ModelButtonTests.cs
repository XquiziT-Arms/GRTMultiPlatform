// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The toolbar's one Model button always names the model in use ("Model: Gordon's" / "Model: Kolbe's") and
/// opens the Model panel (ModelPanelTests); Ctrl+B switches. The Extras menu has no model items
/// (ExtrasMenuModelTests).</summary>
[Collection("IconSet")]
public sealed class ModelButtonTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    Workspace Ws() { var w = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    (MainWindowViewModel Vm, MainWindow W, Button Button) Window(Workspace ws)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _own.Add(vm);
        var w = new MainWindow(vm, host: null) { Width = 1600 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (vm, w, w.Part<Button>("ModelButton"));
    }

    [Fact]
    public void Texts_AreShortForTheToolbar_AndSayGordonsReloadingTool()
    {
        Assert.Equal("Model: Gordon's", Strings.Get("Model_ButtonGordons"));
        Assert.Equal("Model: Kolbe's", Strings.Get("Model_ButtonKolbe"));
        Assert.Equal("The loads run with the model of Gordon's Reloading Tool. Click to change.", Strings.Get("Model_TipGordons"));
        Assert.Equal("The loads run with Kolbe's model. Click to change.", Strings.Get("Model_TipKolbe"));
        Assert.Equal("The model of Gordon's Reloading Tool", Strings.WithoutAccessKey(Strings.Get("Cmd_ModelGordons")));
        Assert.Equal("Kolbe's model", Strings.WithoutAccessKey(Strings.Get("Cmd_Bnp1Model")));
        Assert.Equal("Kolbe's model options", Strings.Get("Menu_Bnp1Options"));
        Assert.Equal("Calibration to velocity works only with the model of Gordon's Reloading Tool. In Kolbe's model, fit Ba to your loads in Extras ▸ Powder Calibration… instead, or switch the model to Gordon's to calibrate here.", Strings.Get("Obt_CalibrationBnp1"));
        Assert.Equal(ObtTool.CalibrationBnp1, Strings.Get("Obt_CalibrationBnp1"));
        var ours = new[] { "Model_ButtonGordons", "Model_ButtonKolbe", "Model_TipGordons", "Model_TipKolbe", "Cmd_ModelGordons", "Menu_Bnp1Options", "Obt_CalibrationBnp1", "Calibration_Bnp1Manual" };
        Assert.All(ours, k => Assert.DoesNotContain("GRT", Strings.Get(k)));
        Assert.All(ours, k => Assert.DoesNotContain("Classic", Strings.Get(k), StringComparison.OrdinalIgnoreCase));
        Assert.All(ours, k => Assert.DoesNotContain("Kolbe's model off", Strings.Get(k)));
    }

    [AvaloniaFact]
    public void ButtonLabelAndTip_FollowTheSetting_BothWays_GordonsByDefault()
    {
        var ws = Ws();
        var (vm, w, button) = Window(ws);
        try
        {
            Assert.False(vm.Bnp1Model);   // default unchanged: the model of Gordon's Reloading Tool
            Assert.Equal(InteriorModel.Grt, ws.Settings.Model);
            Assert.Equal(Strings.Get("Model_ButtonGordons"), button.Content);
            Assert.Equal(Strings.Get("Model_TipGordons"), ToolTip.GetTip(button));
            Assert.Equal(Strings.Get("Model_ButtonGordons"), AutomationProperties.GetName(button));
            Assert.Equal(Strings.Get("Model_TipGordons"), AutomationProperties.GetHelpText(button));

            vm.Bnp1Model = true;   // set elsewhere (Extras, Ctrl+B, another window): the button follows
            Assert.Equal(Strings.Get("Model_ButtonKolbe"), button.Content);
            Assert.Equal(Strings.Get("Model_TipKolbe"), ToolTip.GetTip(button));
            Assert.Equal(Strings.Get("Model_ButtonKolbe"), AutomationProperties.GetName(button));

            vm.Bnp1Model = false;
            Assert.Equal(Strings.Get("Model_ButtonGordons"), button.Content);
            Assert.Equal(Strings.Get("Model_TipGordons"), ToolTip.GetTip(button));
        }
        finally { w.Close(); }
    }

    // The Model panel's tests are in ModelPanelTests

    [AvaloniaFact]
    public void Keyboard_EnterOpensTheMenu_AndCtrlBStillSwitches()
    {
        var ws = Ws();
        var (vm, w, button) = Window(ws);
        try
        {
            Assert.True(button.Focusable);
            button.Focus();
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            Dispatcher.UIThread.RunJobs();
            Assert.True(button.Flyout!.IsOpen);
            button.Flyout.Hide();
            Dispatcher.UIThread.RunJobs();

            var ctrl = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            var ctrlB = w.KeyBindings.Single(k => k.Gesture.Equals(new KeyGesture(Key.B, ctrl)));
            ctrlB.Command!.Execute(null);
            Assert.True(vm.Bnp1Model);
            Assert.Equal(Strings.Get("Model_ButtonKolbe"), button.Content);
            ctrlB.Command.Execute(null);
            Assert.False(vm.Bnp1Model);
        }
        finally { w.Close(); }
    }

    [Fact]
    public void ARestart_StartsInGordonsModel()
    {
        var ws = Ws();
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm);
        vm.UseModelCommand.Execute("Bnp1");
        var saved = vm.LastOpen() with { Bnp1Model = true };   // as an older version saved it

        // Every start is Gordon's model alone, whatever the last session ran
        var ws2 = Ws();
        var vm2 = new MainWindowViewModel(ws2, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm2);
        vm2.LoadDrawingFlags(saved);
        Assert.False(vm2.Bnp1Model);
        Assert.Equal(InteriorModel.Grt, ws2.Settings.Model);
        Assert.Equal(Strings.Get("Model_ButtonGordons"), vm2.ModelButtonText);
        Assert.Equal(InteriorModel.Grt, Bnp1Startup.Settings(saved, Bnp1PowderStore.Load(Path.Combine(Directory.CreateTempSubdirectory("grt-test-").FullName, "p.json"))).Model);

        vm2.UseModelCommand.Execute("Bnp1");
        vm2.UseModelCommand.Execute("Grt");
        var back = vm2.LastOpen();
        Assert.Null(back.Bnp1Model);   // Gordon's is saved as before: no entry
        var vm3 = new MainWindowViewModel(Ws(), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(vm3);
        vm3.LoadDrawingFlags(back);
        Assert.False(vm3.Bnp1Model);
        Assert.Equal(Strings.Get("Model_ButtonGordons"), vm3.ModelButtonText);
    }

    /// <summary>The Model menu is the same switch as before: the engine settings it makes are those Ctrl+B made, so the
    /// results of either model do not change.</summary>
    [SampleFact]
    public void NoResultChanges_ForEitherModel()
    {
        Settings Via(Action<MainWindowViewModel> pick)
        {
            var ws = Ws();
            var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
            _own.Add(vm);
            pick(vm);
            return ws.Settings;
        }
        var doc = Ws().Open(Samples.First);
        double Peak(Settings s) => LadderDriver.Compute(doc.Snapshot(), s).Main.MaxPressure;

        var menuKolbe = Via(vm => vm.UseModelCommand.Execute("Bnp1"));
        var oldKolbe = Via(vm => vm.ToggleBnp1ModelCommand.Execute(null));
        Assert.Equal((oldKolbe.Model, oldKolbe.CompareGrt, oldKolbe.Bnp1HeatLoss, oldKolbe.Bnp1Covolume),
            (menuKolbe.Model, menuKolbe.CompareGrt, menuKolbe.Bnp1HeatLoss, menuKolbe.Bnp1Covolume));
        var powder = new Bnp1Powder(Bnp1Base.Single, 1.0e-8);
        Assert.Equal(Peak(oldKolbe with { Bnp1Powder = _ => powder }), Peak(menuKolbe with { Bnp1Powder = _ => powder }));

        var menuGordons = Via(vm => { vm.UseModelCommand.Execute("Bnp1"); vm.UseModelCommand.Execute("Grt"); });
        Assert.Equal(InteriorModel.Grt, menuGordons.Model);
        Assert.Equal(Peak(new Settings()), Peak(menuGordons));
    }
}
