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

/// <summary>Extras ▸ BNP1 heat loss: a factor from 0 to 1 on P-Max's heat
/// loss, 1 by default, set like Compare with Gordon's Reloading Tool and kept in the session.</summary>
[Collection("IconSet")]
public sealed class Bnp1HeatLossTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    Workspace Ws() { var w = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    MainWindowViewModel Vm(Workspace ws, Bnp1PowderStore? store = null)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a()) { Bnp1Store = store };
        _own.Add(vm);
        return vm;
    }

    static Bnp1PowderStore Store() =>
        Bnp1PowderStore.Load(Path.Combine(Directory.CreateTempSubdirectory("grt-bnp1-").FullName, "bnp1-powders.json"));

    [Fact]
    public void Factor_IsOneByDefault_AndGoesToTheSettingsAndTheSeedSettings()
    {
        var ws = Ws();
        var store = Store();
        var vm = Vm(ws, store);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        Assert.Equal(1, vm.Bnp1HeatLoss);
        Assert.Equal(1, ws.Settings.Bnp1HeatLoss);
        vm.Bnp1Model = true;
        vm.UseBnp1HeatLossCommand.Execute("0.5");
        Assert.Equal(0.5, vm.Bnp1HeatLoss);
        Assert.Equal(0.5, ws.Settings.Bnp1HeatLoss);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        Assert.Same(ws.Settings, store.SeedSettings);
        vm.UseBnp1HeatLossCommand.Execute("0");
        Assert.Equal(0, ws.Settings.Bnp1HeatLoss);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void Factor_OutsideZeroToOne_IsRefused(double bad)
    {
        var ws = Ws();
        var vm = Vm(ws);
        Assert.Throws<ArgumentOutOfRangeException>(() => vm.Bnp1HeatLoss = bad);
        Assert.Equal(1, vm.Bnp1HeatLoss);
        Assert.Equal(1, ws.Settings.Bnp1HeatLoss);
    }

    [Fact]
    public void Factor_IsSavedOnlyWhenNotOne_AndRestored()
    {
        var vm = Vm(Ws());
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        Assert.Null(vm.LastOpen().Bnp1HeatLoss);
        vm.Bnp1HeatLoss = 0.25;
        var saved = vm.LastOpen();
        Assert.Equal(0.25, saved.Bnp1HeatLoss);
        var ws2 = Ws();
        var vm2 = Vm(ws2);
        vm2.LoadDrawingFlags(saved);
        Assert.Equal(0.25, vm2.Bnp1HeatLoss);
        Assert.Equal(0.25, ws2.Settings.Bnp1HeatLoss);
        vm2.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Equal(1, vm2.Bnp1HeatLoss);
    }

    [Theory]
    [InlineData(null, 1.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.75, 0.75)]
    [InlineData(1.0, 1.0)]
    [InlineData(-1.0, 1.0)]
    [InlineData(2.0, 1.0)]
    [InlineData(double.NaN, 1.0)]
    public void Startup_TakesTheFactorFromTheSession_BadIsOne(double? saved, double expected)
    {
        var store = Store();
        var s = Bnp1Startup.Settings(new LastOpen([], 0, Bnp1Model: true, Bnp1HeatLoss: saved), store);
        Assert.Equal(expected, s.Bnp1HeatLoss);
        Assert.Same(s, store.SeedSettings);
    }

    /// <summary>Turning BNP1 mode on shows the heat loss choices by opening the Model panel;
    /// turning it off opens nothing. (Headless windows all stay active, so the active-window-only check is not tested.)</summary>
    [AvaloniaFact]
    public void TurningBnp1On_OpensTheHeatLossChoices_InTheActiveWindowOnly()
    {
        var vm = new MainWindowViewModel(Ws(), _noDb, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        _own.Add(vm);
        var w = new MainWindow(vm, host: null);
        w.Show();
        w.Activate();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var panel = w.Part<Button>("ModelButton").Flyout!;
            Assert.False(panel.IsOpen);
            Assert.True(w.IsActive);
            vm.ToggleBnp1ModelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(panel.IsOpen);
            Assert.All(w.Part<ModelPanel>("ModelPanel").SegmentsOf("HeatLossRow"), b => Assert.True(b.IsEffectivelyVisible && b.IsEffectivelyEnabled));
            panel.Hide();
            Dispatcher.UIThread.RunJobs();
            Assert.False(panel.IsOpen);
            vm.ToggleBnp1ModelCommand.Execute(null);   // off: nothing opens
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Bnp1Model);
            Assert.False(panel.IsOpen);
        }
        finally { w.Close(); }
    }

    [Fact]
    public void Calibration_ShowsTheFactorItRunsWith()
    {
        var user = TestUserDb.Unused();
        var vm = new PowderCalibrationViewModel(new Settings { Model = InteriorModel.Bnp1, Bnp1HeatLoss = 0.5 }, user, new FakeDialogs(),
            () => [], _ => { }, new CalibrationPrefs());
        Assert.Equal(Strings.Format("Calibration_Bnp1HeatLoss", 50.0), vm.Bnp1HeatLossText);
        Assert.Contains("50", vm.Bnp1HeatLossText);
    }

    [Fact]
    public void HeatLossChecks_TicksTheMatchingChoice()
    {
        Assert.Equal(true, HeatLossChecks.Is.Convert(0.75, typeof(bool), "0.75", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(false, HeatLossChecks.Is.Convert(0.7, typeof(bool), "0.75", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Ctrl+H steps down Full, 75 %, 50 %, 25 %, None and back to Full; only in BNP1 mode.</summary>
    [Fact]
    public void NextHeatLoss_StepsDownAndWraps_OnlyInBnp1Mode()
    {
        var vm = Vm(Ws());
        vm.NextBnp1HeatLossCommand.Execute(null);
        Assert.Equal(1, vm.Bnp1HeatLoss);
        vm.Bnp1Model = true;
        foreach (var want in new[] { 0.75, 0.5, 0.25, 0, 1 })
        {
            vm.NextBnp1HeatLossCommand.Execute(null);
            Assert.Equal(want, vm.Bnp1HeatLoss);
        }
    }

    /// <summary>Ctrl+Shift+B does nothing outside BNP1 mode, where Extras ▸ Compare is off; Ctrl+B switches the mode.</summary>
    [Fact]
    public void CompareKey_OnlyInBnp1Mode()
    {
        var vm = Vm(Ws());
        vm.ToggleCompareGrtCommand.Execute(null);
        Assert.False(vm.CompareGrt);
        vm.ToggleBnp1ModelCommand.Execute(null);
        Assert.True(vm.Bnp1Model);
        vm.ToggleCompareGrtCommand.Execute(null);
        Assert.True(vm.CompareGrt);
    }

    /// <summary>The window binds Ctrl+B, Ctrl+Shift+B and Ctrl+H (Cmd+B, Cmd+Shift+B, Cmd+Shift+H on macOS) to them.</summary>
    [Fact]
    public void Bnp1Keys_AreInTheKeyBindings()
    {
        var keys = MenuModel.KeyBindings.Where(e => e.Bnp1).ToDictionary(e => e.Command!, e => (e.Gesture, e.MacGesture));
        Assert.Equal(("Ctrl+B", "Cmd+B"), keys["ToggleBnp1ModelCommand"]);
        Assert.Equal(("Ctrl+Shift+B", "Cmd+Shift+B"), keys["ToggleCompareGrtCommand"]);
        Assert.Equal(("Ctrl+H", "Cmd+Shift+H"), keys["NextBnp1HeatLossCommand"]);
    }
}
