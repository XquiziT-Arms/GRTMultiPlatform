// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using EngineUnits = Grt.Engine.Units;

namespace Grt.Core;

/// <summary>GunMass is a separate quantity because a gun's weight shows in kg/lb, not g/grain.</summary>
public enum Quantity { Length, Pressure, Mass, Velocity, Energy, Volume, GunMass, Temperature, Area, Density, Impulse, Force }

/// <summary>A display unit. Symbol is GRT's own spelling; Factor is one unit expressed in
/// the base unit (Length m, Pressure bar, Mass and GunMass kg, Velocity m/s, Energy J, Volume m³, Temperature °C, Area m², Density kg/m³, Impulse N·s, Force kN, as the engine's RecoilForce); Offset is added after the
/// factor (only °F has one). Decimals is how
/// many decimal places an input in this unit shows (trailing zeros dropped).</summary>
public sealed record UnitDef(Quantity Quantity, string Symbol, double Factor, int Decimals, double Offset = 0)
{
    /// <summary>The spelling shown to the user ("gr" for grain); Symbol stays GRT's stored one.</summary>
    public string Label => Symbol switch { "grain" => "gr", "grain H2O" => "gr H2O", "lbsec" => "lbf·s", _ => Symbol };

    public double ToBase(double value) => value * Factor + Offset;
    public double FromBase(double value) => (value - Offset) / Factor;
}

public static class UnitCatalog
{
    public static readonly UnitDef Millimetre = new(Quantity.Length, "mm", 0.001, 2);
    public static readonly UnitDef Inch = new(Quantity.Length, "in", 0.0254, 3);
    public static readonly UnitDef Bar = new(Quantity.Pressure, "bar", 1, 0);
    public static readonly UnitDef Psi = new(Quantity.Pressure, "psi", EngineUnits.BarPerPsi, 0);
    public static readonly UnitDef Gram = new(Quantity.Mass, "g", 0.001, 3);
    public static readonly UnitDef Grain = new(Quantity.Mass, "grain", EngineUnits.Grain, 2);
    public static readonly UnitDef MetrePerSecond = new(Quantity.Velocity, "m/s", 1, 1);
    public static readonly UnitDef FootPerSecond = new(Quantity.Velocity, "ft/s", EngineUnits.Foot, 0);
    public static readonly UnitDef Joule = new(Quantity.Energy, "J", 1, 0);
    public static readonly UnitDef FootPound = new(Quantity.Energy, "ft-lb", 1.3558179483314004, 0);
    public static readonly UnitDef CubicCentimetre = new(Quantity.Volume, "cm3", 1e-6, 3);
    /// <summary>GRT's factor: 15.40135474 grain H2O per cm³ (water at ~0.99799 g/cm³), backed out of the
    /// cm3 values GRT saved for round grain-H2O entries; also its unit converter's cm³ H2O → grain H2O.</summary>
    public const double GrainH2OPerCm3 = 15.40135474;
    public static readonly UnitDef GrainH2O = new(Quantity.Volume, "grain H2O", 1e-6 / GrainH2OPerCm3, 2);
    /// <summary>Grams of water at the same density as grain H2O. 4 decimals: a gram is ~15.4 grains, so 2 cut a
    /// typed 3.5651 to 3.57, far coarser than grain H2O's 0.01.</summary>
    public static readonly UnitDef GramH2O = new(Quantity.Volume, "g H2O", GrainH2O.Factor * 0.001 / EngineUnits.Grain, 4);
    public static readonly UnitDef CubicMillimetre = new(Quantity.Volume, "mm3", 1e-9, 0);
    public static readonly UnitDef CubicInch = new(Quantity.Volume, "in3", 0.0254 * 0.0254 * 0.0254, 4);

    public static readonly UnitDef Kilogram = new(Quantity.GunMass, "kg", 1, 1);
    public static readonly UnitDef Pound = new(Quantity.GunMass, "lb", 0.45359237, 2);
    /// <summary>"Cel" is the symbol GRT stores; the field shows it as °C.</summary>
    public static readonly UnitDef Celsius = new(Quantity.Temperature, "Cel", 1, 1);
    public static readonly UnitDef Fahrenheit = new(Quantity.Temperature, "°F", 5.0 / 9, 1, -160.0 / 9);
    public static readonly UnitDef SquareMillimetre = new(Quantity.Area, "mm2", 1e-6, 3);
    public static readonly UnitDef SquareInch = new(Quantity.Area, "in2", 0.0254 * 0.0254, 4);
    public static readonly UnitDef KilogramPerCubicMetre = new(Quantity.Density, "kg/m3", 1, 2);
    public static readonly UnitDef PoundPerCubicFoot = new(Quantity.Density, "lb/ft3", 0.45359237 / (EngineUnits.Foot * EngineUnits.Foot * EngineUnits.Foot), 2);
    /// <summary>One pound-force in newtons: 0.45359237 kg × standard gravity 9.80665 m/s².</summary>
    public const double NewtonsPerPoundForce = 0.45359237 * 9.80665;
    /// <summary>GRT's impulse units, Ns ↔ lbsec ("lbsec" stored, shown as lbf·s); masks as GRT's report (-#.00).</summary>
    public static readonly UnitDef NewtonSecond = new(Quantity.Impulse, "Ns", 1, 2);
    public static readonly UnitDef PoundForceSecond = new(Quantity.Impulse, "lbsec", NewtonsPerPoundForce, 2);
    /// <summary>GRT's force units, cycled N → kN → lbf → N; masks as GRT's report (N and lbf -#, kN -#.00). The base is
    /// kN because the engine stores RecoilForce in kN, as GRT does (Solver: RecoilAcceleration × gun mass / 1000).</summary>
    public static readonly UnitDef Newton = new(Quantity.Force, "N", 0.001, 0);
    public static readonly UnitDef Kilonewton = new(Quantity.Force, "kN", 1, 2);
    public static readonly UnitDef PoundForce = new(Quantity.Force, "lbf", NewtonsPerPoundForce / 1000, 0);

    public static IReadOnlyList<UnitDef> All { get; } =
    [
        Millimetre, Inch, Bar, Psi, Gram, Grain, MetrePerSecond, FootPerSecond,
        Joule, FootPound, CubicCentimetre, GrainH2O, GramH2O, CubicMillimetre, CubicInch, Kilogram, Pound, Celsius, Fahrenheit,
        SquareMillimetre, SquareInch, KilogramPerCubicMetre, PoundPerCubicFoot,
        NewtonSecond, PoundForceSecond, Newton, Kilonewton, PoundForce,
    ];

    public static IEnumerable<UnitDef> For(Quantity q) => All.Where(u => u.Quantity == q);

    /// <summary>The unit after <paramref name="unit"/> among its quantity's, in catalog order, wrapping.</summary>
    public static UnitDef Next(UnitDef unit)
    {
        var all = For(unit.Quantity).ToList();
        return all[(all.IndexOf(unit) + 1) % all.Count];
    }

    /// <summary>The unit with this stored symbol (case-insensitive; "gr" = grain), or null.</summary>
    public static UnitDef? Find(string? symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol)) return null;
        var s = symbol.Trim();
        if (s.Equals("gr", StringComparison.OrdinalIgnoreCase)) s = "grain";
        // GRT's cfg spellings: mm², cm³, kg/m³, °C
        s = s.Replace('²', '2').Replace('³', '3');
        if (s == "°C") s = "Cel";
        s = s switch { "N·s" or "N-s" or "N*s" => "Ns", "lbf·s" or "lbf-s" or "lbf*s" or "lb·s" => "lbsec", _ => s };
        return All.FirstOrDefault(u => u.Symbol.Equals(s, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>The display units, as GRT's cfg ValueUnits: a unit per key (an input's name; results ask by
/// quantity) over a metric or imperial default. Immutable; With returns a copy. Parts whose symbol is not in
/// UnitCatalog are kept as written so ToCfg gives them back; they never affect a lookup.</summary>
public sealed class UnitSet
{
    readonly IReadOnlyDictionary<Quantity, UnitDef> _system;
    readonly string _systemName;
    readonly IReadOnlyDictionary<string, string> _keys;   // key → symbol as written

    UnitSet(string systemName, IReadOnlyDictionary<Quantity, UnitDef> system, IReadOnlyDictionary<string, string> keys) =>
        (_systemName, _system, _keys) = (systemName, system, keys);

    /// <summary>The system unit of <paramref name="q"/> (results, and anything not shown per field).</summary>
    public UnitDef this[Quantity q] => _system[q];

    /// <summary>The unit chosen for <paramref name="key"/>; when none is (or the one stored is not a <paramref name="q"/>
    /// unit), the key's own default, else the system unit.</summary>
    public UnitDef this[string key, Quantity q] => Chosen(key, q) ?? KeyDefault(key, q);

    /// <summary>GRT's fixed per-key defaults, the same in both systems. The eff. case
    /// volume ("Vb") defaults to grain H2O like the case volume (GRT's own is cm³).</summary>
    static readonly IReadOnlyDictionary<string, UnitDef> KeyDefaults =
        new Dictionary<string, UnitDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["casevol"] = UnitCatalog.GrainH2O, ["Vb"] = UnitCatalog.GrainH2O,
        };

    /// <summary>GRT's default unit per ValueUnits key, as its returns it (View ▸ Change all units to ▸
    /// default writes this into every key). Units missing from UnitCatalog (m, ms,
    /// hPa, °, …) are kept as GRT wrote them and never affect a lookup.</summary>
    static readonly IReadOnlyDictionary<string, string> GrtDefaults = BuildGrtDefaults();

    static Dictionary<string, string> BuildGrtDefaults()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Set(string unit, params string[] keys) { foreach (var k in keys) d.TryAdd(k, unit); }   // GRT: first match wins
        Set("m", "shootDistance", "range");
        Set("mm", "refdistance", "leakage.position", "leakage.width", "leakage.height");
        Set("1/min", "speed");
        Set("k 1/min", "MuzzleRPM");
        Set("ms", "time", "gjumptime");
        Set("mm", "projectile.gdia", "projectile.glen", "projectile.gtaildiaA", "projectile.gtaildiaB", "projectile.gtailh",
            "projectile.gdepthmax");
        Set("in", "projectile.caliber");
        Set("grain", "projectile.gmass");
        Set("bar", "gpressure", "projectile.gpressure", "gfriction", "projectile.gfriction");
        Set("g/mm²", "gsd", "projectile.gsd");
        Set("mm", "Dz", "Dbul", "glen", "gdepth", "gdepthc", "gdepthmax", "gtailh", "gtaildiaA", "gtaildiaB", "gjump",
            "distance", "oal", "xe", "xeEff");
        Set("grain", "mp");
        Set("kg", "mgun");
        Set("mm", "pLossGap", "pLossPos");
        Set("m/s", "ve", "velocity");
        Set("bar", "pmaxZul", "pressure", "ps");
        Set("mm²", "Aeff");
        Set("mm", "caselen", "caselenL2");
        Set("grain H2O", "casevol", "Vb");   // GRT: Vb cm³; GMP grain H2O like the case volume
        Set("mm", "bZug");
        Set("kJ/kg", "Qex");
        Set("cm³/g", "eta");
        Set("kg/m³", "pc", "pcd");
        Set("°C", "pt");
        Set("hPa", "po");
        Set("bar", "Lp");
        Set("g/ml", "Lr");
        Set("1/bar*s", "L01", "L02", "L03", "L04", "L05", "L06", "L07", "L08", "L09");
        Set("grain", "mc", "charge");
        Set("%", "mlv");
        Set("grain", "laddermc");
        Set("J", "EE", "energy");
        Set("mm", "dimension");
        Set("Ns", "impulse");
        Set("kN", "force");
        Set("in", "caliber");
        Set("mm", "c_E", "c_G", "c_G1", "c_H1", "c_H2", "c_h_", "c_L0", "c_L1", "c_L2", "c_L3", "c_P0", "c_P1", "c_P2", "c_R",
            "c_R1", "c_r1max", "c_R2", "c_r2_", "c_R3", "c_r_", "c_S", "c_s_", "c_F", "c_Z", "c_b_", "c_u_", "c_Fe",
            "c_Fe_proof", "c_Fe_auto");
        Set("°", "c_alpha", "c_alpha1", "c_i_", "c_delta", "c_w_");
        Set("mm²", "Q", "c_Q", "area");
        Set("mm", "c_N", "L1", "L2", "L3", "L4", "L5", "L6", "R", "R1", "R3", "E", "E1", "Emin");
        Set("°", "alpha", "beta", "delta", "α", "β", "δ", "alpha1", "α1", "angle");
        Set("mm", "fG", "P0", "P1", "P2", "S", "r1min", "r2", "H1", "H2", "G1", "G2", "F", "L3G");
        Set("bar", "Pmax", "PK", "PE");
        Set("mm", "M", "caliber.M");
        Set("J", "EE");
        Set("mm", "FLauf", "ZLauf", "b", "N", "u", "twistlen");
        Set("grain H2O", "V");
        Set("mm", "L0", "R0", "P0");
        Set("mm", "shot_D", "shot_G", "shot_T", "shot_H", "shot_L", "shot_B");
        return d;
    }

    /// <summary>The unit a key shows when none is chosen: in the default set GRT's per-key default (only the part
    /// before ':' counts, as GRT's lookup); otherwise the few fixed KeyDefaults; else the system unit.</summary>
    UnitDef KeyDefault(string key, Quantity q)
    {
        if (_systemName == DefaultName)
        {
            int colon = key.IndexOf(':');
            var k = colon >= 0 ? key[..colon] : key;
            return GrtDefaults.TryGetValue(k, out var s) && UnitCatalog.Find(s) is { } d && d.Quantity == q ? d : _system[q];
        }
        return KeyDefaults.TryGetValue(key, out var u) && u.Quantity == q ? u : _system[q];
    }

    const string DefaultName = "default";

    /// <summary>The unit chosen for <paramref name="key"/> itself, or null when none is (or not a <paramref name="q"/> one).</summary>
    public UnitDef? Chosen(string key, Quantity q) =>
        _keys.TryGetValue(key, out var s) && UnitCatalog.Find(s) is { } u && u.Quantity == q ? u : null;

    public UnitSet With(string key, UnitDef unit) =>
        new(_systemName, _system, new Dictionary<string, string>(_keys, StringComparer.OrdinalIgnoreCase) { [key] = unit.Symbol });

    /// <summary>The ruler: <paramref name="key"/>'s next unit of <paramref name="q"/>, in UnitCatalog order. Linked keys
    /// take the same unit (<see cref="Linked"/>).</summary>
    public UnitSet Cycle(string key, Quantity q)
    {
        var next = UnitCatalog.Next(this[key, q]);
        var set = With(key, next);
        return Linked.TryGetValue(key, out var other) ? set.With(other, next) : set;
    }

    /// <summary>The cartridge's Max. allowed pressure and the results' pressure show in one unit, so a ruler on either
    /// changes both (Gordon's keeps them apart).</summary>
    static readonly IReadOnlyDictionary<string, string> Linked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["pMaxZul"] = "pressure", ["pressure"] = "pMaxZul",
    };

    /// <summary>GRT's unit keys for the result values and the results diagram, the ones its Change Units ▸ menu
    /// cycles. Length is the barrel length field's key.</summary>
    static readonly IReadOnlyDictionary<Quantity, string> ResultKeys = new Dictionary<Quantity, string>
    {
        [Quantity.Pressure] = "pressure", [Quantity.Velocity] = "velocity", [Quantity.Energy] = "energy",
        [Quantity.Length] = "xe", [Quantity.Impulse] = "impulse", [Quantity.Force] = "force",
    };

    /// <summary>The unit results show <paramref name="q"/> in: its result key's, else the system unit.</summary>
    public UnitDef Result(Quantity q) => ResultKeys.TryGetValue(q, out var key) ? this[key, q] : _system[q];

    /// <summary>Change Units ▸: the next unit for <paramref name="q"/>'s result key.</summary>
    public UnitSet CycleResult(Quantity q) => ResultKeys.TryGetValue(q, out var key) ? Cycle(key, q) : this;

    /// <summary>True when every key shows <paramref name="system"/>'s unit or its own default (the View menu's tick).
    /// Two "mixed" sets (<see cref="PerQuantity"/>) are the same system only when every quantity has the same unit.</summary>
    public bool Is(UnitSet system) =>
        _systemName == system._systemName
        && (ReferenceEquals(_system, system._system) || _system.All(p => system._system.TryGetValue(p.Key, out var u) && u == p.Value))
        && _keys.All(k => UnitCatalog.Find(k.Value) is not { } u || u == KeyDefault(k.Key, u.Quantity));

    public string ToCfg() => string.Join(";",
        new[] { "system=" + _systemName }.Concat(_keys.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}={k.Value}")));

    /// <summary>GRT's "key=symbol;…" with an optional "system=metric|imperial" part (metric otherwise). Parts
    /// without '=' or a key are skipped.</summary>
    public static UnitSet Parse(string? cfg)
    {
        var system = Metric;
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (cfg ?? "").Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            var (key, value) = (part[..eq].Trim(), part[(eq + 1)..].Trim());
            if (key.Length == 0 || value.Length == 0) continue;
            if (key.Equals("system", StringComparison.OrdinalIgnoreCase))
                system = value.Equals("imperial", StringComparison.OrdinalIgnoreCase) ? Imperial
                    : value.Equals(DefaultName, StringComparison.OrdinalIgnoreCase) ? Default : Metric;
            else keys[key] = value;
        }
        return keys.Count == 0 ? system : new(system._systemName, system._system, keys);
    }

    static readonly IReadOnlyDictionary<string, string> NoKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    static readonly IReadOnlyDictionary<Quantity, UnitDef> MetricSystem = new Dictionary<Quantity, UnitDef>
    {
        [Quantity.Length] = UnitCatalog.Millimetre, [Quantity.Pressure] = UnitCatalog.Bar,
        [Quantity.Mass] = UnitCatalog.Gram, [Quantity.Velocity] = UnitCatalog.MetrePerSecond,
        [Quantity.Energy] = UnitCatalog.Joule, [Quantity.Volume] = UnitCatalog.CubicCentimetre,
        [Quantity.GunMass] = UnitCatalog.Kilogram, [Quantity.Temperature] = UnitCatalog.Celsius,
        [Quantity.Area] = UnitCatalog.SquareMillimetre, [Quantity.Density] = UnitCatalog.KilogramPerCubicMetre,
        [Quantity.Impulse] = UnitCatalog.NewtonSecond, [Quantity.Force] = UnitCatalog.Newton,
    };

    public static UnitSet Metric { get; } = new("metric", MetricSystem, NoKeys);

    /// <summary>GRT's "default" set: each key its own default (GrtDefaults); a key GRT has none for shows the
    /// stored, metric unit.</summary>
    public static UnitSet Default { get; } = new(DefaultName, MetricSystem, NoKeys);

    const string MixedName = "mixed";

    /// <summary>A system with each quantity's unit chosen on its own (Gordon's Reloading Tool lets every unit be
    /// picked separately): <paramref name="imperial"/> says, for each quantity, whether it shows <see cref="Imperial"/>'s
    /// unit or <see cref="Metric"/>'s. When every quantity agrees the result is that set itself; otherwise its system is
    /// "mixed", with no keys (add them with <see cref="With"/>). GMP itself does not use it. A mixed set's
    /// <see cref="ToCfg"/> says "system=mixed", which <see cref="Parse"/> reads as metric: the cfg has no per-quantity
    /// system.</summary>
    public static UnitSet PerQuantity(Func<Quantity, bool> imperial)
    {
        var system = new Dictionary<Quantity, UnitDef>();
        bool allImperial = true, allMetric = true;
        foreach (var q in Enum.GetValues<Quantity>())
        {
            bool imp = imperial(q);
            system[q] = (imp ? Imperial : Metric)._system[q];
            allImperial &= imp;
            allMetric &= !imp;
        }
        return allImperial ? Imperial : allMetric ? Metric : new(MixedName, system, NoKeys);
    }

    public static UnitSet Imperial { get; } = new("imperial", new Dictionary<Quantity, UnitDef>
    {
        [Quantity.Length] = UnitCatalog.Inch, [Quantity.Pressure] = UnitCatalog.Psi,
        [Quantity.Mass] = UnitCatalog.Grain, [Quantity.Velocity] = UnitCatalog.FootPerSecond,
        [Quantity.Energy] = UnitCatalog.FootPound, [Quantity.Volume] = UnitCatalog.GrainH2O,
        [Quantity.GunMass] = UnitCatalog.Pound, [Quantity.Temperature] = UnitCatalog.Fahrenheit,
        [Quantity.Area] = UnitCatalog.SquareInch, [Quantity.Density] = UnitCatalog.PoundPerCubicFoot,
        [Quantity.Impulse] = UnitCatalog.PoundForceSecond, [Quantity.Force] = UnitCatalog.PoundForce,
    }, NoKeys);
}
