// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Propellant burn rate chart's view model: combined on open, the three sort buttons, the row shades
/// and GRT's one-time note.</summary>
public class BurnRateChartViewModelTests
{
    // Brp, Bp, Br give three different orders.
    internal static readonly IReadOnlyList<BurnRatePropellant> Props =
    [
        new("Hodgdon", "H1", "2020-01", Br: 0.95, Bp: 1.2, Brp: 0.9),
        new("Alliant", "A1", "2021-02", Br: 0.9, Bp: 0.4, Brp: 1.1),
        new("Vihtavuori", "N1", "2019-03", Br: 0.7, Bp: 0.8, Brp: 1.0),
    ];

    readonly FakeDialogs _dialogs = new();

    BurnRateChartViewModel Vm(BurnRatePrefs? prefs = null) => new(Props, prefs ?? new BurnRatePrefs(), _dialogs);

    static string Names(BurnRateTable t) =>
        string.Join(" ", t.Rows.Select(r => r.Cells.Single(c => c != null)!.Name));

    [Fact]
    public void Opens_Combined()
    {
        var vm = Vm();
        Assert.Equal(BurnRateSort.Combined, vm.Sort);
        Assert.Equal((true, false, false), (vm.IsCombined, vm.IsProgressivity, vm.IsBrisance));
        Assert.Equal("Brp", vm.Table.Header);
        Assert.Equal(["Vihtavuori", "Hodgdon", "Alliant"], vm.Table.Makers);
        Assert.Equal("A1 N1 H1", Names(vm.Table));
    }

    [Fact]
    public void SortButtons_ReorderTheRows()
    {
        var vm = Vm();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SortByProgressivityCommand.Execute(null);
        Assert.Equal(("Bp", "H1 N1 A1"), (vm.Table.Header, Names(vm.Table)));
        Assert.Equal((false, true, false), (vm.IsCombined, vm.IsProgressivity, vm.IsBrisance));
        Assert.Contains(nameof(vm.Table), changed);
        Assert.Contains(nameof(vm.IsCombined), changed);

        vm.SortByBrisanceCommand.Execute(null);
        Assert.Equal(("Br", "H1 A1 N1"), (vm.Table.Header, Names(vm.Table)));
        Assert.Equal((false, false, true), (vm.IsCombined, vm.IsProgressivity, vm.IsBrisance));

        vm.SortByCombinedCommand.Execute(null);
        Assert.Equal(("Brp", "A1 N1 H1"), (vm.Table.Header, Names(vm.Table)));
        Assert.True(vm.IsCombined);
    }

    /// <summary>One shade per row from the preset's burn chart colours: the top row fast (red), the last of an even
    /// count slow (green).</summary>
    [Fact]
    public void Shades_OnePerRow_FastToSlow()
    {
        var shades = BurnRateChartView.ShadesFor(3, PresetColours.DefaultDark);
        Assert.Equal(BurnRateChart.Shades(3, DefaultDark.Hex("color_burnchart_fast"), DefaultDark.Hex("color_burnchart_mid"),
            DefaultDark.Hex("color_burnchart_slow")), shades);
        Assert.Equal(DefaultDark.Hex("color_burnchart_fast"), shades[0]);
        Assert.Equal(PresetColours.Default.Hex("color_burnchart_fast"), BurnRateChartView.ShadesFor(3, PresetColours.Default)[0]);
        Assert.Empty(BurnRateChartView.ShadesFor(0, PresetColours.DefaultDark));
    }

    /// <summary>GRT's kAlertBurnRateChartNotification on first opening the window, unless "Don't show this again"
    /// was ticked (kept in the prefs, so in the session).</summary>
    [Fact]
    public async Task Note_ShownUntilTicked()
    {
        var prefs = new BurnRatePrefs();
        await Vm(prefs).ShowNoteAsync();
        var note = Assert.Single(_dialogs.Notes);
        Assert.Equal("Important Note", note.Title);
        Assert.StartsWith("Important Note:\n\nThe table for the relative burning rate serves only as a rough overview", note.Message);
        Assert.Contains("THE BURNING RATE CHARTS ARE SPECIFIC TO GORDON'S RELOADING TOOL!", note.Message);
        Assert.Equal("Don't show this again", note.Checkbox);
        Assert.False(prefs.HideNote);

        _dialogs.NoteChecked = true;
        await Vm(prefs).ShowNoteAsync();
        Assert.Equal(2, _dialogs.Notes.Count);
        Assert.True(prefs.HideNote);

        await Vm(prefs).ShowNoteAsync();
        Assert.Equal(2, _dialogs.Notes.Count);
    }

    [Fact]
    public void NoPropellants_EmptyTable()
    {
        var vm = new BurnRateChartViewModel([], new BurnRatePrefs(), _dialogs);
        Assert.Empty(vm.Table.Rows);
    }

    // ---- the ranked list

    (PowderName Powder, string Lot)? _load;

    BurnRateChartViewModel WithLoad(BurnRatePrefs? prefs = null) =>
        new(Props.Select(p => new PowderRow(p, p.Name == "N1", _ => "")).ToList(), prefs ?? new BurnRatePrefs(), _dialogs, () => _load);

    static string Listed(BurnRateChartViewModel vm) => string.Join(" ", vm.Listed.Select(l => l.Place + l.Name));

    [Fact]
    public void List_RanksByEachSort_WithTheTablesValues()
    {
        var vm = Vm();
        Assert.True(vm.IsList);
        Assert.Equal(("1A1 2N1 3H1", "Brp"), (Listed(vm), vm.ValueHeader));
        Assert.Equal(["1.1000", "1.0000", "0.9000"], vm.Listed.Select(l => l.ValueText));
        Assert.Equal((1.0, 0.0), (vm.Listed[0].Position, vm.Listed[2].Position));
        vm.SortByProgressivityCommand.Execute(null);
        Assert.Equal(("1H1 2N1 3A1", "Bp"), (Listed(vm), vm.ValueHeader));
        vm.SortByBrisanceCommand.Execute(null);
        Assert.Equal(("1H1 2A1 3N1", "Br"), (Listed(vm), vm.ValueHeader));
    }

    /// <summary>The search and the maker filter leave out lines of both views; the places and shades stay.</summary>
    [Fact]
    public void SearchAndMakers_LeaveOutLines_PlacesStay()
    {
        var vm = Vm();
        vm.Search = "viht";
        Assert.Equal("2N1", Listed(vm));
        Assert.Equal((1, 3), (vm.Listed[0].Index, vm.Listed[0].Count));
        Assert.Equal(["Vihtavuori"], vm.Table.Makers);
        Assert.StartsWith("1 ", vm.ListedText);
        vm.Search = "nothing";
        Assert.True(vm.IsEmpty);
        vm.Search = "";
        vm.MakerFilter.Choices.Single(c => c.Name == "Alliant").IsOn = false;
        Assert.Equal("2N1 3H1", Listed(vm));
        Assert.Equal("N1 H1", Names(vm.Table));
    }

    [Fact]
    public void Selected_TheOthersAreComparedWithIt()
    {
        var vm = Vm();
        Assert.Equal(("", ""), (vm.DifferenceHeader, vm.Listed[0].Difference));
        vm.Selected = vm.Listed[1];
        Assert.Equal("vs. N1", vm.DifferenceHeader);
        Assert.StartsWith("+10", vm.Listed[0].Difference);
        Assert.Equal("", vm.Listed[1].Difference);
        Assert.StartsWith("−10", vm.Listed[2].Difference);
        Assert.All(vm.Listed, l => Assert.Equal(vm.Listed[1].Position, l.Reference));

        // another sort: still that powder, with that sort's values
        vm.SortByProgressivityCommand.Execute(null);
        Assert.Equal("N1", vm.Selected!.Name);
        Assert.StartsWith("+50", vm.Listed[0].Difference);
        Assert.StartsWith("−50", vm.Listed[2].Difference);

        // a search that hides it: the others stay compared with it, and it is selected again afterwards
        vm.Search = "hodgdon";
        Assert.Null(vm.Selected);
        Assert.Equal("vs. N1", vm.DifferenceHeader);
        Assert.StartsWith("+50", vm.Listed[0].Difference);
        vm.Search = "";
        Assert.Equal("N1", vm.Selected!.Name);
    }

    /// <summary>The open load's powder is marked and selected; another load moves both; the button brings it back.</summary>
    [Fact]
    public void Load_MarkedAndSelected_GoToClearsWhatHidesIt()
    {
        _load = (new PowderName("hodgdon", "h1"), "another lot");
        var vm = WithLoad();
        int scrolls = 0;
        vm.ScrollRequested += () => scrolls++;
        Assert.Equal((true, "Your load: H1", "H1"), (vm.HasLoad, vm.LoadText, vm.Selected!.Name));
        Assert.Equal(["H1"], vm.Listed.Where(l => l.IsInLoad).Select(l => l.Name));
        Assert.Contains("In your load", vm.Selected.AccessibleName);
        Assert.Equal(["N1"], vm.Listed.Where(l => l.IsOwn).Select(l => l.Name));

        vm.Selected = vm.Listed[0];
        vm.RefreshLoad();   // the window comes to the front, same load: the selection stays
        Assert.Equal(("A1", 0), (vm.Selected!.Name, scrolls));

        vm.Search = "alliant";
        vm.MakerFilter.Choices.Single(c => c.Name == "Hodgdon").IsOn = false;
        vm.ByMaker = true;
        vm.GoToLoadCommand.Execute(null);
        Assert.Equal(("H1", "", true, true, 1), (vm.Selected!.Name, vm.Search, vm.MakerFilter.All, vm.IsList, scrolls));

        _load = (new PowderName("Vihtavuori", "N1"), "");
        vm.RefreshLoad();
        Assert.Equal(("Your load: N1", "N1", "vs. N1", 2), (vm.LoadText, vm.Selected!.Name, vm.DifferenceHeader, scrolls));
        Assert.Equal(["N1"], vm.Listed.Where(l => l.IsInLoad).Select(l => l.Name));

        _load = (new PowderName("Nobody", "X"), "");   // not in the database
        vm.RefreshLoad();
        Assert.Equal((false, ""), (vm.HasLoad, vm.LoadText));
        Assert.DoesNotContain(vm.Listed, l => l.IsInLoad);
    }

    [Fact]
    public void View_KeptInThePrefs()
    {
        var prefs = new BurnRatePrefs();
        Vm(prefs).ShowByMakerCommand.Execute(null);
        Assert.True(prefs.ByMaker);
        var again = Vm(prefs);
        Assert.Equal((true, false), (again.ByMaker, again.IsList));
        again.ShowListCommand.Execute(null);
        Assert.False(prefs.ByMaker);
    }
}
