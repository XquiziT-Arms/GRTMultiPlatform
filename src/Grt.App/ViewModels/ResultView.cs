// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;

namespace Grt.App.ViewModels;

public enum ResultKind { Plain, Pressure, Velocity, Energy, Time }

/// <summary>One label/value pair of GRT's results. Kind colors label and value (pressure red, velocity violet,
/// energy teal, time yellow); Column is GRT's left (0) or right (1) column. Unit is the quantity whose result unit
/// the value is shown in, the one the row's ruler cycles; null for a row without a changeable unit
/// (percent, ms, krpm, factors).</summary>
public sealed record SummaryRow(string Label, string Value, ResultKind Kind = ResultKind.Plain, int Column = 0, Quantity? Unit = null)
{
    /// <summary>GRT's ruler on hover: the row's value has a unit the Results pane can change.</summary>
    public bool HasRuler => Unit != null;
    public bool IsPressure => Kind == ResultKind.Pressure;
    public bool IsVelocity => Kind == ResultKind.Velocity;
    public bool IsEnergy => Kind == ResultKind.Energy;
    public bool IsTime => Kind == ResultKind.Time;
}

/// <summary>One "Label: value" of GRT's lines under the caliber; Tail follows the value (", " or " (Loading ladder)").</summary>
public sealed record ResultPart(string Label, string Value, string Tail = "");

/// <summary>One ladder column of GRT's strip. Step is the step number, or "Load" for the load itself
/// (IsLoad); Run is what the box selects (the step's index, -1 for the load); Warn marks a pressure near or
/// over the maximum (a step without numbers says "invalid" instead); Hazard a pressure at or over it (GRT's hazard diamond there, its
/// orange warning triangle for the rest of Warn).</summary>
public sealed record LadderRow(string Step, string Charge, string LoadRatio, string MaxPressure, string MuzzleVelocity,
    string MuzzleEnergy, string Burnt, bool Warn, bool IsLoad, int Run = -1, bool Hazard = false)
{
    /// <summary>The orange warning triangle: Warn without Hazard.</summary>
    public bool Caution => Warn && !Hazard;

    /// <summary>The charge without its unit, as GRT's box shows it (39.50).</summary>
    public string Amount => Charge.Split(' ')[0];

    /// <summary>The step's results on hover (the box shows charge and load ratio); "invalid" for a step
    /// without numbers.</summary>
    public string Tip => MaxPressure.Length == 0 ? LoadRatio : string.Join("\n",
        $"{Strings.Get("Result_MaxPressure")}: {MaxPressure}", $"{Strings.Get("Result_MuzzleVelocity")}: {MuzzleVelocity}",
        $"{Strings.Get("Result_MuzzleEnergy")}: {MuzzleEnergy}", $"{Strings.Get("Result_Burnt")}: {Burnt}");
}

public enum PressureLevel { Ok, NearMax, OverMax }

/// <summary>Engine results as display text in the document's units. Engine units: pressure bar,
/// velocity m/s, energy J, time ms, mass kg; Efficiency and z are fractions.</summary>
public static class ResultView
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static bool HasNumbers(Result r) => !(r.invalidData || r.invalidPressure || r.invalidPropellant);

    /// <summary>The words that say which model made a result: "" for GRT, "BNP1 model" and, for a seeded powder,
    /// ", Ba seeded from Gordon's Reloading Tool for this load" (from <see cref="Result.ModelLabel"/>).</summary>
    public static string ModelText(string modelLabel) =>
        modelLabel.Length == 0 ? ""
        : modelLabel.EndsWith("seeded from GRT", StringComparison.Ordinal) ? Strings.Get("Label_Bnp1Model") + ", " + Strings.Get("Label_Bnp1SeededLoad")
        : Strings.Get("Label_Bnp1Model");

    /// <summary>The model label of a tool that has only the settings, not a result: "" for GRT, "BNP1 model" for BNP1.</summary>
    public static string ModelText(Settings s) => s.Model == InteriorModel.Bnp1 ? Strings.Get("Label_Bnp1Model") : "";

    /// <summary>GRT's result-value lists (blank = its default two columns): one row per known
    /// name, Column = the list's column. Spin is the bullet's muzzle spin in 1000 rpm, "-" without a twist length;
    /// recoil values are "-" without a gun weight. Unknown names are skipped, as GRT does.</summary>
    public static IReadOnlyList<SummaryRow> Summary(Result r, UnitSet u, string? lists = null)
    {
        if (!HasNumbers(r)) return [];
        var rows = new List<SummaryRow>();
        var cols = ResultValueLists.Columns(lists);
        for (int c = 0; c < cols.Count; c++)
            foreach (var name in cols[c])
                if (Row(name, r, u) is { } row) rows.Add(row with { Column = c });
        return rows;
    }

    /// <summary>The Results tab's big line: peak pressure and muzzle velocity, the two values most users
    /// look for, whatever GRT's lists hold. Same values as the lists; the label starts with a capital. Empty for a
    /// result without numbers. No ruler of its own: the toolbar's units button and the lists' rulers set the
    /// result units it shows.</summary>
    public static IReadOnlyList<SummaryRow> Headline(Result r, UnitSet u) =>
        !HasNumbers(r) ? [] : [.. ((string[])["maxpressure", "muzzlevelocity"]).Select(n => Row(n, r, u)!)
            .Select(x => x with { Label = char.ToUpper(x.Label[0], CultureInfo.CurrentCulture) + x.Label[1..], Unit = null })];

    /// <summary>The GRT column of Compare with GRT: GRT's peak pressure, muzzle velocity and burnt propellant, formatted
    /// as the BNP1 values, in <paramref name="column"/>. Empty for a result without numbers.</summary>
    public static IReadOnlyList<SummaryRow> CompareRows(Result grt, UnitSet u, int column)
    {
        if (!HasNumbers(grt)) return [];
        var grtWord = Strings.Get("Label_GrtColumn");
        return new[] { "maxpressure", "muzzlevelocity", "burnratio" }
            .Select(n => Row(n, grt, u)!)
            .Select(r => r with { Label = grtWord + " " + r.Label, Column = column })
            .ToList();
    }

    /// <summary>A result value as the Results panel shows it (the designed report's results); <paramref name="decimals"/>
    /// overrides the panel's decimals. "" for an unknown name or a result without numbers.</summary>
    public static string Value(string name, Result r, UnitSet u, int? decimals = null) =>
        HasNumbers(r) && Row(name, r, u, decimals) is { } row ? row.Value : "";

    /// <summary>The Results panel's label of a result value name (ResultValueLists.Names), or null for an unknown name.</summary>
    public static string? Label(string name) => name.ToLowerInvariant() switch
    {
        "optimalbarreltime" => Strings.Format("Result_ObtTime", ""),
        var n => LabelKeys.TryGetValue(n, out var key) ? Strings.Get(key) : null,
    };

    static readonly Dictionary<string, string> LabelKeys = new()
    {
        ["maxpressure"] = "Result_MaxPressure", ["muzzlepressure"] = "Result_MuzzlePressure",
        ["muzzleenergy"] = "Result_MuzzleEnergy", ["muzzlevelocity"] = "Result_MuzzleVelocity",
        ["muzzletime"] = "Result_MuzzleTime", ["bulletleadtime"] = "Result_Blt", ["outflowvelocity"] = "Result_Outflow",
        ["muzzlerpm"] = "Result_Spin", ["recoilenergy"] = "Result_RecoilEnergy", ["factors"] = "Result_IpscMip",
        ["factoripsc"] = "Result_Ipsc", ["factormip"] = "Result_Mip", ["loadratio"] = "Result_LoadRatio",
        ["burnratio"] = "Result_Burnt", ["efficiency"] = "Result_Efficiency", ["impulse"] = "Result_Impulse",
        ["impulseprojectile"] = "Result_ImpulseProjectile", ["impulsepropellant"] = "Result_ImpulsePropellant",
        ["recoilforce"] = "Result_RecoilForce", ["recoilvelocity"] = "Result_RecoilVelocity",
    };

    static SummaryRow? Row(string name, Result r, UnitSet u, int? decimals = null)
    {
        UnitDef p = u.Result(Quantity.Pressure), e = u.Result(Quantity.Energy), v = u.Result(Quantity.Velocity),
            imp = u.Result(Quantity.Impulse), f = u.Result(Quantity.Force);
        // the panel's mask, or the override's
        string M(string mask) => decimals is { } d ? DecimalsMask(d) : mask;
        string Recoil(double value, UnitDef unit) => value > 0 ? Q(value, unit, M(Mask(unit))) : "-";
        // a row whose value is in a result unit names its quantity: the row's ruler cycles that unit
        SummaryRow Of(string key, string value, ResultKind kind = ResultKind.Plain, Quantity? unit = null) =>
            new(Strings.Get(key), value, kind, Unit: unit);
        return name.ToLowerInvariant() switch
        {
            "maxpressure" => Of("Result_MaxPressure", Q(r.MaxPressure, p, M("0")), ResultKind.Pressure, Quantity.Pressure),
            "muzzlepressure" => Of("Result_MuzzlePressure", Q(r.MuzzlePressure, p, M("0")), ResultKind.Pressure, Quantity.Pressure),
            "muzzleenergy" => Of("Result_MuzzleEnergy", Q(r.MuzzleEnergy, e, M("0")), ResultKind.Energy, Quantity.Energy),
            "muzzlevelocity" => Of("Result_MuzzleVelocity", Q(r.MuzzleVelocity, v, M("0.0")), ResultKind.Velocity, Quantity.Velocity),
            "muzzletime" => Of("Result_MuzzleTime", Ms(r.MuzzleTime, M("0.0000")), ResultKind.Time),
            "bulletleadtime" => Of("Result_Blt", Ms(r.BulletLeadTime10Pmax, M("0.0000")), ResultKind.Time),
            "optimalbarreltime" => new(Strings.Format("Result_ObtTime",
                r.OptimalBarrelTimeNode.Length > 0 ? " " + r.OptimalBarrelTimeNode : ""), Ms(r.OptimalBarrelTime, M("0.0000")), ResultKind.Time),
            "outflowvelocity" => Of("Result_Outflow", Q(r.OutflowVelocity, v, M("0.0")), ResultKind.Velocity, Quantity.Velocity),
            "muzzlerpm" => Of("Result_Spin", r.MuzzleRPM > 0 ? (r.MuzzleRPM / 1000).ToString(M("0.0"), Inv) + " krpm" : "-"),
            "recoilenergy" => Of("Result_RecoilEnergy", r.RecoilEnergy > 0 ? Q(r.RecoilEnergy, e, M("0.00")) : "-", ResultKind.Energy, Quantity.Energy),
            "factors" => Of("Result_IpscMip", r.IPSCFaktor.ToString(M("0"), Inv) + ", " + r.MIPFaktor.ToString(M("0"), Inv)),
            "factoripsc" => Of("Result_Ipsc", r.IPSCFaktor.ToString(M("0"), Inv)),
            "factormip" => Of("Result_Mip", r.MIPFaktor.ToString(M("0"), Inv)),
            "loadratio" => Of("Result_LoadRatio", Pct(r.LoadRatio, M("0.0"))),
            "burnratio" => Of("Result_Burnt", Pct(r.z, M("0.0"))),
            "efficiency" => Of("Result_Efficiency", Pct(r.Efficiency, M("0.0")), ResultKind.Energy),
            "impulse" => Of("Result_Impulse", Recoil(r.RecoilImpulse, imp), unit: Quantity.Impulse),
            "impulseprojectile" => Of("Result_ImpulseProjectile", Recoil(r.RecoilImpulseProjectile, imp), unit: Quantity.Impulse),
            "impulsepropellant" => Of("Result_ImpulsePropellant", Recoil(r.RecoilImpulsePropellant, imp), unit: Quantity.Impulse),
            "recoilforce" => Of("Result_RecoilForce", Recoil(r.RecoilForce, f), unit: Quantity.Force),
            "recoilvelocity" => Of("Result_RecoilVelocity", Recoil(r.RecoilVelocity, v), ResultKind.Velocity, Quantity.Velocity),
            _ => null,
        };
    }

    /// <summary>A .NET mask with <paramref name="decimals"/> decimals (0-9).</summary>
    public static string DecimalsMask(int decimals) =>
        Math.Clamp(decimals, 0, 9) is var d and > 0 ? "0." + new string('0', d) : "0";

    static string Ms(double ms, string mask) => ms.ToString(mask, Inv) + " ms";
    static string Pct(double f, string mask) => (f * 100).ToString(mask, Inv) + " %";

    internal static string Ms(double ms) => ms.ToString("0.0000", Inv) + " ms";
    internal static string Pct(double f) => (f * 100).ToString("0.0", Inv) + " %";
    internal static string Whole(double v) => v.ToString("0", Inv);

    internal static string Mask(UnitDef u) => u.Decimals > 0 ? "0." + new string('0', u.Decimals) : "0";

    /// <summary>GRT's pressure check (InnerBallistikData.JSONResult): over when Pmax ≥ the maximum,
    /// near when Pmax &gt; 0.9 · the maximum. maxAllowedPressure is bar; 0 = not set.</summary>
    public static PressureLevel Level(Result r, double maxAllowedPressure) =>
        !HasNumbers(r) || maxAllowedPressure <= 0 ? PressureLevel.Ok
        : r.MaxPressure >= maxAllowedPressure ? PressureLevel.OverMax
        : r.MaxPressure > 0.9 * maxAllowedPressure ? PressureLevel.NearMax
        : PressureLevel.Ok;

    /// <summary>Every set validity flag (errors first), as text, plus GRT's warning when the peak pressure
    /// is near or over maxAllowedPressure (see Level). ThruPressureMax is not a warning: it only says the
    /// propellant was still burning at peak pressure. Then GRT's other notes on a valid result, in GMP's words (friction
    /// energy below zero, under 85 % burnt, load ratio over 103 % and 115 % or more, shot shell) and last its note on a
    /// too short guided seating depth.</summary>
    public static IReadOnlyList<string> Messages(Result r, double maxAllowedPressure = 0)
    {
        var keys = new List<string>();
        if (r.invalidData) keys.Add("Flag_invalidData");
        if (r.invalidPressure) keys.Add(r.Bnp1TimedOut ? "Flag_Bnp1TimedOut" : "Flag_invalidPressure");
        if (r.invalidPropellant) keys.Add("Flag_invalidPropellant");
        if (r.PropellantChargeTooHigh) keys.Add("Flag_PropellantChargeTooHigh");
        if (r.PropellantChargeTooSmall) keys.Add("Flag_PropellantChargeTooSmall");
        if (r.FrictionTooLow) keys.Add("Flag_FrictionTooLow");   // an error in GRT's notes; the numbers stay
        switch (Level(r, maxAllowedPressure))
        {
            case PressureLevel.OverMax: keys.Add("Flag_PressureOverMax"); break;
            case PressureLevel.NearMax: keys.Add("Flag_PressureNearMax"); break;
        }
        if (r.Bnp1FastPowder) keys.Add("Flag_Bnp1FastPowder");
        if (HasNumbers(r) && !r.BurnoutInBarrel) keys.Add("Flag_NoBurnoutInBarrel");
        if (r.PoorBurn) keys.Add("Flag_PoorBurn");
        if (r.CompressedCharge) keys.Add("Flag_CompressedCharge");
        if (r.ImpossibleFill) keys.Add("Flag_ImpossibleFill");
        if (r.ShotShell) keys.Add("Flag_ShotShell");
        if (r.GuidedSeatingDepthTooSmall) keys.Add("Flag_GuidedSeatingDepthTooSmall");   // GRT's inspector note
        return keys.Select(Strings.Get).ToList();
    }

    /// <summary>The speed caution beside the pressure warnings (<see cref="ChronoVsSim.Ahead(ChronoVsSimResult, double)"/>): how
    /// much faster the measured strings are than the model, at which charges, in the display units.</summary>
    public static string SpeedAheadText(SpeedAhead a, UnitSet u)
    {
        var (vel, mass) = (u.Result(Quantity.Velocity), u["charge", Quantity.Mass]);
        var charges = a.MaxChargeKg - a.MinChargeKg < 1e-9 ? ChargeNumber(a.MinChargeKg, mass)
            : ChargeNumber(a.MinChargeKg, mass) + "–" + ChargeNumber(a.MaxChargeKg, mass);
        return Strings.Format("Flag_SpeedAhead", vel.FromBase(a.MeanGapMs).ToString("0", Inv), vel.Label,
            a.MeanPercent.ToString("0.0", Inv), charges, mass.Label);
    }

    /// <summary>One row per ladder step plus the load itself, smallest charge first as GRT's strip reads
    /// (the load in its place); empty when the ladder is off.</summary>
    public static IReadOnlyList<LadderRow> Ladder(ComputeOutcome o, UnitSet u)
    {
        if (o.Steps.Count == 0) return [];
        var mass = LoadChargeUnit(u);
        return o.Steps.Select(s => (Step: (s.Index + 1).ToString(Inv), Kg: s.ChargeKg, Result: s.Result, Run: s.Index))
            .Append((Step: Strings.Get("Ladder_Load"), Kg: o.MainChargeKg, Result: o.Main, Run: -1))
            .OrderBy(s => s.Kg)   // stable: equal charges keep step order, the load after its steps
            .Select(s => Row(s.Step, s.Kg, s.Result, s.Run))
            .ToList();

        LadderRow Row(string step, double kg, Result r, int run) => HasNumbers(r)
            ? new(step, Charge(kg, mass), (r.LoadRatio * 100).ToString("0.0", Inv) + " %",
                Q(r.MaxPressure, u.Result(Quantity.Pressure), "0"),
                Q(r.MuzzleVelocity, u.Result(Quantity.Velocity), "0.0"),
                Q(r.MuzzleEnergy, u.Result(Quantity.Energy), "0"),
                (r.z * 100).ToString("0.0", Inv) + " %",
                Level(r, o.MaxAllowedPressure) != PressureLevel.Ok, run < 0, run,
                Hazard: Level(r, o.MaxAllowedPressure) == PressureLevel.OverMax)
            : new(step, Charge(kg, mass), Strings.Get("Ladder_Invalid"), "", "", "", "", false, run < 0, run);   // "invalid" says it; no pressure mark
    }

    /// <summary>The unit of the load's charge on Results (the ladder boxes and the heading): the Powder mass
    /// field's, so both follow its ruler and the unit doesn't flip when a box is clicked.</summary>
    public static UnitDef LoadChargeUnit(UnitSet u) => u["mc", Quantity.Mass];

    /// <summary>A charge (engine kg) as a result elsewhere (chart legend, exports, tools), in GRT's `charge`
    /// key's unit: two decimals in grain as GRT shows it (45.10), three in g so 0.4 gr ladder steps (0.026 g)
    /// stay distinct.</summary>
    public static string Charge(double kg, UnitSet u) => Charge(kg, u["charge", Quantity.Mass]);

    public static string Charge(double kg, UnitDef mass) =>
        Q(kg, mass, mass == UnitCatalog.Grain ? "0.00" : "0.000");

    /// <summary>A charge mass without its unit, as the table shows it: "40.00" grain, "2.600" g.</summary>
    public static string ChargeNumber(double kg, UnitDef mass) =>
        mass.FromBase(kg).ToString(mass == UnitCatalog.Grain ? "0.00" : "0.000", Inv);

    /// <summary>Engine value → display unit. Engine base units equal UnitDef base units except mass (both kg).</summary>
    internal static string Q(double engineValue, UnitDef unit, string format) =>
        unit.FromBase(engineValue).ToString(format, Inv) + " " + unit.Label;
}
