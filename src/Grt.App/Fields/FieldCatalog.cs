// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

using Grt.Engine;

namespace Grt.App.Fields;

public enum FieldKind { Text, Number, Integer, Flag }

public enum FieldTone { Normal, Danger, Good, Dim }

/// <summary>One .grtload input as the form shows it. Quantity is set for inputs whose display unit
/// follows the document's UnitSet; FileUnit is the unit GRT writes and is shown
/// as-is for the other inputs. Decimals rounds the shown value of an input without a Quantity (null: 10
/// significant digits; k, Ba, a0, z1 and z2 show 5 decimals). Tone colors it as GRT does (max. allowed pressure, initial
/// pressure and bullet resistance red, Sebert factor and powder temperature green, eff. cross section's label gray); presentation only. ChoiceKeys names an Integer input's values 0, 1, … for GRT's dropdown (tail type; ladder steps from ChoiceFirst). Which inputs the grids show, and where, is GridRows'.</summary>
public sealed record FieldDef(string Section, string Name, FieldKind Kind, Quantity? Quantity = null, string FileUnit = "",
    int? Decimals = null)
{
    public string LabelKey => $"Field_{Section}_{Name}";
    public FieldTone Tone { get; init; }
    /// <summary>Shown with all its decimals, trailing zeros kept, when its display unit is grain (powder mass and
    /// the ladder's step size read 46.50 as the ladder strip does).</summary>
    public bool KeepsGrainZeros { get; init; }
    public IReadOnlyList<string>? ChoiceKeys { get; init; }
    /// <summary>The input's value for the first choice; the others follow 1 by 1 (ladder steps: 1).</summary>
    public int ChoiceFirst { get; init; }
    /// <summary>The choices are counts, not names: a value outside them shows as the nearest one (as the ladder runs
    /// it), and reports print the plain number.</summary>
    public bool ChoicesAreCounts { get; init; }
    /// <summary>The standard value a 0 stands for (a powder's tcc and tch, Solver.Coefficients); null for other inputs.</summary>
    public double? Standard { get; init; }
    /// <summary>The lowest and highest value the box takes, in the stored unit (Sebert factor 0 to 1, as its help
    /// says); a value outside is refused and outlined. Null: no limit.</summary>
    public double? Min { get; init; }
    public double? Max { get; init; }
}

/// <summary>DbTable: the ReloadingDb table its "Choose from database…" row searches (null: no row).
/// NameFields: the inputs that name the chosen entry in that row; NoteField follows them in parentheses.</summary>
public sealed record FieldGroupDef(string Section, string TitleKey, string? DbTable, IReadOnlyList<FieldDef> Fields)
{
    public IReadOnlyList<string> NameFields { get; init; } = [];
    public string? NoteField { get; init; }
}

/// <summary>GRT's four input groups, fields in GRT's file order (pinned by CatalogOrder_FollowsGrtsFileOrder); GMP's own
/// inputs (roundcount, tuner, cbto, bbto, primer, brass) last.</summary>
public static class FieldCatalog
{
    static FieldDef T(string s, string n) => new(s, n, FieldKind.Text);
    static FieldDef N(string s, string n, string unit = "", int? decimals = null) => new(s, n, FieldKind.Number, null, unit, decimals);
    static FieldDef I(string s, string n) => new(s, n, FieldKind.Integer);
    static FieldDef F(string s, string n) => new(s, n, FieldKind.Flag);
    static FieldDef Q(string s, string n, Quantity q, string unit) => new(s, n, FieldKind.Number, q, unit);

    /// <summary>Most steps the "Loading ladder steps" dropdown offers: the load and up to LadderDriver.MaxSteps
    /// lighter charges (GRT offers 10).</summary>
    public const int MaxLadderCount = LadderDriver.MaxSteps + 1;

    /// <summary>The powder constants k, Ba, a0, z1 and z2 show at most 5 decimals (0.00000) wherever
    /// GMP shows them; files, the database and the calculations keep their full precision.</summary>
    public const int ConstantDecimals = 5;

    /// <summary>k, Ba, a0, z1 or z2.</summary>
    public static bool IsConstant(string name) => name is "k" or "Ba" or "a0" or "z1" or "z2";

    /// <summary>A powder constant as shown: at most 5 decimals, trailing zeros dropped (as the grid shows numbers).</summary>
    public static string ShowConstant(double v, IFormatProvider culture) =>
        v.ToString("0." + new string('#', ConstantDecimals), culture);

    /// <summary>GRT's "Loading ladder steps" dropdown: "1 (disabled)", then 2 to <see cref="MaxLadderCount"/>.</summary>
    static FieldDef LadderCount => I("propellant", "laddercnt") with
    {
        ChoiceKeys = ["Choice_Ladder_Disabled",
            .. Enumerable.Range(2, MaxLadderCount - 1).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))],
        ChoiceFirst = 1, ChoicesAreCounts = true,
    };

    public static IReadOnlyList<FieldGroupDef> Groups { get; } =
    [
        new("caliber", "Group_caliber", "caliber",
        [
            T("caliber", "CaliberName"), Q("caliber", "oal", Quantity.Length, "mm"),
            Q("caliber", "caselen", Quantity.Length, "mm"), Q("caliber", "casevol", Quantity.Volume, "cm3"),
            Q("caliber", "Dz", Quantity.Length, "mm"), Q("caliber", "Aeff", Quantity.Area, "mm2") with { Tone = FieldTone.Dim },
            Q("caliber", "pMaxZul", Quantity.Pressure, "bar") with { Tone = FieldTone.Danger },
            N("caliber", "sebert") with { Tone = FieldTone.Good, Min = 0, Max = 1 },
            Q("caliber", "ps", Quantity.Pressure, "bar") with { Tone = FieldTone.Danger }, F("caliber", "shotshell"),
        ]) { NameFields = ["CaliberName"] },
        new("gun", "Group_gun", null,
        [
            // Typed-value limits (Min/Max, in the file unit) follow GRT's own input limits: barrel at most 2 m, twist
            // 0 or more, Ba 0.1–15, k 1.0001–1.5, powder temperature −20–60 °C. Values already in a file are kept.
            T("gun", "GunName"), Q("gun", "xe", Quantity.Length, "mm") with { Max = 2000 }, Q("gun", "twistlen", Quantity.Length, "mm") with { Min = 0 },
            Q("gun", "mgun", Quantity.GunMass, "kg"),
            Q("gun", "gjump", Quantity.Length, "mm"),
            // GMP's own: the load's barrel round count and tuner setting; the gun database leaves them out
            I("gun", "roundcount"), T("gun", "tuner"),
        ]),
        new("projectile", "Group_projectile", "projectile",
        [
            T("projectile", "ProjectileName"), T("projectile", "mname"), T("projectile", "pname"),
            T("projectile", "lotid"), Q("projectile", "Dbul", Quantity.Length, "mm"),
            Q("projectile", "mp", Quantity.Mass, "g"), Q("projectile", "gdepth", Quantity.Length, "mm"),
            Q("projectile", "glen", Quantity.Length, "mm"), Q("projectile", "gpressure", Quantity.Pressure, "bar") with { Tone = FieldTone.Danger },
            Q("projectile", "gtailh", Quantity.Length, "mm"), Q("projectile", "gTailDiaA", Quantity.Length, "mm"),
            Q("projectile", "gTailDiaB", Quantity.Length, "mm"), I("projectile", "gTailType") with { ChoiceKeys = ["Choice_TailType_Flatbase", "Choice_TailType_Hollowbase", "Choice_TailType_Boattail"] },
            N("projectile", "g1bc"), N("projectile", "g7bc"),
            T("projectile", "gUBCS"),
            Q("projectile", "gfriction", Quantity.Pressure, "bar") with { Tone = FieldTone.Danger },
            // GMP's own (GRT skips inputs it doesn't know): comparator measurements for the report and plugins
            Q("projectile", "cbto", Quantity.Length, "mm"), Q("projectile", "bbto", Quantity.Length, "mm"),
        ]) { NameFields = ["ProjectileName"] },
        new("propellant", "Group_propellant", "propellant",
        [
            T("propellant", "mname"), T("propellant", "pname"), T("propellant", "lotid"),
            N("propellant", "Ba", decimals: ConstantDecimals) with { Min = 0.1, Max = 15 }, N("propellant", "Qex", "kJ/kg"), N("propellant", "k", decimals: ConstantDecimals) with { Min = 1.0001, Max = 1.5 },
            N("propellant", "a0", decimals: ConstantDecimals), N("propellant", "a1"),
            N("propellant", "z1", decimals: ConstantDecimals), N("propellant", "z2", decimals: ConstantDecimals),
            N("propellant", "pn") with { Standard = 1 },   // GMP's own: pressure exponent
            N("propellant", "eta", "cm3/kg"), Q("propellant", "pc", Quantity.Density, "kg/m3"), Q("propellant", "pcd", Quantity.Density, "kg/m3"),
            Q("propellant", "pt", Quantity.Temperature, "Cel") with { Tone = FieldTone.Good, Min = -20, Max = 60 }, N("propellant", "tcc") with { Standard = Solver.DefaultTcc },
            N("propellant", "tch") with { Standard = Solver.DefaultTch },
            Q("propellant", "mc", Quantity.Mass, "g") with { KeepsGrainZeros = true }, LadderCount,
            Q("propellant", "laddermc", Quantity.Mass, "g") with { KeepsGrainZeros = true },
            // GMP's own: information for the report (primer and brass)
            T("propellant", "primer"), T("propellant", "brass"),
        ]) { NameFields = ["mname", "pname"], NoteField = "lotid" },
    ];
}
