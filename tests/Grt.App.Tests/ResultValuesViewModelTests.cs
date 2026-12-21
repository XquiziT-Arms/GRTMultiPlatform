// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>View ▸ Results &amp; diagram ▸ Configure view of the result values (GRT's ConfigResultsValueViewWin).</summary>
public class ResultValuesViewModelTests
{
    (string? Summary, string? Lists)? _applied;

    ResultValuesViewModel Vm(string? summary = null, string? lists = null) => new(summary, lists, (s, l) => _applied = (s, l));

    [Fact]
    public void Blank_ShowsGrtsDefaults()
    {
        var vm = Vm(null, " \n");
        Assert.Equal(SummaryMarkup.Default, vm.SummaryText);
        Assert.Equal(ResultValueLists.Default, vm.ListsText);
    }

    [Fact]
    public void Configured_IsShown()
    {
        var vm = Vm("==x==", "Impulse");
        Assert.Equal("==x==", vm.SummaryText);
        Assert.Equal("Impulse", vm.ListsText);
    }

    [Fact]
    public void AddSummary_InsertsAtTheCaret_AndChecksIt()
    {
        var vm = Vm("ab");
        vm.SummaryCaret = 1;
        Assert.False(vm.SummaryUses("file", "name"));
        vm.AddSummary("file", "name");
        Assert.Equal("a~~file.name~~b", vm.SummaryText);
        Assert.Equal(14, vm.SummaryCaret);
        Assert.True(vm.SummaryUses("file", "name"));
    }

    [Fact]
    public void AddList_InsertsAsItsOwnLine_AndChecksIt()
    {
        var vm = Vm(lists: "MaxPressure");
        vm.ListsCaret = 11;
        Assert.False(vm.ListsUses("Impulse"));
        vm.AddList("Impulse");
        Assert.Equal("MaxPressure\nImpulse", vm.ListsText);
        Assert.Equal(19, vm.ListsCaret);
        Assert.True(vm.ListsUses("Impulse"));
    }

    [Fact]
    public void Reset_RestoresTheDefaults()
    {
        var vm = Vm("x", "y");
        vm.ResetSummaryCommand.Execute(null);
        Assert.Equal(SummaryMarkup.Default, vm.SummaryText);
        Assert.Equal("y", vm.ListsText);
        vm.ResetListsCommand.Execute(null);
        Assert.Equal(ResultValueLists.Default, vm.ListsText);
        Assert.Null(_applied);   // not before Apply
    }

    /// <summary>GRT saves an empty pref for the default; ours keeps the built-in heading then.</summary>
    [Fact]
    public void Apply_TheDefaultIsSavedAsBlank()
    {
        var vm = Vm();
        vm.SummaryText = "\r\n" + SummaryMarkup.Default.Replace("\n", "\r\n") + " \r\n";
        vm.ListsText = "  ";
        vm.ApplyCommand.Execute(null);
        Assert.Equal((null, null), _applied);

        vm.SummaryText = "==x==";
        vm.ListsText = "Impulse";
        vm.ApplyCommand.Execute(null);
        Assert.Equal(("==x==", "Impulse"), _applied);
    }

    [Fact]
    public void Ok_AppliesAndCloses()
    {
        var vm = Vm();
        bool closed = false;
        vm.CloseRequested += () => closed = true;
        vm.ListsText = "Impulse";
        vm.OkCommand.Execute(null);
        Assert.Equal((null, "Impulse"), _applied);
        Assert.True(closed);
    }
}
