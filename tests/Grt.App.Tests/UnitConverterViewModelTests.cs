// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Unit converter (GRT's UnitConvWin).</summary>
public class UnitConverterViewModelTests
{
    static UnitConverterViewModel Vm(string from = "grain", string to = "g", string value = "1", int decimals = 5) =>
        new(new UnitConverterState(from, to, value, "", decimals));

    [Fact]
    public void NoSession_OpensOnGrainToGram()
    {
        var vm = new UnitConverterViewModel(null);
        Assert.Equal(("grain", "g", "1", "0.06480", "5"), (vm.From, vm.To, vm.FromValue, vm.ToValue, vm.DecimalsText));
        Assert.Equal(("gr", "g"), (vm.FromLabel, vm.ToLabel));
    }

    [Fact]
    public void TypingInFrom_UpdatesTo()
    {
        var vm = Vm("bar", "psi", "1", 3);
        vm.FromValue = "2";
        Assert.Equal("29.008", vm.ToValue);
        vm.FromValue = "abc";
        Assert.Equal("0.000", vm.ToValue);   // GRT's Val: junk is 0
    }

    [Fact]
    public void TypingInTo_UpdatesFrom_AndStaysThatWay()
    {
        var vm = Vm("bar", "psi", "1", 3);
        vm.ToValue = "29.0075475";
        Assert.Equal("2.000", vm.FromValue);
        Assert.Equal("29.0075475", vm.ToValue);   // the typed box is left as typed

        vm.Decimals = 1;   // a later change converts the same way: To was edited last
        Assert.Equal("2.0", vm.FromValue);
        Assert.Equal("29.0075475", vm.ToValue);
    }

    [Fact]
    public void Restore_KeepsBothTexts_ComputesAMissingTo()
    {
        var vm = new UnitConverterViewModel(new UnitConverterState("g", "kg", "1500", "1.5", 1));
        Assert.Equal(("1500", "1.5"), (vm.FromValue, vm.ToValue));
        Assert.Equal("1.5000", new UnitConverterViewModel(new UnitConverterState("g", "kg", "1500", "", 4)).ToValue);
    }

    [Fact]
    public void ToUnits_AreTheFromUnitsGroup_FromDisabled()
    {
        var vm = Vm("cm³ H2O", "grain H2O");
        Assert.Equal(UnitConverter.Families[4], vm.ToUnits.Select(u => u.Unit));
        Assert.Equal(["cm³ H2O"], vm.ToUnits.Where(u => !u.Enabled).Select(u => u.Unit));
        Assert.Equal("gr H2O", vm.ToUnits.Single(u => u.Unit == "grain H2O").Label);
    }

    [Fact]
    public void SetFrom_OtherGroup_PicksItsFirstOtherUnit_AndConverts()
    {
        var vm = Vm("grain", "g", "1", 2);
        vm.SetFromCommand.Execute("°C");
        Assert.Equal(("°C", "°F"), (vm.From, vm.To));
        Assert.Equal("33.80", vm.ToValue);
        Assert.Equal(UnitConverter.Families[5], vm.ToUnits.Select(u => u.Unit));
    }

    /// <summary>Choosing the To unit as From swaps the two (GRT's behaviour here is not known).</summary>
    [Fact]
    public void SetFrom_TheToUnit_Swaps()
    {
        var vm = Vm("cm", "in", "2.54", 3);
        vm.SetFromCommand.Execute("in");
        Assert.Equal(("in", "cm", "6.452"), (vm.From, vm.To, vm.ToValue));   // not the group's first other unit, mm
    }

    [Fact]
    public void SetTo_OnlyAnotherUnitOfTheGroup()
    {
        var vm = Vm("mm", "in", "10", 2);
        vm.SetToCommand.Execute("cm");
        Assert.Equal(("cm", "1.00"), (vm.To, vm.ToValue));
        vm.SetToCommand.Execute("mm");   // the From unit: disabled in the list
        vm.SetToCommand.Execute("g");
        Assert.Equal("cm", vm.To);
    }

    [Fact]
    public void SetDecimals_1To14()
    {
        var vm = Vm("grain", "g", "1", 5);
        Assert.Equal(Enumerable.Range(1, 14), vm.DecimalChoices);
        vm.SetDecimalsCommand.Execute(14);
        Assert.Equal(("14", "0.06479890999975"), (vm.DecimalsText, vm.ToValue));
    }

    [Fact]
    public void Angles_DecimalToDms_AndBack()
    {
        var vm = Vm(UnitConverter.Degree, UnitConverter.Dms, "12.5", 2);
        Assert.Equal("12°30'0\"", vm.ToValue);
        vm.ToValue = "1°45'";
        Assert.Equal("1.75", vm.FromValue);
    }

    [Fact]
    public void State_IsWhatTheSessionKeeps()
    {
        var vm = Vm("bar", "psi", "1", 3);
        vm.ToValue = "100";
        Assert.Equal(new UnitConverterState("bar", "psi", "6.895", "100", 3), vm.State);
    }

    [Fact]
    public void Load_ReplacesTheState()
    {
        var vm = new UnitConverterViewModel(null);
        vm.Load(new UnitConverterState("J", "ft-lb", "10", "", 2));
        Assert.Equal(("J", "ft-lb", "7.38"), (vm.From, vm.To, vm.ToValue));
        vm.Load(null);
        Assert.Equal(UnitConverterState.Default, vm.State);
    }
}
