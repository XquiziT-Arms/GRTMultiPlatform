// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

// Field names follow GRT's own so the port can be read against.
#pragma warning disable IDE1006

/// <summary>The unit factors GMP shares, so each is written once.</summary>
public static class Units
{
    public const double Grain = 0.00006479891; // kg
    public const double Foot = 0.3048;         // m
    public const double Yard = 0.9144;         // m
    /// <summary>One psi in Pa as GRT and BNP1 write it, 6894.757293168 (Psi / 1e5 is not <see cref="BarPerPsi"/>).</summary>
    public const double Psi = 6894.757293168;
    /// <summary>One psi in bar, 0.06894757293168361.</summary>
    public const double BarPerPsi = 0.06894757293168361;
}

/// <summary>Which interior-ballistics model runs a load: GRT's solver or the optional BNP1 mode.</summary>
public enum InteriorModel { Grt, Bnp1 }

/// <summary>Tuning settings read by compute_BaseValues (defaults from the exe).</summary>
public sealed record Settings
{
    /// <summary>Interior model; GRT unless BNP1 mode is on.</summary>
    public InteriorModel Model { get; init; } = InteriorModel.Grt;
    /// <summary>BNP1 mode: finds the load's powder in the BNP1 store. Null return, a throw or no resolver = invalid propellant.</summary>
    public Func<System.Xml.Linq.XDocument, Bnp1Powder?>? Bnp1Powder { get; init; }
    /// <summary>BNP1 mode: also run GRT's model on the main result, for the chart and the results table. Ignored in GRT mode.</summary>
    public bool CompareGrt { get; init; }
    public double AlphaBa1 { get; init; } = 0.9;
    public double AlphaBaFir { get; init; } = 0.8;
    public double FrictionInternalGawirk { get; init; } = 1.511101935815519;
    public double PrimerEnergyFactor { get; init; } = 75.09815610370678;
    public bool ETwistEnabled { get; init; } = true;
    public bool EAirDragEnabled { get; init; } = true;
    public double FaktorFba { get; init; } = 0.000329635;
    public bool MAirEnabled { get; init; }
    public bool MPsEnabled { get; init; }
    public bool HalfNodes { get; init; }
    /// <summary>BNP1 mode: how much of P-Max's heat loss to the barrel the model takes, 0 to 1 (1 = P-Max's model, the
    /// default; 0 = no heat loss). Passed to <see cref="Bnp1Options.HeatLoss"/>; ignored in GRT mode.</summary>
    public double Bnp1HeatLoss { get => _bnp1HeatLoss; init => _bnp1HeatLoss = Bnp1Options.Fraction(value, nameof(Bnp1HeatLoss)); }
    readonly double _bnp1HeatLoss = 1;
    /// <summary>BNP1 mode: the burnt gas takes up P-Max's Noble-Abel covolume, 0.92 cm³/g (true, the default). False is
    /// the ideal-gas baseline η = 1/ρ: the burnt powder keeps its grains' own volume, the same free-volume law as GRT's
    /// model. Passed to <see cref="Bnp1Options.Covolume"/>; ignored in GRT mode.</summary>
    public bool Bnp1Covolume { get; init; } = true;
}

/// <summary>InnerBallistikWork: inputs (SI) plus the solver's working state.</summary>
public sealed class Work
{
    public string CaliberName = "", BulletName = "";
    public double oal, caselen, caselenL2, casevol, Dz, Aeff, pMaxZul, sebert, ps;
    public bool isShotShell;
    public double xe, twistlen, mgun, gjump;
    public double mp, gdepth, gLen, gtailh, gtaildiaA, gtaildiaB, Dbul, gfriction;
    public int gtailtype;
    public double po = 98066.5;

    // working state
    public int state;
    public double mc, tcc, tch, xeEff, Vb, gAwirk, Lv, Vr, mcDelta, mStern, xiE, twistrate, twistangle;
    public double gjumpratio, Ba, Ba0, z, xiPmax, BaCnt, BaPhi, pFIR, pMid, pLoss, xpos, xposz1, xposv;
    public double xpunkt, xpunktold, xiold, pLast, vaLast, Eair, Erot, EfrictionI, EfrictionU, Efriction;
    public double BaFIR, Ba1FIR, pMaxStart, thetaB, thetaPm, Vx, Vgas, tdelta, time;
    public double pLossArea, pLossDelta, pLossDeltaA, pLossDeltaP, pLossMc;
    /// <summary>GMP's pressure exponent only: Gordon's (pn-free) Ba chain run beside W.Ba, and the z it gives at the
    /// last step, so pn weights each step's burn instead of rescaling the burn so far.</summary>
    public double BaG, Ba1FIRG, BaPhiG, BaFIRG, zGLast;
    /// <summary>The load's &lt;leakagegroup&gt; (W.pleakage); null when it has none.</summary>
    public List<Leak>? Leakage;
}

/// <summary>InnerBallistikPropellant.</summary>
public sealed class Propellant
{
    // z1 0.45: GRT's default when a load has none (its own empty loads save 0.45)
    public double Ba, Qex, k, eta = 1, a0, a1, z1 = 0.45, z2, zb, pc, pcd, pt, tcc, tch, mc, laddermc, Lr = 0.2;
    public int laddercnt;
    /// <summary>GMP's own: the burn rate goes as pressure^pn. 1 (or 0, not set) is Gordon's Reloading Tool:
    /// rate in straight proportion to pressure.</summary>
    public double pn = 1;

    public double PhiProg(double z) => a0 == 0 ? 1 : Math.Pow(1 + a0 * z, 0.3571);

    public double PhiDeg(double z)
    {
        if (a0 == 0 && z1 == 1) return 1; // unreachable from AutoCompute_zb (z1 clamped to 0.99), kept as GRT
        double a = a0 == 0 ? 1 : Math.Abs(a0);
        double e = a1 >= 0.1 && a1 <= 0.9 ? a1 : 0.3051;
        return zb * Math.Pow((1 - z) * a, e);
    }

    public double Compute_z2() => Geometry.Z2Helper(z1, 0, 0);

    /// <summary>The largest zb AutoCompute_zb steps to (PropellantChart.MaxZb). No DB powder needs more than 8;
    /// an a0 near 0 (not 0) would otherwise need up to ~10^13 steps.</summary>
    public const double MaxZb = 100;

    public void AutoCompute_zb()
    {
        zb = 0;   // GRT starts the search from 0 each time, so a reused propellant never keeps an older, larger zb
        z1 = Math.Min(0.99, z1);
        if (z1 > 0)
        {
            double prog = PhiProg(z1);
            if (prog > 0 && PhiDeg(z1) < prog)
            {
                // zb the loop would stop at, in closed form; out of reach = unusable powder (zb 0 -> invalidPropellant)
                double a = a0 == 0 ? 1 : Math.Abs(a0), e = a1 >= 0.1 && a1 <= 0.9 ? a1 : 0.3051;
                if (!(prog / Math.Pow((1 - z1) * a, e) <= MaxZb)) { zb = 0; return; }
                while (PhiDeg(z1) < prog) zb += 0.0001;
            }
        }
    }

    public void AutoCompute_z2()
    {
        if (!(z1 < z2 && z2 <= 0.99))
            z2 = Math.Round(Compute_z2(), 4, MidpointRounding.AwayFromZero);
    }
}

public sealed class ResultPoint
{
    public double pressure, velocity, x, z, energy, time, xp, Vx, Vgas, Eprop, Etran, Eeff, xi, thetasigma, Veff, Efriction, Erot, Eair;
    /// <summary>BNP1 mode: heat lost to the barrel up to this point, J (0 in GRT mode).</summary>
    public double Eheat;
}

/// <summary>BNP1 solver switches (tests turn parts off; the app sets HeatLoss and Covolume, from <see cref="Settings.Bnp1HeatLoss"/>
/// and <see cref="Settings.Bnp1Covolume"/>).
/// Covolume off means η = 1/ρ. HeatLoss scales P-Max's heat loss to the barrel: 1 = P-Max's model (the default), 0 = none;
/// it must be from 0 to 1. TimeLimit and Step in s, each finite and greater than 0 (a 0, negative or non-finite one would
/// never end the time loop). Step 1e-7 (was 2e-8 until 1.1.21): about 5× faster, and over
/// the 104 validation loads muzzle velocity moved at most 0.0022 % and peak pressure 0.009 %, no load changed validity.
/// PressureExponent is n in the burn-rate law Ba·f(z)·Pb·(Pb/Pref)^(n−1), Pref = <see cref="Bnp1Model.ReferencePressure"/>
/// (<see cref="Bnp1Model.DefaultPressureExponent"/>, 0.9, BNP1; 1 = P-Max's linear
/// law); it must be from 0.5 to 1.5. BritishRatio uses Φ = 1/(1 + C·z/2W) (the default); off, the full
/// ratio with the v·Λ term, as P-Max. <see cref="PMax"/> is P-Max's form (n = 1, full ratio) for the reference tests.</summary>
public sealed record Bnp1Options(double HeatLoss = 1, bool Covolume = true, bool Friction = true, bool ShotStart = true, double TimeLimit = 0.02, double Step = 1e-7,
    double PressureExponent = Bnp1Model.DefaultPressureExponent, bool BritishRatio = true)
{
    /// <summary>P-Max's burn law and pressure ratio: n = 1 and the full ratio; everything else at the defaults.</summary>
    public static Bnp1Options PMax { get; } = new(PressureExponent: 1, BritishRatio: false);

    readonly double _heatLoss = Fraction(HeatLoss, nameof(HeatLoss));
    readonly double _exponent = Exponent(PressureExponent, nameof(PressureExponent));
    readonly double _timeLimit = PositiveFinite(TimeLimit, nameof(TimeLimit));
    readonly double _step = PositiveFinite(Step, nameof(Step));

    public double HeatLoss { get => _heatLoss; init => _heatLoss = Fraction(value, nameof(HeatLoss)); }
    public double TimeLimit { get => _timeLimit; init => _timeLimit = PositiveFinite(value, nameof(TimeLimit)); }
    public double Step { get => _step; init => _step = PositiveFinite(value, nameof(Step)); }
    public double PressureExponent { get => _exponent; init => _exponent = Exponent(value, nameof(PressureExponent)); }

    /// <summary>Multiplies Kolbe's bore friction force (1 = the book, the default; checks only).
    /// Finite and 0 or more.</summary>
    public double FrictionScale { get => _frictionScale; init => _frictionScale = value >= 0 && double.IsFinite(value) ? value
        : throw new ArgumentOutOfRangeException(nameof(FrictionScale), value, $"FrictionScale must be finite and >= 0, was {value}"); }
    readonly double _frictionScale = 1;

    /// <summary>Multiplies the shot-start pressure (1 = P-Max's flat 3500 psi, the default; checks only). Finite and
    /// greater than 0; ShotStart = false turns it off.</summary>
    public double ShotStartScale { get => _shotStartScale; init => _shotStartScale = PositiveFinite(value, nameof(ShotStartScale)); }
    readonly double _shotStartScale = 1;

    /// <summary>Erosive burning (checks only; 0 = off, the default): the burn rate is multiplied by
    /// 1 + ErosiveK·max(0, v − ErosiveV0), v the bullet's current speed in m/s, so ErosiveK is per m/s. A generic
    /// velocity-only stand-in, not the book's erosive function. Finite and 0 or more.</summary>
    public double ErosiveK { get => _erosiveK; init => _erosiveK = NonNegativeFinite(value, nameof(ErosiveK)); }
    readonly double _erosiveK;

    /// <summary>The bullet speed, m/s, above which <see cref="ErosiveK"/> acts (0 = the linear form 1 + k·v). Finite and 0 or more.</summary>
    public double ErosiveV0 { get => _erosiveV0; init => _erosiveV0 = NonNegativeFinite(value, nameof(ErosiveV0)); }
    readonly double _erosiveV0;

    /// <summary>Additive erosive burning (checks only; 0 = off, the default): Vieille's
    /// regression rate gains a term, r = β·pⁿ + ErosiveAddK·v, v the bullet's current speed (the book's form, BNP1: 1.35e-4 with r and v both in in/s, so the constant has no
    /// unit). With the grains' equivalent web <see cref="ErosiveWeb"/> D = 2·V0/A0 (original volume over original surface; f(Z) read as A(Z)/A0) the burn rate becomes dZ/dt =
    /// f(Z)·(Ba·p·PF(p) + (2/D)·ErosiveAddK·v). Needs ErosiveWeb &gt; 0 when on. Independent of <see cref="ErosiveK"/>. Finite and 0 or more.</summary>
    public double ErosiveAddK { get => _erosiveAddK; init => _erosiveAddK = NonNegativeFinite(value, nameof(ErosiveAddK)); }
    readonly double _erosiveAddK;

    /// <summary>The grains' equivalent web D = 2·V0/A0, m, for <see cref="ErosiveAddK"/>: the web of a tube or sheet (ends
    /// ignored), d/3 for a sphere (GMP's database stores none; checks pass an assumed value). 0 (the default) only while ErosiveAddK is 0. Finite and 0 or more.</summary>
    public double ErosiveWeb { get => _erosiveWeb; init => _erosiveWeb = NonNegativeFinite(value, nameof(ErosiveWeb)); }
    readonly double _erosiveWeb;

    static double Exponent(double value, string name) => value is >= 0.5 and <= 1.5 ? value
        : throw new ArgumentOutOfRangeException(name, value, $"{name} must be from 0.5 to 1.5, was {value}");

    /// <summary>A heat-loss factor: a number from 0 to 1 (NaN and anything outside throw).</summary>
    public static double Fraction(double value, string name) => value is >= 0 and <= 1 ? value
        : throw new ArgumentOutOfRangeException(name, value, $"{name} must be from 0 to 1, was {value}");

    static double NonNegativeFinite(double value, string name) => value >= 0 && double.IsFinite(value) ? value
        : throw new ArgumentOutOfRangeException(name, value, $"{name} must be finite and >= 0, was {value}");

    static double PositiveFinite(double value, string name) => value > 0 && double.IsFinite(value) ? value
        : throw new ArgumentOutOfRangeException(name, value, $"{name} must be finite and > 0, was {value}");
}

/// <summary>InnerBallistikResult: points plus the summary values GRT reports over IPC.</summary>
public sealed class Result
{
    public readonly List<ResultPoint> Points = new();
    public double MaxPressure, MuzzleVelocity, MuzzlePressure, MuzzleEnergy, MuzzleTime, MaxVelocity, Vmax, Emax, tdelta;
    public int PointIdxPmax = -1, PointIdxVmax = -1, PointIdxZ1 = -1, PointIdxZ2 = -1, PointIdxBurnedEnergy95 = -1, PointIdxBurnout = -1;
    public int BurnoutPressure;
    public double xpOffset, z, Ekin, Eprop, Efficiency, gjumpTime, pLossMc, pLossMcDelta;
    public double MuzzleEfriction, Eair, Erot, EfrictionI, EfrictionU, Efriction;
    public double IPSCFaktor, MIPFaktor, MuzzleRPM, Pmax10Pressure, Pmax10Time, OptimalBarrelTime;
    /// <summary>BulletLeadTime10Pmax: ms from 10 % of Pmax to the muzzle. OutflowVelocity: m/s of the gas leaving the muzzle.</summary>
    public double BulletLeadTime10Pmax, OutflowVelocity;
    public string OptimalBarrelTimeNode = "";
    public double RecoilImpulse, RecoilImpulseProjectile, RecoilImpulsePropellant, RecoilEnergy, RecoilVelocity, RecoilAcceleration, RecoilForce;
    public bool BurnoutInBarrel, ThruPressureMax, invalidData, invalidPressure, invalidPropellant;
    /// <summary>BNP1 only: the run hit its time limit (the bullet never left the barrel). invalidPressure is set too, so
    /// it gives no numbers; the seed counts it as "too slow". Never set by GRT's solver.</summary>
    public bool Bnp1TimedOut;
    /// <summary>BNP1 only: the Ba BNP1 ran with (book, seeded or calibrated) is faster than vivacity 125 (Interior.Run).
    /// A warning; the result stands. Never set by GRT's solver.</summary>
    public bool Bnp1FastPowder;
    /// <summary>Which model made this result: "" for GRT, "BNP1 model" (", Ba seeded from GRT" when the powder was seeded) for BNP1 mode. Set by Interior.Run.</summary>
    public string ModelLabel = "";
    public bool PropellantChargeTooHigh, PropellantChargeTooSmall, pLossFullBeforeMuzzle;
    /// <summary>GRT's inspector warning "Guided seating depth of the bullet too small!" (gdepthc &lt; Dbul/3).</summary>
    public bool GuidedSeatingDepthTooSmall;
    /// <summary>GRT's other notes for the user on a valid result: friction energy below zero (GRT's error note), a shot
    /// shell (experimental), a compressed charge (load ratio over 1.03), a fill that can't be done (1.15 or more) and
    /// under 85 % of the powder burnt (not for shot shells). They don't change the numbers.</summary>
    public bool FrictionTooLow, ShotShell, CompressedCharge, ImpossibleFill, PoorBurn;
    /// <summary>GRT's "Load ratio": propellant bulk volume over the seated case volume (W.Lv); 1 = full.</summary>
    public double LoadRatio;
    /// <summary>Copies of the leaks without an error, Index = place in the group; fn_pLoss sets their XsTime/XeTime (ms).</summary>
    public readonly List<Leak> Leakage = new();

    // AddPoint time integration state
    double mxn4, mxn4_last, mxn5, mxn5_last, mxn6, xn11;
    int mxn5_cnt;

    public void AddPoint(ResultPoint pt)
    {
        Vmax = Math.Max(Vmax, pt.velocity);
        Emax = Math.Max(Emax, pt.energy);
        Points.Add(pt);
        int L = Points.Count - 2;
        if (L < 0 || Points[L].x == 0) return;
        mxn4 = 1.0 / Points[L].velocity;
        mxn5 = Math.Abs(mxn4 - mxn4_last);
        if (++mxn5_cnt == 2)
        {
            mxn5_cnt = 0;
            mxn6 = Math.Abs(mxn5 - mxn5_last);
            double xn8 = mxn4 * 1000 + Math.Abs(mxn6 - mxn5) * 1000 * (1.0 / 6);
            xn11 += xn8 * Math.Abs(Points[L + 1].x - Points[L - 1].x);
            tdelta = xn11 - MuzzleTime;
        }
        mxn5_last = mxn5;
        mxn4_last = mxn4;
        MuzzleTime = xn11;
        Points[L + 1].time = xn11;
        if (L > 1) Points[L].time = (Points[L].time + xn11) / 2;
    }
}

/// <summary>InnerBallistikLeakage: one opening in the barrel. Lengths in m, area in m²,
/// times in ms (the port's time unit).</summary>
public sealed class Leak
{
    public const int Gap = 0, HoleRound = 1, HoleSquare = 2, Slot = 3;

    public int Type;
    public string Name = "", Descr = "";
    public double Position, Width, Height;
    public double Area, XsPos, XePos, XsTime, XeTime;
    public int Index = -1;
    /// <summary>Error keys from the last Setup, in GRT's order: "Dz", "position", "width", "height".</summary>
    public readonly List<string> Errors = new();
    public bool HasError => Errors.Count > 0;

    /// <summary>GRT's copy constructor: everything but XsTime, XeTime and Index.</summary>
    public Leak Copy()
    {
        var c = new Leak { Type = Type, Name = Name, Descr = Descr, Position = Position, Width = Width, Height = Height,
            Area = Area, XsPos = XsPos, XePos = XePos };
        c.Errors.AddRange(Errors);
        return c;
    }

    /// <summary>ComputeSetup then ComputeArea against the load's caliber and barrel.</summary>
    public void Setup(Work w)
    {
        double xeEff = Solver.XeEff(w);
        XsPos = XePos = XsTime = XeTime = 0;
        if (Position > 0 && Width > 0 && w.Aeff > 0 && w.Dz > 0)
        {
            XsPos = Position - (w.xe - xeEff);
            XePos = Math.Min(xeEff, XsPos + Width);
        }
        Errors.Clear();
        double r = w.Dz / 2;
        if (r <= 0) Errors.Add("Dz");
        if (Position < w.xe - xeEff || Position + Width > w.xe) Errors.Add("position");
        if (Width <= 0) Errors.Add("width");
        Area = 0;
        switch (Type)
        {
            case Gap:
                Area = Width * r * Math.PI * 2;
                break;
            case HoleRound:
                Area = Width > 0 && Height > 0 ? Math.PI * (Width / 2) * (Height / 2) : Math.PI * (Width / 2) * (Width / 2);
                break;
            case HoleSquare:
                if (Height <= 0) Errors.Add("height");
                Area = Width * Height;
                break;
            case Slot:
                if (Height <= 0 || Height > r) Errors.Add("height");
                if (Width > 0 && Height > 0 && Height <= r) Area = Width * r * 2 * Math.Acos(1 - Height / r);
                break;
        }
    }

    /// <summary>GRT's default leak name: "A".."Z", then "1", "2", …</summary>
    public static string NameDefault(int index) =>
        index < 26 ? ((char)('A' + index)).ToString() : (index - 25).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
