// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>BNP1 mode's two powder values, base (single/double) and Ba, for the load's powder, in the propellant lists. Shown
/// only while BNP1 mode is on. Without an entry it shows the Ba seeded from GRT for this load (a seed goes
/// with the load, so it follows every barrel, charge, case or projectile change), else the default base from the Qex rule
/// and a blank Ba until the BNP1 compute seeds the load. An edit goes into the load only (<see cref="Bnp1LoadBa"/>, one undo
/// step): Kolbe's defaults are locked and the User lines are edited in the Kolbe list.
/// GRT's own propellant fields are not touched. A load that keeps its own Ba shows that one first; a note offers
/// your User line when the load uses something else.</summary>
public sealed partial class Bnp1PowderViewModel : ObservableObject
{
    readonly LoadDocument _doc;
    readonly Func<Bnp1PowderStore?> _store;
    int _baseIndex;
    string _baText = "";
    string? _baTip;   // the Ba box's tooltip for the shown entry (set by Refresh)

    public Bnp1PowderViewModel(LoadDocument doc, Func<Bnp1PowderStore?> store)
    {
        _doc = doc;
        _store = store;
        doc.ValueChanged += OnValueChanged;
        Refresh();
    }

    // any section: a seed goes with the whole load (barrel, charge, case, projectile), not only the powder
    void OnValueChanged(LoadDocument _, string __, string ___) { if (IsVisible) Refresh(); }

    /// <summary>Stops following the document (its tab closed).</summary>
    public void Detach() => _doc.ValueChanged -= OnValueChanged;

    public string BaseLabel => Strings.Get("Label_Bnp1Base");
    public string BaLabel => Strings.Get("Label_Bnp1Ba");
    public IReadOnlyList<string> BaseChoices { get; } = [Strings.Get("Label_Bnp1Single"), Strings.Get("Label_Bnp1Double")];

    /// <summary>The gas values Kolbe's model runs with, read-only under its Ba: γ from the base as the book
    /// gives it (Bnp1Model.K, two decimals: single 1.24, double 1.22) and the burn law's pressure exponent n (0.9). Gordon's
    /// Isentropic exponent k (four decimals, from its database) and Pressure exponent pn are Gordon's model's only.</summary>
    public string GasLabel => Strings.Get("Label_Bnp1Gas");
    public string GasText => FormattableString.Invariant($"{Bnp1Model.K((Bnp1Base)_baseIndex):0.00} / {Bnp1Model.DefaultPressureExponent:0.0##}");
    public string GasTip => Strings.Format("Bnp1_GasTip",
        FormattableString.Invariant($"{Bnp1Model.K(Bnp1Base.Single):0.00}"), FormattableString.Invariant($"{Bnp1Model.K(Bnp1Base.Double):0.00}"),
        FormattableString.Invariant($"{Bnp1Model.DefaultPressureExponent:0.0##}"));

    /// <summary>The force Kolbe's model runs with (Bnp1Model.Force, from the base) and the Qex that goes
    /// with it, force / (γ − 1), both kJ/kg and read-only: Gordon's Qex is Gordon's model's only.</summary>
    public string ForceLabel => Strings.Get("Label_Bnp1Force");
    public string ForceText => ShowForce((Bnp1Base)_baseIndex);
    public string ForceTip => Strings.Format("Bnp1_ForceTip", ShowForce(Bnp1Base.Single), ShowForce(Bnp1Base.Double));
    public string QexLabel => Strings.Get("Label_Bnp1Qex");
    public string QexText => ShowQex((Bnp1Base)_baseIndex);
    public string QexTip => Strings.Format("Bnp1_QexTip", ShowQex(Bnp1Base.Single), ShowQex(Bnp1Base.Double));

    internal static string ShowForce(Bnp1Base b) => FormattableString.Invariant($"{Bnp1Model.Force(b) / 1000:0}");
    internal static string ShowQex(Bnp1Base b) => FormattableString.Invariant($"{Bnp1Model.Force(b) / (Bnp1Model.K(b) - 1) / 1000:0}");

    /// <summary>Shown only in BNP1 mode (set by the tab).</summary>
    [ObservableProperty] bool _isVisible;

    /// <summary>The Ba box has a bad value, or the base can't be saved yet.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Tip))] bool _isInvalid;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Tip))] string? _problem;
    public string? Tip => Problem ?? (_baText.Length > 0 ? _baTip : null);

    /// <summary>Why the base can't be saved yet (no entry): the base box's tooltip.</summary>
    [ObservableProperty] string? _baseProblem;

    /// <summary>Where the values came from, muted beside Ba: "(seeded from Gordon's Reloading Tool for this load)",
    /// "(fitted)", "(Kolbe's book)", empty for the user's own.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSourceNote))] string _sourceNote = "";
    public bool HasSourceNote => SourceNote.Length > 0;

    /// <summary>0 = single base, 1 = double base. Setting it saves the user's choice (with the seeded Ba, when the load has
    /// only a seed).</summary>
    public int BaseIndex
    {
        get => _baseIndex;
        set
        {
            if (value is < 0 or > 1 || value == _baseIndex) return;
            if (!(_store() is { } store && Key() is { } key && Shown(store).Entry is { } e))
            {
                BaseProblem = Strings.Get("Bnp1_NoEntryYet");   // no Ba to keep with it until the first BNP1 compute seeds the powder
                OnPropertyChanged();
                return;
            }
            Save(e with { Base = (Bnp1Base)value });
        }
    }

    /// <summary>Ba in the book's units, 1/(s·bar) (N170 shows the book's 0.378, not GRT's 0.37069 per at), 5 decimals,
    /// invariant; typed like GRT's Ba field (a single comma is the decimal point).</summary>
    public string BaText
    {
        get => _baText;
        set
        {
            if (_baText == value && !IsInvalid) return;
            SetProperty(ref _baText, value);
            Commit(value);
        }
    }

    void Commit(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { Forget(); return; }
        if (!FieldViewModel.TryParse(text, out double bookBa)) { Reject(Strings.Get("Field_NotANumber")); return; }
        if (!(bookBa > 0)) { Reject(Strings.Get("Bnp1_BaPositive")); return; }
        double ba = Bnp1Book.FromBookBa(bookBa);
        if (_store() is not { } store || Key() is not { } key) { Reject(Strings.Get("Bnp1_NoEntryYet")); return; }
        var old = Shown(store).Entry;
        // typing back what is shown keeps the full value; more decimals than shown are saved
        if (old != null && (Bnp1Book.ToBookBa(old.Ba) == bookBa
            || double.TryParse(Show(old.Ba), NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back == bookBa))
        { IsInvalid = false; Problem = null; return; }
        Save(new Bnp1Entry(old?.Base ?? DefaultBase(), ba, "user", null, DateTime.UtcNow));
    }

    /// <summary>An empty box drops the load's own Ba (one undo step), so the load is back on the powder's default, or
    /// GRT seeds it again when there is none. Your User lines stay as they are.</summary>
    void Forget()
    {
        Bnp1LoadBa.Remove(_doc);
        Refresh();
    }

    /// <summary>The user's Ba or base becomes the load's own (one undo step, marks the load changed; not in a locked
    /// load). It is no longer the picked User line's value, so it keeps no name; the line itself stays.</summary>
    void Save(Bnp1Entry e)
    {
        Bnp1LoadBa.Set(_doc, new Bnp1Entry(e.Base, e.Ba, "user", null, DateTime.UtcNow));
        Refresh();
    }

    void Reject(string why)
    {
        IsInvalid = true;
        Problem = why;
    }

    /// <summary>Re-reads the store and the document (the powder changed, or the store was written).</summary>
    public void Refresh()
    {
        IsInvalid = false;
        Problem = null;
        BaseProblem = null;
        var key = Key();
        var store = _store();
        var (entry, own) = store is not null && key is not null ? Shown(store) : (null, false);
        _baTip = (own ? Strings.Get("Bnp1_LoadBaTip") + "\n" : "") + entry?.Source switch
        {
            Bnp1Entry.BookSource => Strings.Format("Bnp1_BookTip", entry.FittedFrom ?? ""),
            Bnp1Entry.BookLessSource => Strings.Format("Bnp1_BookLessTip", entry.FittedFrom ?? ""),
            Bnp1Entry.HodgdonSource => Strings.Format("Bnp1_HodgdonTip", entry.FittedFrom ?? ""),
            Bnp1Entry.VihtavuoriSource => Strings.Format("Bnp1_VihtavuoriTip", entry.FittedFrom ?? ""),
            Bnp1Entry.LymanSource => Strings.Format("Bnp1_LymanTip", entry.FittedFrom ?? ""),
            Bnp1Entry.AlliantSource => Strings.Format("Bnp1_AlliantTip", entry.FittedFrom ?? ""),
            Bnp1Entry.WesternSource => Strings.Format("Bnp1_WesternTip", entry.FittedFrom ?? ""),
            Bnp1Entry.ExplosiaSource => Strings.Format("Bnp1_ExplosiaTip", entry.FittedFrom ?? ""),
            Bnp1Entry.AdiSource => Strings.Format("Bnp1_AdiTip", entry.FittedFrom ?? ""),
            Bnp1Entry.ReloadSwissSource => Strings.Format("Bnp1_ReloadSwissTip", entry.FittedFrom ?? ""),
            Bnp1Entry.VectanSource => Strings.Format("Bnp1_VectanTip", entry.FittedFrom ?? ""),
            Bnp1Entry.SomchemSource => Strings.Format("Bnp1_SomchemTip", entry.FittedFrom ?? ""),
            Bnp1Entry.RwsSource => Strings.Format("Bnp1_RwsTip", entry.FittedFrom ?? ""),
            Bnp1Entry.ShootersWorldSource => Strings.Format("Bnp1_ShootersWorldTip", entry.FittedFrom ?? ""),
            Bnp1Entry.EditedSource => Strings.Format("Bnp1_EditedTip", key?.Name ?? ""),
            _ => (key is null ? null : Bnp1Book.Get(key)?.Source) switch
            {
                Bnp1Entry.BookSource => Strings.Get("Bnp1_BaClearBookTip"),
                Bnp1Entry.BookLessSource => Strings.Get("Bnp1_BaClearBookLessTip"),
                Bnp1Entry.HodgdonSource => Strings.Get("Bnp1_BaClearHodgdonTip"),
                Bnp1Entry.VihtavuoriSource => Strings.Get("Bnp1_BaClearVihtavuoriTip"),
                Bnp1Entry.LymanSource => Strings.Get("Bnp1_BaClearLymanTip"),
                Bnp1Entry.AlliantSource => Strings.Get("Bnp1_BaClearAlliantTip"),
                Bnp1Entry.WesternSource => Strings.Get("Bnp1_BaClearWesternTip"),
                Bnp1Entry.ExplosiaSource => Strings.Get("Bnp1_BaClearExplosiaTip"),
                Bnp1Entry.AdiSource => Strings.Get("Bnp1_BaClearAdiTip"),
                Bnp1Entry.ReloadSwissSource => Strings.Get("Bnp1_BaClearReloadSwissTip"),
                Bnp1Entry.VectanSource => Strings.Get("Bnp1_BaClearVectanTip"),
                Bnp1Entry.SomchemSource => Strings.Get("Bnp1_BaClearSomchemTip"),
                Bnp1Entry.RwsSource => Strings.Get("Bnp1_BaClearRwsTip"),
                Bnp1Entry.ShootersWorldSource => Strings.Get("Bnp1_BaClearShootersWorldTip"),
                _ => Strings.Get("Bnp1_BaClearTip"),
            },
        };
        if (key is not null && Bnp1Book.IsExtra(key) && entry is { Source: not Bnp1Entry.EditedSource } && Bnp1Book.IsStarting(entry))
            _baTip += "\n" + Strings.Get("Bnp1_NotInBookTip");
        if (SetProperty(ref _baseIndex, (int)(entry?.Base ?? DefaultBase()), nameof(BaseIndex)))
        {
            OnPropertyChanged(nameof(GasText));
            OnPropertyChanged(nameof(ForceText));
            OnPropertyChanged(nameof(QexText));
        }
        SetProperty(ref _baText, entry is null ? "" : Show(entry.Ba), nameof(BaText));
        ChartBa = entry?.Ba;
        OnPropertyChanged(nameof(Tip));
        Lines(store, key, entry, own);
        SourceNote = own ? Strings.Get(entry?.Source == "fitted" ? "Label_Bnp1SourceLoadFitted" : "Label_Bnp1SourceLoad") : entry?.Source switch
        {
            Bnp1Entry.SeededSource => Strings.Get("Label_Bnp1SourceSeededLoad"),
            "fitted" => Strings.Get("Label_Bnp1SourceFitted"),
            Bnp1Entry.BookSource => Strings.Get("Label_Bnp1SourceBook"),
            Bnp1Entry.HodgdonSource => Strings.Get("Label_Bnp1SourceHodgdon"),
            Bnp1Entry.VihtavuoriSource => Strings.Get("Label_Bnp1SourceVihtavuori"),
            Bnp1Entry.LymanSource => Strings.Get("Label_Bnp1SourceLyman"),
            Bnp1Entry.AlliantSource => Strings.Get("Label_Bnp1SourceAlliant"),
            Bnp1Entry.WesternSource => Strings.Get("Label_Bnp1SourceWestern"),
            Bnp1Entry.ExplosiaSource => Strings.Get("Label_Bnp1SourceExplosia"),
            Bnp1Entry.AdiSource => Strings.Get("Label_Bnp1SourceAdi"),
            Bnp1Entry.ReloadSwissSource => Strings.Get("Label_Bnp1SourceReloadSwiss"),
            Bnp1Entry.VectanSource => Strings.Get("Label_Bnp1SourceVectan"),
            Bnp1Entry.SomchemSource => Strings.Get("Label_Bnp1SourceSomchem"),
            Bnp1Entry.RwsSource => Strings.Get("Label_Bnp1SourceRws"),
            Bnp1Entry.ShootersWorldSource => Strings.Get("Label_Bnp1SourceShootersWorld"),
            Bnp1Entry.EditedSource => Strings.Get("Label_Bnp1SourceEdited"),
            Bnp1Entry.BookLessSource => Strings.Get("Label_Bnp1SourceBookLess"),
            _ => "",
        };
    }

    /// <summary>Which of the powder's values the load uses (the pane's title), the note under the Ba row and its button:
    /// a picked User line that was changed since, a User line the load doesn't use, or none.</summary>
    void Lines(Bnp1PowderStore? store, PowderName? key, Bnp1Entry? entry, bool own)
    {
        _offer = null;
        string note = "", use = "";
        Bnp1Entry? line = null;
        var lines = store is not null && key is not null ? store.Lines(key) : [];
        bool Same(Bnp1Entry l) => entry is not null && Show(l.Ba) == Show(entry.Ba) && l.Base == entry.Base;
        if (entry is not null && own)
        {
            line = entry.Name is { } name
                ? lines.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
                : lines.LastOrDefault(Same);
            // a load whose named line is gone (another user's load, a deleted line) keeps its value without a note
            var other = line is not null ? Same(line) ? null : line : entry.Name is null ? lines.LastOrDefault() : null;
            if (other is not null)
            {
                bool baseToo = Show(entry.Ba) == Show(other.Ba);
                string Text(Bnp1Entry e) => Show(e.Ba) + (baseToo ? ", " + BaseChoices[(int)e.Base] : "");
                note = Strings.Format("Bnp1_LoadDiffers", Text(entry), LineName(other), Text(other));
                use = Strings.Format("Bnp1_UseStoreBa", Text(other));
                _offer = other;
            }
        }
        else if (entry is not null && key is not null && lines.Count > 0)
        {
            // without a Kolbe default the load runs on its seed or on the newest line (the store's For)
            bool seeded = entry.Source == Bnp1Entry.SeededSource;
            if (!seeded && store!.Default(key) is null) line = lines.FirstOrDefault(l => l.Id == entry.Id);
            else if (lines.Count == 1)
            {
                _offer = lines[0];
                note = Strings.Format(seeded ? "Bnp1_LoadUsesSeed" : "Bnp1_LoadUsesDefault", LineName(_offer), Show(_offer.Ba));
                use = Strings.Format("Bnp1_UseStoreBa", Show(_offer.Ba));
            }
            else
            {
                note = Strings.Format(seeded ? "Bnp1_LoadUsesSeedMany" : "Bnp1_LoadUsesDefaultMany", lines.Count);
                use = Strings.Get("Bnp1_ChooseLine");
            }
        }
        DiffersNote = note;
        UseStoreText = use;
        UsedText = entry is null ? "" : own ? entry.Name ?? (line is null ? Strings.Get("Bnp1_UsedOwn") : LineName(line))
            : line is not null ? LineName(line)
            : Strings.Get(entry.Source == Bnp1Entry.SeededSource ? "Bnp1_UsedSeeded" : "Bnp1_UsedDefault");
        _line = line is not null && Same(line) ? line : null;
        ShowSettings();
    }

    /// <summary>The User line the note's button puts into the load; null: the button opens the Kolbe list.</summary>
    Bnp1Entry? _offer;
    /// <summary>The User line the load runs with, for the settings note.</summary>
    Bnp1Entry? _line;

    /// <summary>A User line's short name; an unnamed one (from before the names) shows the load it was fitted to, or "User".</summary>
    internal static string LineName(Bnp1Entry line) =>
        line.Name is { Length: > 0 } name ? name
        : line.FittedFrom is { Length: > 0 } from ? from
        : Strings.Get("Bnp1_LineUnnamed");

    /// <summary>The tab's heat loss and covolume settings (the whole of GMP's, not the load's).</summary>
    public Func<(double HeatLoss, bool Covolume)>? Settings { get; set; }

    /// <summary>A User line remembers the heat loss and covolume its Ba was calibrated with: a note when GMP is set
    /// otherwise, since the Ba then no longer gives the measured velocity.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSettingsNote))] string _settingsNote = "";
    public bool HasSettingsNote => SettingsNote.Length > 0;

    /// <summary>Re-reads the settings note (the heat loss or the covolume was changed).</summary>
    public void ShowSettings() => SettingsNote =
        _line is { } l && Settings?.Invoke() is { } now && Differs(l, now.HeatLoss, now.Covolume)
            ? Strings.Format("Bnp1_SettingsDiffer", SettingsText(l.HeatLoss ?? now.HeatLoss, l.Covolume ?? now.Covolume),
                SettingsText(now.HeatLoss, now.Covolume))
            : "";

    internal static bool Differs(Bnp1Entry line, double heatLoss, bool covolume) =>
        line.HeatLoss is { } h && Math.Abs(h - heatLoss) > 1e-6 || line.Covolume is { } c && c != covolume;

    /// <summary>"heat loss 100 %, covolume on".</summary>
    internal static string SettingsText(double heatLoss, bool covolume) =>
        Strings.Format(covolume ? "Bnp1_SettingsCovolumeOn" : "Bnp1_SettingsCovolumeOff",
            (heatLoss * 100).ToString("0.##", CultureInfo.InvariantCulture));

    /// <summary>What the load runs with, for the pane's title: "Kolbe default", the User line's name, "your Ba".</summary>
    [ObservableProperty] string _usedText = "";

    /// <summary>A stored Ba (1/(s·at)) as the box shows it, in the book's 1/(s·bar).</summary>
    internal static string Show(double ba) => ShowBook(Bnp1Book.ToBookBa(ba));
    static string ShowBook(double bookBa) => FieldCatalog.ShowConstant(bookBa, CultureInfo.InvariantCulture);   // 5 decimals

    /// <summary>The Ba (1/(s·at), as stored) the results' powder chart draws BNP1's form function with; null without
    /// an entry yet.</summary>
    [ObservableProperty] double? _chartBa;

    /// <summary>"This load keeps its own Ba 0.458 (your Krieger-1: 0.462)" under the Ba row, empty when they agree.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDiffers))] string _differsNote = "";
    public bool HasDiffers => DiffersNote.Length > 0;
    /// <summary>The note's button, "Use 0.462".</summary>
    [ObservableProperty] string _useStoreText = "";

    /// <summary>Opens the Kolbe list at the load's powder (set by the tab).</summary>
    public Action? OpenList { get; set; }

    /// <summary>Takes the offered User line into the load (one undo step; nothing in a locked load), or opens the
    /// Kolbe list when there are several to choose from.</summary>
    [RelayCommand]
    void UseStoreBa()
    {
        if (_offer is not { } line) { OpenList?.Invoke(); return; }
        Bnp1LoadBa.Set(_doc, line);
        Refresh();
    }

    /// <summary>The load's own Ba (Own), else what the store says it runs on (<see cref="Bnp1PowderStore.For"/>: the
    /// powder's default, the load's seed or a User line), else null.</summary>
    (Bnp1Entry? Entry, bool Own) Shown(Bnp1PowderStore store)
    {
        var load = _doc.Snapshot();
        return Bnp1LoadBa.Read(load) is { } own ? (own, true) : (store.For(load), false);
    }

    PowderName? Key() => PowderOf(_doc);

    /// <summary>The document's powder; null without one.</summary>
    public PowderName? Powder => Key();

    internal static PowderName? PowderOf(LoadDocument doc)
    {
        try { return PowderModel.From(doc.Snapshot()).Key; }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>The base table's base (a user's copy its parent's), Qex's guess last.</summary>
    Bnp1Base DefaultBase()
    {
        try
        {
            double qex = _doc.ToEngineInputs().P.Qex;
            if (Key() is not { } key) return Bnp1Model.DefaultBase(qex);
            return _store() is { } store ? store.BaseFor(key, qex).Base : Bnp1BaseTable.Current.Resolve(key, qex).Base;
        }
        catch (Exception e) when (e is not OperationCanceledException) { return Bnp1Base.Single; }
    }
}
