// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

/// <summary>Propellant base for the BNP1 model.</summary>
public enum Bnp1Base { Single, Double }

/// <summary>A powder in the BNP1 store. <paramref name="Ba"/> is in GRT's units, as <c>Propellant.Ba</c>.</summary>
public sealed record Bnp1Powder(Bnp1Base Base, double Ba, bool Seeded = false);

/// <summary>BNP1 interior-ballistics formulas and constants (SI units throughout).</summary>
public static class Bnp1Model
{
    /// <summary>Covolume, m³/kg.</summary>
    public const double Covolume = 9.2e-4;
    /// <summary>Propellant density, kg/m³.</summary>
    public const double Density = 1616;
    /// <summary>Gas molar mass, kg/mol.</summary>
    public const double MolarMass = 0.023;
    /// <summary>Default barrel wall temperature, K (0 °C, P-Max's constant). BNP1 mode passes the load's powder
    /// temperature instead (the book's eq 7.32 takes the initial wall temperature); black powder keeps this.</summary>
    public const double WallTemperature = 273;
    /// <summary>Gas constant, J/(mol·K).</summary>
    public const double R = 8.314462618;

    /// <summary>Ratio of specific heats by base.</summary>
    public static double K(Bnp1Base b) => b == Bnp1Base.Single ? 1.24 : 1.22;

    /// <summary>Propellant force (impetus) by base, J/kg.</summary>
    public static double Force(Bnp1Base b) => b == Bnp1Base.Single ? 909e3 : 984e3;

    /// <summary>Adiabatic flame temperature, K: F·M/R.</summary>
    public static double T0(Bnp1Base b) => Force(b) * MolarMass / R;

    /// <summary>Form function f(Z); 0 once all burnt (z &gt;= 1), z &lt; 0 is clamped to 0.</summary>
    public static double FormFunction(double z)
    {
        if (z >= 1) return 0;
        if (z < 0) z = 0;
        if (z < 0.6) return 1 + 0.294 * z - 0.131 * z * z - 0.278 * z * z * z;
        return -0.544 + 4.83 * z - 2.57 * z * z - 1.67 * z * z * z;
    }

    /// <summary>Φ = Ps/Pb = (1 − c·v·lambda/(2a)) / (1 + c·z/(2w)).
    /// c charge kg, w bullet mass kg, a bore area m², v bullet speed m/s, lambda burn rate factor Λ(Z), z fraction burnt.</summary>
    public static double PressureRatio(double c, double w, double a, double v, double lambda, double z)
        => (1 - c * v * lambda / (2 * a)) / (1 + c * z / (2 * w));

    /// <summary>The "British" pressure ratio Φ = Ps/Pb = 1 / (1 + c·z/(2w)): the full ratio without the v·Λ term in
    /// the numerator. BNP1 mode uses it by default (<see cref="Bnp1Options.BritishRatio"/>); black
    /// powder keeps <see cref="PressureRatio"/>. c charge kg, w bullet mass kg, z fraction burnt.</summary>
    public static double BritishPressureRatio(double c, double w, double z) => 1 / (1 + c * z / (2 * w));

    /// <summary>Reference pressure of the burn-rate law, Pa (2500 bar): the one place it is set. With a pressure exponent n
    /// the burn rate is Ba·f(z)·Pb·(Pb/ReferencePressure)^(n−1), so a Ba matches a load only with the reference it was
    /// fitted at: Ba·ReferencePressure^(1−n) is what the speeds depend on. GMP's book-less-3% powders take the book's
    /// vivacity as holding at this pressure, and its fitted powders are rescaled to it from the pressure they were
    /// fitted at (Grt.Core's Bnp1Book), so changing this line changes both.</summary>
    public const double ReferencePressure = 2500e5;

    /// <summary>BNP1 mode's pressure exponent n in the burn-rate law (0.9): <see cref="Bnp1Options.PressureExponent"/>'s
    /// default. 1 is P-Max's linear law.</summary>
    public const double DefaultPressureExponent = 0.9;

    /// <summary>A Ba fitted with the burn law's reference at <paramref name="fittedAt"/> Pa, for the same speeds with the
    /// reference at <see cref="ReferencePressure"/>: Ba × (fittedAt / ReferencePressure)^(1−n). Exact, since the burn
    /// rate depends on Ba·reference^(1−n) only (the 50 bar floor is absolute).</summary>
    public static double BaAtReference(double ba, double fittedAt, double n = DefaultPressureExponent)
        => fittedAt == ReferencePressure || n == 1 ? ba : ba * Math.Pow(fittedAt / ReferencePressure, 1 - n);

    /// <summary>Floor of the pressure in the exponent term, Pa (50 bar), so the burn rate stays finite and above 0
    /// while the chamber pressure is still near 0.</summary>
    public const double ExponentFloorPressure = 50e5;

    /// <summary>The factor (max(pb, 50 bar) / <see cref="ReferencePressure"/>)^(n − 1) on the burn rate Ba·f(z)·Pb;
    /// exactly 1 at n = 1.</summary>
    public static double PressureFactor(double pb, double n)
        => n == 1 ? 1 : Math.Pow(Math.Max(pb, ExponentFloorPressure) / ReferencePressure, n - 1);

    /// <summary>Heat loss to the barrel, J. SI inputs: t0 flame temperature K, x bullet travel m, d bore diameter m,
    /// c charge kg, wall barrel wall temperature K. P-Max uses the inch-pound version; SI gives
    /// ~51% of bullet KE on a .308.</summary>
    public static double HeatLoss(double t0, double x, double d, double c, double wall = WallTemperature)
        => 4500 * (t0 - 1.8 * wall) * x * Math.Pow(d, 1.5) / (1 + 342 * Math.Pow(d, 2.22) / Math.Pow(c, 0.86));

    /// <summary>Density of a copper jacketed lead-core bullet, kg/m³: P-Max's 0.376 lb/in³ (solid
    /// copper or bronze 0.302). GRT loads carry no bullet type, so every bullet is taken as jacketed lead.</summary>
    public const double JacketedLeadDensity = 0.376 * 27679.9047;

    /// <summary>Frictional shear stress for a thin copper jacket over lead, Pa (100 psi; solid copper 200, gilding
    /// metal 300). BNP1: "place-maker" values; barrel friction is the least understood parameter in IB.</summary>
    public const double JacketedLeadShear = 100 * Units.Psi;

    /// <summary>Kolbe's bore friction force, N (book): F = 2.5·s·V/D with V = m/ρ the bullet's
    /// volume. Unit-free, so the book's pound form holds in SI: m bullet mass kg, d bore diameter m.</summary>
    public static double FrictionForce(double m, double d)
        => 2.5 * JacketedLeadShear * (m / JacketedLeadDensity) / d;

    /// <summary>Shot-start pressure, Pa: P-Max's online program uses 3500 psi for every copper jacketed lead bullet
    /// (BNP1; 7000 solids, 1750 solids with a thin drive band, 1000 lead). The book's formula
    /// (4·e·N·L·(tan t + u)·[b/(a + b)]/D) is not what P-Max runs. Jacketed lead only, like the friction.</summary>
    public const double ShotStartPressure = 3500 * Units.Psi;

    /// <summary>Default base from GRT's Qex: below 4100 single, otherwise double.</summary>
    public static Bnp1Base DefaultBase(double grtQex) => grtQex >= 4100 ? Bnp1Base.Double : Bnp1Base.Single;
}
