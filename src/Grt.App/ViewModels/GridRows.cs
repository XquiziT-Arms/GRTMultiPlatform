// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Fields;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>What a 🔍 row does: Pick on click, AddToDb on its menu, Gun on the rifle beside it (the load's caliber
/// row only). Reason: why the database can't be opened (the button's tooltip). The gun editor gives only Pick.</summary>
public sealed record SearchActions(ICommand? Pick, ICommand? AddToDb = null, ICommand? Gun = null, string? Reason = null);

/// <summary>GRT's 🔍 row on top of a database group: names the chosen entry (its NameFields, then its NoteField
/// in parentheses) or offers the database when they are empty. Its commands come with it (SearchActions), so the
/// same rows work in the load grid and in the gun editor. With Kolbe's model the propellant's row opens the Kolbe list and
/// names the value the load runs with instead of the note (<see cref="UseKolbe"/>).</summary>
public sealed partial class SearchRow : ObservableObject
{
    public SearchRow(FieldGroupViewModel group, SearchActions? actions = null)
    {
        Group = group;
        _databasePick = Pick = actions?.Pick;
        AddToDb = actions?.AddToDb;
        Gun = actions?.Gun;
        _databaseReason = Reason = actions?.Reason;
        foreach (var f in Names().Append(Note()).OfType<FieldViewModel>()) f.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(FieldViewModel.Text)) Update(); };
        Update();
    }

    public FieldGroupViewModel Group { get; }
    [ObservableProperty] ICommand? _pick;
    public ICommand? AddToDb { get; }
    public ICommand? Gun { get; }
    /// <summary>The button's tooltip: why the database can't be opened, or what the row opens with Kolbe's model.</summary>
    [ObservableProperty] string? _reason;
    readonly ICommand? _databasePick;
    readonly string? _databaseReason;
    Func<string>? _kolbeUsed;
    public bool HasAddToDb => AddToDb != null;
    public bool HasGun => Gun != null;
    [ObservableProperty] string _text = "";

    IEnumerable<FieldViewModel> Names() =>
        Group.Def.NameFields.Select(n => Group.Fields.Single(f => f.Def.Name == n));
    FieldViewModel? Note() => Group.Fields.SingleOrDefault(f => f.Def.Name == Group.Def.NoteField);

    /// <summary>Kolbe's model: the click runs <paramref name="open"/> (the Kolbe list), and the parentheses hold what the
    /// load uses (<paramref name="used"/>: "Kolbe default", a User line's name). Null open: the database again.</summary>
    public void UseKolbe(ICommand? open, Func<string>? used)
    {
        Pick = open ?? _databasePick;
        Reason = open is null ? _databaseReason : Strings.Get("Bnp1_PaneTip");
        _kolbeUsed = open is null ? null : used;
        Update();
    }

    /// <summary>Re-reads the names and what the load uses.</summary>
    public void Update()
    {
        var name = string.Join(" ", Names().Select(f => f.Text.Trim()).Where(t => t.Length > 0));
        var note = (_kolbeUsed is { } used ? used() : Note()?.Text)?.Trim() ?? "";
        if (name.Length > 0 && note.Length > 0) name += $" ({note})";
        Text = name.Length > 0 ? name : Strings.Get(_kolbeUsed is null ? "ChooseFromDb" : "Bnp1_ChooseFromList");
    }
}

/// <summary>A header row inside a grid: a group title or "Optional Parameters / Info".</summary>
public sealed record SectionRow(string Title);

/// <summary>GRT's three grids, row for row as GRT shows them. Inputs GRT doesn't list (entry names, lot,
/// shotshell, gun name, the caliber's initial pressure, a1, covolume) stay in the document and are
/// saved; they're only not listed.</summary>
public static class GridRows
{
    /// <summary>GRT's gun editor, left grid: the caliber and the barrel length, with what follows from them.</summary>
    public static IReadOnlyList<object> GunLeft(IReadOnlyList<FieldGroupViewModel> groups, SearchActions? actions = null)
    {
        var f = Lookup(groups);
        return
        [
            new SearchRow(groups.Single(g => g.Def.Section == "caliber"), actions),
            f("caliber", "Dz"), f("caliber", "pMaxZul"), f("caliber", "Aeff"), f("caliber", "caselen"),
            f("caliber", "casevol"), f("caliber", "oal"),
            EffCaseVolume(f("caliber", "casevol"), f("projectile", "Dbul"), f("projectile", "gdepth"), f("projectile", "gTailType"),
                f("projectile", "gTailDiaA"), f("projectile", "gTailDiaB"), f("projectile", "gtailh")),
            f("caliber", "sebert"), f("gun", "xe"),
            ProjectilePath(f("gun", "xe"), f("caliber", "caselen"), f("projectile", "gdepth")),
        ];
    }

    /// <summary>GRT's gun editor, right grid: gun weight, twist and the gas leakage count, whose ★ opens the editor
    /// (<paramref name="leakage"/>; none when null). <paramref name="comparator"/>: GMP's CBTO, barrel round count and tuner setting
    /// after the twist (the load grid; they are the load's, so the gun editor leaves them out).</summary>
    public static IReadOnlyList<object> GunRight(IReadOnlyList<FieldGroupViewModel> groups, ICommand? leakage = null, bool comparator = false)
    {
        var f = Lookup(groups);
        return [Optional(), f("gun", "mgun"), f("gun", "twistlen"),
            .. comparator ? Comparator(f) : [],
            Leakage(f("gun", "xe"), leakage)];
    }

    /// <summary>CBTO: stored with the projectile (file, report, plugins), shown in the caliber's Optional rows after the
    /// twist; BBTO is the bullet's own and shows in the projectile's Optional rows (both). Barrel round
    /// count and tuner setting follow CBTO: the load's, so the gun database leaves them out.</summary>
    static IEnumerable<object> Comparator(Func<string, string, FieldViewModel> f) =>
        [f("projectile", "cbto"), f("gun", "roundcount"), f("gun", "tuner")];

    /// <summary>Caliber and gun: the gun editor's rows, then bullet jump (it stays with the load).</summary>
    public static IReadOnlyList<object> Left(IReadOnlyList<FieldGroupViewModel> groups, SearchActions? actions = null, ICommand? leakage = null) =>
        [.. GunLeft(groups, actions), .. GunRight(groups, leakage, comparator: true), Lookup(groups)("gun", "gjump")];

    public static IReadOnlyList<object> Projectile(IReadOnlyList<FieldGroupViewModel> groups, SearchActions? actions = null)
    {
        var f = Lookup(groups);
        var tail = f("projectile", "gTailType");
        IReadOnlyList<object> rows =
        [
            new SearchRow(groups.Single(g => g.Def.Section == "projectile"), NoGun(actions)),
            f("projectile", "Dbul"), f("projectile", "mp"), f("projectile", "glen"), f("projectile", "gdepth"),
            GuidedSeatingDepth(f("projectile", "gdepth"), tail, f("projectile", "gtailh"), f("caliber", "caselen"),
                f("caliber", "oal"), f("projectile", "glen")),
            .. Folded(tail, f("projectile", "gtailh"), f("projectile", "gTailDiaA"), f("projectile", "gTailDiaB")),
            f("caliber", "ps"), f("projectile", "gfriction"),
            Optional(), f("projectile", "gUBCS"), f("projectile", "g1bc"), f("projectile", "g7bc"), f("projectile", "bbto"),
            SectionalDensity(f("projectile", "mp"), f("projectile", "Dbul")),
        ];
        MuteChildrenOnFlatBase(tail);
        return rows;
    }

    /// <summary>GRT greys the tail's sizes while the tail type is flatbase (0).</summary>
    static void MuteChildrenOnFlatBase(FieldViewModel tail) => MuteOnFlatBase(tail, [.. tail.Children]);

    /// <summary>Greys <paramref name="sizes"/> while the tail type is flatbase (0): the load grid's folded rows, and the
    /// Projectile Database editor's plain rows.</summary>
    public static void MuteOnFlatBase(FieldViewModel tail, IReadOnlyList<FieldViewModel> sizes)
    {
        void Update() { foreach (var c in sizes) c.IsMuted = tail.BaseValue is null or 0; }
        tail.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(FieldViewModel.BaseValue)) Update(); };
        Update();
    }

    public static IReadOnlyList<object> Propellant(IReadOnlyList<FieldGroupViewModel> groups, SearchActions? actions = null)
    {
        var f = Lookup(groups);
        return
        [
            new SearchRow(groups.Single(g => g.Def.Section == "propellant"), NoGun(actions)),
            f("propellant", "Qex"), f("propellant", "k"), f("propellant", "Ba"), f("propellant", "a0"),
            f("propellant", "z1"), f("propellant", "z2"), f("propellant", "pn"), f("propellant", "pc"), f("propellant", "pcd"),
            .. Folded(f("propellant", "pt"), f("propellant", "tcc"), f("propellant", "tch")),
            f("propellant", "mc"), f("propellant", "laddercnt"), f("propellant", "laddermc"),
            Optional(), f("propellant", "primer"), f("propellant", "brass"),
        ];
    }

    /// <summary>GRT's compact list (View ▸ Expert mode off): the main values of all three groups in one grid, then one
    /// Optional section. No derived rows and no powder constants but Pt; the ladder folds under powder mass when the
    /// document goes compact (DocumentViewModel.Compact), as GRT's expert lists show it plain.</summary>
    public static IReadOnlyList<object> Compact(IReadOnlyList<FieldGroupViewModel> groups, SearchActions? actions = null, ICommand? leakage = null)
    {
        var f = Lookup(groups);
        var tail = f("projectile", "gTailType");   // the tail and Pt are folded by Projectile and Propellant
        return
        [
            new SearchRow(groups.Single(g => g.Def.Section == "caliber"), actions),
            f("caliber", "Dz"), f("caliber", "pMaxZul"), f("caliber", "Aeff"), f("caliber", "caselen"),
            f("caliber", "casevol"), f("caliber", "oal"), f("caliber", "sebert"), f("gun", "xe"),
            new SearchRow(groups.Single(g => g.Def.Section == "projectile"), NoGun(actions)),
            f("projectile", "Dbul"), f("projectile", "mp"), f("projectile", "glen"), f("projectile", "gdepth"),
            .. Family(tail), f("caliber", "ps"), f("projectile", "gfriction"),
            new SearchRow(groups.Single(g => g.Def.Section == "propellant"), NoGun(actions)),
            .. Family(f("propellant", "pt")),
            f("propellant", "mc"), f("propellant", "laddercnt"), f("propellant", "laddermc"),
            Optional(), f("projectile", "gUBCS"), f("projectile", "g1bc"), f("projectile", "g7bc"), f("projectile", "bbto"),
            f("gun", "mgun"), f("gun", "twistlen"), .. Comparator(f),
            Leakage(f("gun", "xe"), leakage), f("gun", "gjump"), f("propellant", "primer"), f("propellant", "brass"),
        ];
    }

    /// <summary>The propellant grid as shown: GRT's rows, with BNP1 mode's base and Ba row after Ba. GRT's own row lists stay as
    /// GRT has them; the row shows only while BNP1 mode is on.</summary>
    public static IReadOnlyList<object> WithBnp1Propellant(IReadOnlyList<object> rows, Bnp1PowderViewModel bnp1) =>
        InsertAfter(rows, r => r is FieldViewModel { Def: { Section: "propellant", Name: "Ba" } }, bnp1);

    /// <summary>The compact list as shown: BNP1 mode's row after the propellant's 🔍 row (the compact list has no powder constants).</summary>
    public static IReadOnlyList<object> WithBnp1Compact(IReadOnlyList<object> rows, Bnp1PowderViewModel bnp1) =>
        InsertAfter(rows, r => r is SearchRow { Group.Def.Section: "propellant" }, bnp1);

    /// <summary>The inputs the BNP1 model never reads (Bnp1Solver.Setup), listed by GRT's panes: GRT's powder constants
    /// (Qex, k, Ba, a0, z1, z2, Pc, GMP's pressure exponent pn; BNP1 takes its gas from its base and burns with its own Ba),
    /// and the projectile pane's Initial pressure (caliber ps, as in GRT) and Bullet resistance (BNP1 has its own shot-start
    /// pressure and bore friction).
    /// BNP1 reads the charge, the bulk density Pcd (load ratio), the powder temperature and its coefficients (tcc, tch),
    /// the barrel, case and projectile sizes. Hidden while BNP1 runs alone.</summary>
    public static readonly IReadOnlySet<(string Section, string Name)> Bnp1Unused = new HashSet<(string, string)>
    {
        ("propellant", "Qex"), ("propellant", "k"), ("propellant", "Ba"), ("propellant", "a0"), ("propellant", "z1"),
        ("propellant", "z2"), ("propellant", "pn"), ("propellant", "pc"), ("caliber", "ps"), ("projectile", "gfriction"),
    };

    /// <summary>The powder values of a database entry that only Gordon's model reads: the ones above, and the two the panes
    /// do not list (a1, and the covolume eta: Kolbe's model has its own).</summary>
    public static readonly IReadOnlySet<string> GordonsPowderValues =
        new HashSet<string>(Bnp1Unused.Where(f => f.Section == "propellant").Select(f => f.Name)) { "a1", "eta" };

    /// <summary><paramref name="rows"/> without the fields BNP1 mode does not read (<see cref="Bnp1Unused"/>), in the same
    /// order: what a pane shows while BNP1 runs alone. The fields stay in the document (and the .grtload) as they are.</summary>
    public static IReadOnlyList<object> ForBnp1Alone(IReadOnlyList<object> rows) =>
        [.. rows.Where(r => r is not FieldViewModel { Def: var d } || !Bnp1Unused.Contains((d.Section, d.Name)))];

    static IReadOnlyList<object> InsertAfter(IReadOnlyList<object> rows, Func<object, bool> after, object row)
    {
        int i = rows.ToList().FindIndex(r => after(r));
        return i < 0 ? rows : [.. rows.Take(i + 1), row, .. rows.Skip(i + 1)];
    }

    static IEnumerable<FieldViewModel> Family(FieldViewModel parent) => [parent, .. parent.Children];

    static SearchActions? NoGun(SearchActions? a) => a is null ? null : a with { Gun = null };

    static Func<string, string, FieldViewModel> Lookup(IReadOnlyList<FieldGroupViewModel> groups) =>
        (section, name) => groups.SelectMany(g => g.Fields).Single(x => x.Def.Section == section && x.Def.Name == name);

    static SectionRow Optional() => new(Strings.Get("Grid_Optional"));

    static IEnumerable<FieldViewModel> Folded(FieldViewModel parent, params FieldViewModel[] children) =>
        [parent.Fold(children), .. children];

    /// <summary>GRT's row: a pencil "Edit.." button over the value and unit columns that opens the editor (a screenshot
    /// of GRT); with leaks in the load's group it reads how many ("2 Leakages", GRT on the Windows PC, errored ones
    /// included). Follows any write to the gun section (where the group is), undo included.</summary>
    static InfoRow Leakage(FieldViewModel xe, ICommand? edit) =>
        new(Strings.Get("Grid_Leakage"), () =>
        {
            var (w, _) = xe.Document.ToEngineInputs();
            var count = w.Leakage?.Count ?? 0;
            return (count == 0 ? Strings.Get("Grid_LeakageEdit")
                : count == 1 ? Strings.Get("Leak_CountOne")
                : Strings.Format("Leak_Count", count.ToString(CultureInfo.InvariantCulture)), "");
        },
            xe.Document, ["gun"], xe) { Edit = edit };   // the group lives in the gun section

    /// <summary>Barrel length less the part of the case in front of the projectile's base: the projectile's travel.</summary>
    static InfoRow ProjectilePath(FieldViewModel xe, FieldViewModel caselen, FieldViewModel gdepth) =>
        new(Strings.Get("Grid_ProjectilePath"), () =>
            (Finite(xe.BaseValue - (caselen.BaseValue - gdepth.BaseValue)) is double v ? xe.ShowBase(v) : "", xe.UnitLabel),
            xe, caselen, gdepth) { Info = Strings.Find("Info_Grid_ProjectilePath") };

    /// <summary>GRT's gdepthc row (Expert only): the length the case holds of the projectile's cylinder with its unit,
    /// then in parentheses its share of the neck ("+" for the part past it, into the shoulder) when the caliber has L2
    /// (Event_CellTextPaint), as GRT's "0.382 in.  (+22%)". The text spans the value and unit columns so
    /// the percentage is not cut off, and the row has its own ruler, kept under GRT's ValueUnits key
    /// "gdepthc" (the report's work.gdepthc reads the same). Follows caliberfile edits too (L2).</summary>
    static InfoRow GuidedSeatingDepth(FieldViewModel gdepth, FieldViewModel tailType, FieldViewModel tailH,
        FieldViewModel caselen, FieldViewModel oal, FieldViewModel glen) =>
        new(Strings.Get("Grid_GuidedSeatingDepth"), () =>
        {
            if (gdepth.Text.Length == 0 || Finite(gdepth.BaseValue) is not double depth) return ("", "");
            var unit = GuidedSeatingDepthUnit(gdepth.Units);
            var v = Geometry.GuidedSeatingDepth(depth, (int)(tailType.BaseValue ?? 0), tailH.BaseValue ?? 0);
            int places = CaliberRowViewModel.Decimals(unit);   // inches with 4, as GRT's "0.3318 in"
            var text = unit.FromBase(NeckCapped(v, caselen.BaseValue ?? 0, gdepth.Document.CaselenL2())).ToString(places == 0 ? "0" : "0." + new string('#', places),
                CultureInfo.InvariantCulture) + " " + FileUnits.Pretty(unit.Symbol);
            if (Geometry.GuidedSeatingDepthPercent(v, caselen.BaseValue ?? 0, gdepth.Document.CaselenL2()) is int pct)
                text += pct > 100 ? $" ({XojoFormat.Format(pct - 100, "+#")}%)" : $" ({XojoFormat.Format(pct, "-#.###############")}%)";
            return (text, "");
        }, gdepth.Document, ["caliber", "caliberfile"], gdepth, tailType, tailH, caselen, oal, glen)
        {
            Info = Strings.Find("Info_Grid_GuidedSeatingDepth"),
            UnitInText = true,
            CycleUnit = u => u.With(GuidedSeatingDepthKey, UnitCatalog.Next(GuidedSeatingDepthUnit(u))),
        };

    const string GuidedSeatingDepthKey = "gdepthc";

    /// <summary>The guided seating depth as Gordon's Reloading Tool shows it: no longer than the neck (case length less
    /// L2, GRT's compute_gdepthc clamp) when the caliber has one; the percentage beside it is still worked out from
    /// the whole value, so a "+" stays (GRT 0.3318 in (+4%) where the neck is 0.3318 in).</summary>
    internal static double NeckCapped(double gdepthc, double caselen, double caselenL2) =>
        caselenL2 > 0 && caselenL2 < caselen ? Math.Min(gdepthc, caselen - caselenL2) : gdepthc;

    /// <summary>The guided seating depth's unit: the one its ruler picked, else GRT's default for gdepthc (mm in the
    /// default set, the system's length otherwise), as the report's work.gdepthc.</summary>
    internal static UnitDef GuidedSeatingDepthUnit(UnitSet u) => u[GuidedSeatingDepthKey, Quantity.Length];

    /// <summary>The case volume left with the projectile seated (its tail shape counted), as the solver uses it. Its
    /// own ruler, kept under GRT's ValueUnits key "Vb"; until one is chosen grain H2O, as the case volume.</summary>
    static InfoRow EffCaseVolume(FieldViewModel casevol, FieldViewModel dbul, FieldViewModel gdepth, FieldViewModel tailType,
        FieldViewModel tailA, FieldViewModel tailB, FieldViewModel tailH) =>
        new(Strings.Get("Grid_EffCaseVolume"), () =>
        {
            var unit = EffCaseVolumeUnit(casevol.Units);
            var v = Finite(Geometry.VbSeated(casevol.BaseValue ?? 0, dbul.BaseValue ?? 0, gdepth.BaseValue ?? 0,
                tailA.BaseValue ?? 0, tailB.BaseValue ?? 0, tailH.BaseValue ?? 0, (int)(tailType.BaseValue ?? 0)));
            return (v is double d ? unit.FromBase(d).ToString("F" + unit.Decimals, CultureInfo.InvariantCulture) : "",
                FileUnits.Pretty(unit.Symbol));
        }, casevol, dbul, gdepth, tailType, tailA, tailB, tailH)
        {
            Info = Strings.Find("Info_Grid_EffCaseVolume"),
            CycleUnit = u => u.With(EffCaseVolumeKey, UnitCatalog.Next(EffCaseVolumeUnit(u))),
        };

    const string EffCaseVolumeKey = "Vb";

    /// <summary>The eff. case volume's unit: the one its ruler picked, else grain H2O in every unit system, the same
    /// default as the case volume (also the report's).</summary>
    internal static UnitDef EffCaseVolumeUnit(UnitSet u) => u[EffCaseVolumeKey, Quantity.Volume];

    const double KgPerM2PerLbPerIn2 = 0.45359237 / (0.0254 * 0.0254);

    /// <summary>Mass over diameter squared, as GRT shows its gsd key: lb/in² in imperial, g/mm² (its default, which
    /// Change all units to ▸ metric keeps) otherwise.</summary>
    static InfoRow SectionalDensity(FieldViewModel mp, FieldViewModel dbul) =>
        new(Strings.Get("Grid_SectionalDensity"), () =>
        {
            bool imperial = dbul.Units[Quantity.Length] == UnitCatalog.Inch;
            var kgPerM2 = Finite(mp.BaseValue / (dbul.BaseValue * dbul.BaseValue));
            return (kgPerM2 is double v
                ? (imperial ? v / KgPerM2PerLbPerIn2 : v / 1000).ToString("0.0000", CultureInfo.InvariantCulture) : "",
                imperial ? "lb/in²" : "g/mm²");
        }, mp, dbul);

    static double? Finite(double? v) => v is double d && double.IsFinite(d) ? d : null;
}

/// <summary>A value GRT works out from inputs and shows grayed (projectile path, sectional density). It
/// follows its inputs' edits and unit switches.</summary>
public sealed partial class InfoRow : ObservableObject
{
    readonly Func<(string Text, string Unit)> _calc;

    public InfoRow(string label, Func<(string Text, string Unit)> calc, params FieldViewModel[] inputs)
    {
        Label = label;
        _calc = calc;
        foreach (var f in inputs)
            f.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(FieldViewModel.BaseValue) or nameof(FieldViewModel.UnitLabel)) Update(); };
        Update();
    }

    /// <summary>Also recomputes when one of <paramref name="sections"/> is written or the load is undone/redone (section "").</summary>
    public InfoRow(string label, Func<(string Text, string Unit)> calc, LoadDocument doc, string[] sections, params FieldViewModel[] inputs)
        : this(label, calc, inputs)
    {
        _doc = doc;
        _sections = sections;
        doc.ValueChanged += OnValueChanged;
    }

    LoadDocument? _doc;
    string[] _sections = [];

    void OnValueChanged(LoadDocument _, string s, string __)
    {
        if (s.Length == 0 || _sections.Any(x => s.Equals(x, StringComparison.OrdinalIgnoreCase))) Update();
    }

    /// <summary>Stops following the document (its tab closed).</summary>
    public void Detach()
    {
        if (_doc != null) _doc.ValueChanged -= OnValueChanged;
        _doc = null;
    }

    public string Label { get; }
    /// <summary>GRT's hover help for this value, shown on the info line; null where GRT has none.</summary>
    public string? Info { get; init; }
    /// <summary>GRT's ★ on the row (as FieldViewModel.Assist); null for none.</summary>
    public ICommand? Assist { get; init; }
    public bool HasAssist => Assist != null;
    /// <summary>GRT's pencil "Edit.." button in place of the value and unit, showing Text (the gas leakage editor);
    /// null for none.</summary>
    public ICommand? Edit { get; init; }
    public bool HasEdit => Edit != null;
    /// <summary>The row opens something to edit (★ or Edit..): its label stays white, not the worked-out gray.</summary>
    public bool IsEditable => HasAssist || HasEdit;
    /// <summary>What the gray label means, for screen readers only (its HelpText): GMP works the
    /// value out and it can't be edited. Null for a row that opens an editor (its label stays white).</summary>
    public string? ToneHelp => IsEditable ? null : Strings.Get("Field_Tone_Derived");
    /// <summary>The units after a ruler click on this row; null when the row has no ruler of its own.</summary>
    public Func<UnitSet, UnitSet>? CycleUnit { get; init; }
    /// <summary>The ruler, wired by the document to CycleUnit; null where units can't be changed.</summary>
    public ICommand? ChangeUnit { get; set; }
    public bool HasRuler => ChangeUnit != null;
    /// <summary>Text carries its own unit and spans the value and unit columns (the guided seating depth's
    /// "0.382 in (+22%)"); the unit column holds only the ruler.</summary>
    public bool UnitInText { get; init; }
    public int ValueSpan => UnitInText ? 2 : 1;
    [ObservableProperty] string _text = "";
    [ObservableProperty] string _unit = "";

    /// <summary>Recomputes, e.g. after the display units changed.</summary>
    public void Update() => (Text, Unit) = _calc();
}
