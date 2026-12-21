// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Extras ▸ Propellant burn rate chart's "Do not show this note again" (GRT's
/// BurnRateChartWinHideNotification) and which of its two views was open last, kept in the session.</summary>
public sealed class BurnRatePrefs
{
    public bool HideNote { get; set; }

    /// <summary>Gordon's table by maker instead of the ranked list.</summary>
    public bool ByMaker { get; set; }
}

/// <summary>One powder of the ranked list.</summary>
public sealed partial class BurnRateLineViewModel(BurnRateRank rank, int index, int count) : ObservableObject
{
    public PowderRow Powder => rank.Powder;
    public double Value => rank.Value;
    public string Place => rank.Place.ToString(CultureInfo.CurrentCulture);
    public string Name => rank.Powder.Info.Name;
    public string Maker => rank.Powder.Info.Maker;
    public string Lot => rank.Powder.Info.LotId;
    public string ValueText => rank.Value.ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>0 = the slowest powder, 1 = the fastest.</summary>
    public double Position => rank.Position;

    /// <summary>Its shade is that of line Index of Count, from fast to slow.</summary>
    public int Index => index;
    public int Count => count;

    /// <summary>From the user's own file: the orange User flag.</summary>
    public bool IsOwn => rank.Powder.User;

    /// <summary>The open load's powder.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    bool _isInLoad;

    /// <summary>"+3.1 %" against the selected powder; empty on that powder and without one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    string _difference = "";

    /// <summary>The selected powder's position; null without one.</summary>
    [ObservableProperty]
    double? _reference;

    public string AccessibleName => string.Join(", ", new[] { Place, Name, Maker, Lot, ValueText, Difference, IsInLoad ? Strings.Get("BurnRate_InLoad") : "" }
        .Where(s => s.Length > 0));

    internal void Compare(BurnRateLineViewModel? with)
    {
        Reference = with?.Position;
        Difference = with == null || ReferenceEquals(with, this) || BurnRateRanking.Difference(Value, with.Value) is not { } d ? ""
            : d.ToString("+0.0;−0.0;0.0", CultureInfo.CurrentCulture) + " %";
    }
}

/// <summary>The burn rate chart of powders: the ranked list (one line per powder, with a search, a maker filter, the
/// open load's powder marked and every powder compared with the selected one) or GRT's BurnRateChartWin, the propellants as a
/// table with a column per maker (Grt.Core.BurnRateChart). Both are combined on every open and follow the same three sort
/// buttons, search and filter; the views shade them in the color preset's burn chart colors.</summary>
public sealed partial class BurnRateChartViewModel : ObservableObject
{
    readonly IReadOnlyList<PowderRow> _powders;
    readonly BurnRatePrefs _prefs;
    readonly IDialogs _dialogs;
    readonly Func<(PowderName Powder, string Lot)?>? _load;
    IReadOnlyList<BurnRateLineViewModel> _lines = [];
    PowderRow? _reference;

    public BurnRateChartViewModel(IReadOnlyList<BurnRatePropellant> propellants, BurnRatePrefs prefs, IDialogs dialogs)
        : this(propellants.Select(p => new PowderRow(p, false, _ => "")).ToList(), prefs, dialogs) { }

    /// <param name="load">The open load's powder, asked again whenever the window comes to the front; null without a load.</param>
    /// <param name="filters">a tester: the maker filter as left in this run (and with the database windows'
    /// Remember my settings, the last one), as the database windows' filters; null: it starts at All.</param>
    public BurnRateChartViewModel(IReadOnlyList<PowderRow> powders, BurnRatePrefs prefs, IDialogs dialogs,
        Func<(PowderName Powder, string Lot)?>? load = null, DbFilterPrefs? filters = null)
    {
        _powders = powders;
        _prefs = prefs;
        _dialogs = dialogs;
        _load = load;
        _byMaker = prefs.ByMaker;
        MakerFilter = new("Bnp1List_Maker", p => p.Info.Maker, Refresh);
        if (filters != null) MakerFilter.Keep(filters, "burnrate.Bnp1List_Maker");
        MakerFilter.Load(powders);
        Rank();
        RefreshLoad();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCombined), nameof(IsProgressivity), nameof(IsBrisance))]
    BurnRateSort _sort;

    [ObservableProperty]
    BurnRateTable _table = new("", [], []);

    public bool IsCombined => Sort == BurnRateSort.Combined;
    public bool IsProgressivity => Sort == BurnRateSort.Progressivity;
    public bool IsBrisance => Sort == BurnRateSort.Brisance;

    partial void OnSortChanged(BurnRateSort value) => Rank();

    [RelayCommand]
    void SortByCombined() => Sort = BurnRateSort.Combined;

    [RelayCommand]
    void SortByProgressivity() => Sort = BurnRateSort.Progressivity;

    [RelayCommand]
    void SortByBrisance() => Sort = BurnRateSort.Brisance;

    // ---- the two views

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsList))]
    bool _byMaker;

    public bool IsList => !ByMaker;

    partial void OnByMakerChanged(bool value) => _prefs.ByMaker = value;

    [RelayCommand]
    void ShowList() => ByMaker = false;

    [RelayCommand]
    void ShowByMaker() => ByMaker = true;

    // ---- what is listed

    [ObservableProperty]
    string _search = "";

    partial void OnSearchChanged(string value) => Refresh();

    public ColumnFilterViewModel<PowderRow> MakerFilter { get; }

    /// <summary>The ranked list: what the search and the filter leave; the places and shades stay those among all powders.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListedText), nameof(IsEmpty))]
    IReadOnlyList<BurnRateLineViewModel> _listed = [];

    public string ListedText => Strings.Format("Db_Listed", Listed.Count);
    public bool IsEmpty => Listed.Count == 0;

    void Rank()
    {
        var ranks = BurnRateRanking.Rank(_powders, Sort);
        _lines = ranks.Select((r, i) => new BurnRateLineViewModel(r, i, ranks.Count)).ToList();
        ValueHeader = BurnRateChart.Header(Sort);
        Mark();
        Compare();
        Refresh();
    }

    void Refresh()
    {
        bool Shown(PowderRow p) => MakerFilter.Accepts(p) && BurnRateRanking.Matches(p.Info, Search ?? "");
        Table = BurnRateChart.Build(_powders.Where(Shown).Select(p => p.Info).ToList(), Sort);
        Listed = _lines.Where(l => Shown(l.Powder)).ToList();
        Selected = Line(_reference) is { } at && Listed.Contains(at) ? at : null;
    }

    BurnRateLineViewModel? Line(PowderRow? powder) =>
        powder == null ? null : _lines.FirstOrDefault(l => ReferenceEquals(l.Powder, powder));

    /// <summary>"Brp", "Bp" or "Br", as over the table's value column.</summary>
    [ObservableProperty]
    string _valueHeader = "";

    // ---- the selected powder, which the others are compared with

    [ObservableProperty]
    BurnRateLineViewModel? _selected;

    partial void OnSelectedChanged(BurnRateLineViewModel? value)
    {
        if (value == null || ReferenceEquals(value.Powder, _reference)) return;   // a search that hides it keeps it
        _reference = value.Powder;
        Compare();
    }

    void Compare()
    {
        var with = Line(_reference);
        foreach (var l in _lines) l.Compare(with);
        DifferenceHeader = _reference == null ? "" : Strings.Format("BurnRate_Against", _reference.Info.Name);
    }

    /// <summary>"vs. H4350": the column of differences; empty while nothing is selected.</summary>
    [ObservableProperty]
    string _differenceHeader = "";

    // ---- the open load's powder

    PowderRow? _inLoad;

    /// <summary>"Your load: H4350"; empty without a load, or when its powder is not in the chart.</summary>
    public string LoadText => _inLoad == null ? "" : Strings.Format("BurnRate_YourLoad", _inLoad.Info.Name);
    public bool HasLoad => _inLoad != null;

    /// <summary>Marks the open load's powder, and selects it when it is another one than before (the window stays open
    /// while the user moves from load to load).</summary>
    public void RefreshLoad()
    {
        var now = _load?.Invoke() is { } l ? BurnRateRanking.Find(_powders, l.Powder, l.Lot) : null;
        if (ReferenceEquals(now, _inLoad)) return;
        _inLoad = now;
        Mark();
        OnPropertyChanged(nameof(LoadText));
        OnPropertyChanged(nameof(HasLoad));
        if (now == null) return;
        _reference = now;
        Compare();
        Selected = Line(now) is { } at && Listed.Contains(at) ? at : null;
        ScrollRequested?.Invoke();
    }

    void Mark()
    {
        foreach (var l in _lines) l.IsInLoad = ReferenceEquals(l.Powder, _inLoad);
    }

    /// <summary>The window brings the selected powder into view, its neighbours on both sides.</summary>
    public event Action? ScrollRequested;

    /// <summary>Back to the load's powder; a search or filter that hides it is cleared.</summary>
    [RelayCommand]
    void GoToLoad()
    {
        if (_inLoad is not { } p) return;
        ByMaker = false;
        if (!Listed.Any(l => ReferenceEquals(l.Powder, p)))
        {
            Search = "";
            MakerFilter.All = true;
        }
        Selected = Line(p);
        ScrollRequested?.Invoke();
    }

    /// <summary>GRT's note on the window's first activation, unless "Do not show this note again" was ticked.</summary>
    public async Task ShowNoteAsync()
    {
        if (_prefs.HideNote) return;
        if (await _dialogs.ShowNoteAsync(Strings.Get("BurnRate_NoteTitle"), Strings.Get("BurnRate_Note"), Strings.Get("BurnRate_NoteCheck")))
            _prefs.HideNote = true;
    }
}
