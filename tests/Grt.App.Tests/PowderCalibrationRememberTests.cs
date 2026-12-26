// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Powder Calibration opens with the group's first settings; its "Remember my settings"
/// tick keeps the user's lock boxes, Fit with ticks and pressure weight in the session, from version to version.</summary>
public sealed class PowderCalibrationRememberTests : IDisposable
{
    static readonly Settings S = new();
    readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("gmp-calremember-");

    public void Dispose() => _dir.Delete(true);

    PowderCalibrationViewModel Vm(CalibrationPrefs prefs) =>
        new(S, new UserDb(Directory.CreateDirectory(Path.Combine(_dir.FullName, "user")).FullName), new FakeDialogs(),
            () => [], _ => { }, prefs);

    static List<string> Locked(PowderCalibrationViewModel vm) =>
        [.. vm.Parameters.Where(p => p.Lockable && p.IsLocked).Select(p => p.Name)];

    [AvaloniaFact]
    public void Unticked_TheGroupsFirstSettings_AndNothingKept()
    {
        var prefs = new CalibrationPrefs();
        var changed = 0;
        prefs.Changed = () => changed++;
        var vm = Vm(prefs);
        Assert.False(vm.RememberSettings);
        Assert.Equal(PowderCalibrationFit.OptIn.OrderBy(n => n), Locked(vm).OrderBy(n => n));
        Assert.Equal(0.5, vm.PressureWeight);

        vm.Parameters.Single(p => p.Name == "Ba").IsLocked = true;
        vm.PressureWeight = 0.8;
        Assert.Null(prefs.Settings);
        Assert.False(prefs.Remember);
        Assert.Equal(0, changed);
    }

    [AvaloniaFact]
    public void Ticked_KeepsEachChange_AndANewWindowOpensWithThem()
    {
        var prefs = new CalibrationPrefs();
        var changed = 0;
        prefs.Changed = () => changed++;
        var vm = Vm(prefs);
        vm.RememberSettings = true;
        Assert.True(prefs.Remember);
        Assert.NotNull(prefs.Settings);
        Assert.True(changed > 0);

        vm.Parameters.Single(p => p.Name == "Qex").IsLocked = false;
        vm.Parameters.Single(p => p.Name == "z1").IsLocked = true;
        vm.PressureWeight = 0.25;
        vm.FitKolbe = false;
        Assert.Contains("z1", prefs.Settings!.Locked!);
        Assert.DoesNotContain("Qex", prefs.Settings.Locked!);
        Assert.Equal(0.25, prefs.Settings.PressureWeight);
        Assert.False(prefs.Settings.FitKolbe);

        var again = Vm(prefs);
        Assert.True(again.RememberSettings);
        Assert.Equal(Locked(vm), Locked(again));
        Assert.Equal(0.25, again.PressureWeight);
        Assert.False(again.FitKolbe);
        Assert.True(again.FitGordons);
    }

    [AvaloniaFact]
    public void Unticking_DropsTheKeptSettings_AndTheNextWindowStartsFresh()
    {
        var prefs = new CalibrationPrefs();
        var vm = Vm(prefs);
        vm.RememberSettings = true;
        vm.PressureWeight = 0.9;
        vm.RememberSettings = false;
        Assert.False(prefs.Remember);
        Assert.Null(prefs.Settings);
        Assert.Equal(0.5, Vm(prefs).PressureWeight);
    }

    [AvaloniaFact]
    public void BadKeptValues_KeepTheWindowsOwn()
    {
        var prefs = new CalibrationPrefs
        {
            Remember = true,
            Settings = new CalibrationSettings(Locked: ["nonsense", "eta"], PressureWeight: double.NaN),
        };
        var vm = Vm(prefs);
        Assert.Empty(Locked(vm));   // "eta" has no lock box, "nonsense" is not a value
        Assert.Equal(0.5, vm.PressureWeight);
        Assert.True(vm.FitGordons);

        prefs.Settings = new CalibrationSettings(PressureWeight: 7);
        vm = Vm(prefs);
        Assert.Equal(1, vm.PressureWeight);
        Assert.Equal(PowderCalibrationFit.OptIn.OrderBy(n => n), Locked(vm).OrderBy(n => n));   // no list: first settings
    }

    [AvaloniaFact]
    public void TheTickSitsInTheButtonRow()
    {
        var prefs = new CalibrationPrefs();
        var vm = Vm(prefs);
        var w = new PowderCalibrationWindow { DataContext = vm, Width = 1100, Height = 760 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var box = w.FindControl<CheckBox>("RememberSettingsBox")!;
            Assert.Same(w.FindControl<WrapPanel>("ButtonPanel"), box.Parent);
            Assert.True(box.IsVisible);
            box.IsChecked = true;
            Assert.True(vm.RememberSettings);
            Assert.True(prefs.Remember);
        }
        finally { w.Close(); }
    }
}
