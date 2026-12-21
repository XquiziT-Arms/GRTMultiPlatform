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

/// <summary>Extras ▸ BNP1 covolume: P-Max's Noble-Abel covolume on (the default) or
/// the ideal-gas baseline η = 1/ρ, built like Extras ▸ BNP1 heat loss and kept in the session only when off.</summary>
[Collection("IconSet")]
public sealed class Bnp1CovolumeTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    Workspace Ws() { var w = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20)); _own.Add(w); return w; }

    MainWindowViewModel Vm(Workspace ws, Bnp1PowderStore? store = null, MainWindows? group = null)
    {
        var vm = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a(), group: group) { Bnp1Store = store };
        _own.Add(vm);
        return vm;
    }

    static Bnp1PowderStore Store() =>
        Bnp1PowderStore.Load(Path.Combine(Directory.CreateTempSubdirectory("grt-bnp1-").FullName, "bnp1-powders.json"));

    [Fact]
    public void Covolume_IsOnByDefault_AndGoesToTheSettingsAndTheSeedSettings()
    {
        Assert.True(new Settings().Bnp1Covolume);
        var ws = Ws();
        var store = Store();
        var vm = Vm(ws, store);
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        Assert.True(vm.Bnp1Covolume);
        Assert.True(ws.Settings.Bnp1Covolume);
        vm.Bnp1Model = true;
        vm.ToggleBnp1CovolumeCommand.Execute(null);
        Assert.False(vm.Bnp1Covolume);
        Assert.False(ws.Settings.Bnp1Covolume);
        Assert.Equal(InteriorModel.Bnp1, ws.Settings.Model);
        Assert.Same(ws.Settings, store.SeedSettings);
        vm.ToggleBnp1CovolumeCommand.Execute(null);
        Assert.True(ws.Settings.Bnp1Covolume);
    }

    [Fact]
    public void Toggle_OnlyInBnp1Mode()
    {
        var ws = Ws();
        var vm = Vm(ws);
        vm.ToggleBnp1CovolumeCommand.Execute(null);
        Assert.True(vm.Bnp1Covolume);
        Assert.True(ws.Settings.Bnp1Covolume);
    }

    [Fact]
    public void Covolume_IsSavedOnlyWhenOff_AndRestored()
    {
        var vm = Vm(Ws());
        vm.ModelPerTab = false;   // All load tabs: the workspace's settings
        Assert.Null(vm.LastOpen().Bnp1Covolume);
        vm.Bnp1Covolume = false;
        var saved = vm.LastOpen();
        Assert.False(saved.Bnp1Covolume);
        var ws2 = Ws();
        var vm2 = Vm(ws2);
        vm2.LoadDrawingFlags(saved);
        Assert.False(vm2.Bnp1Covolume);
        Assert.False(ws2.Settings.Bnp1Covolume);
        vm2.LoadDrawingFlags(new LastOpen([], 0));
        Assert.True(vm2.Bnp1Covolume);
        Assert.True(ws2.Settings.Bnp1Covolume);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Startup_TakesTheCovolumeFromTheSession_MissingIsOn(bool? saved, bool expected)
    {
        var store = Store();
        var s = Bnp1Startup.Settings(new LastOpen([], 0, Bnp1Model: true, Bnp1Covolume: saved), store);
        Assert.Equal(expected, s.Bnp1Covolume);
        Assert.Same(s, store.SeedSettings);
    }

    /// <summary>A session file with a value that is no bool reads as on (LastOpen drops what it can't read).</summary>
    [Fact]
    public void Session_BadValue_IsOn()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("grt-session-").FullName, "session.json");
        LastOpen.Write(path, new LastOpen([], 0, Bnp1Covolume: false, Bnp1HeatLoss: 0.5));
        Assert.False(LastOpen.Read(path).Bnp1Covolume);
        var json = File.ReadAllText(path);
        Assert.Contains("\"Bnp1Covolume\":false", json);
        File.WriteAllText(path, json.Replace("\"Bnp1Covolume\":false", "\"Bnp1Covolume\":\"maybe\""));
        var read = LastOpen.Read(path);
        Assert.Null(read.Bnp1Covolume);
        Assert.Equal(0.5, read.Bnp1HeatLoss);   // only the bad field is lost
        Assert.True(Bnp1Startup.Covolume(read));
    }

    [Fact]
    public void Covolume_IsSharedByAllWindows_AndByNewOnes()
    {
        var ws = Ws();
        var group = new MainWindows();
        var a = Vm(ws, group: group);
        var b = Vm(ws, group: group);
        a.ModelPerTab = false;   // All load tabs: the workspace's settings
        a.Bnp1Model = true;
        a.Bnp1Covolume = false;
        Assert.False(b.Bnp1Covolume);
        Assert.False(ws.Settings.Bnp1Covolume);
        var c = Vm(ws);
        c.CopyPref(a, nameof(MainWindowViewModel.Bnp1Covolume));
        Assert.False(c.Bnp1Covolume);
    }

    [Fact]
    public void ChartNote_OnAddsCovolume_OffAddsNothing_GrtModeIsNone()
    {
        // "Covolume" only while on, nothing when off, as the Gordon's entry for Compare
        var bnp1 = new Settings { Model = InteriorModel.Bnp1 };
        Assert.Equal("HL 100%\nCovolume", ChartSeries.HeatLossNote(bnp1));
        Assert.Equal("HL 100%", ChartSeries.HeatLossNote(bnp1 with { Bnp1Covolume = false }));
        Assert.Equal("HL 50%", ChartSeries.HeatLossNote(bnp1 with { Bnp1HeatLoss = 0.5, Bnp1Covolume = false }));
        Assert.Null(ChartSeries.HeatLossNote(new Settings { Bnp1Covolume = false }));
    }

    /// <summary>The open load's chart note follows a covolume change.</summary>
    [SampleFact]
    public async Task Document_ChartNote_FollowsTheCovolume()
    {
        var bnp1 = new Settings
        {
            Model = InteriorModel.Bnp1,
            Bnp1Powder = d => new Bnp1Powder(Bnp1Base.Single, GrtLoad.Parse(d).P.Ba),
        };
        using var ws = new Workspace(bnp1, TimeSpan.FromMilliseconds(20));
        var doc = ws.Open(Samples.Load(Samples.Ladder));
        using var vm = new DocumentViewModel(ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        for (int i = 0; i < 500 && vm.Curves.Count == 0; i++) await Task.Delay(20);
        Assert.Equal("HL 100%\nCovolume", vm.ChartNote);
        ws.UseSettings(bnp1 with { Bnp1Covolume = false });
        for (int i = 0; i < 500 && vm.ChartNote != "HL 100%"; i++) await Task.Delay(20);
        Assert.Equal("HL 100%", vm.ChartNote);
    }

    [Fact]
    public void Calibration_ShowsTheCovolumeItRunsWith()
    {
        PowderCalibrationViewModel Calibration(bool covolume) => new(new Settings { Model = InteriorModel.Bnp1, Bnp1Covolume = covolume },
            TestUserDb.Unused(), new FakeDialogs(), () => [], _ => { }, new CalibrationPrefs());
        Assert.Equal("Covolume: on", Calibration(true).Bnp1CovolumeText);
        Assert.Equal("Covolume: off (Model ▸ Covolume)", Calibration(false).Bnp1CovolumeText);
    }

    /// <summary>A load's own seed is checked against LoadInputs.Of: covolume on leaves the text as it was before the
    /// setting existed (seeds saved in .grtload files still match); off gives another text, so the seed is made again.</summary>
    [Fact]
    public void SeedCheckText_OnIsUnchanged_OffDiffers()
    {
        var on = LoadInputs.Of(new Settings());
        Assert.DoesNotContain(nameof(Settings.Bnp1Covolume), on);
        Assert.Equal(on, LoadInputs.Of(new Settings { Bnp1Covolume = true }));
        var off = LoadInputs.Of(new Settings { Bnp1Covolume = false });
        Assert.NotEqual(on, off);
        Assert.Contains("Bnp1Covolume=0;", off);
    }
}
