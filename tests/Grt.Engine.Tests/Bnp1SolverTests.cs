// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

/// <summary>BNP1 mode: the lumped-parameter RK4 solver, run on a .30-06 validation load (168 gr .308" bullet,
/// IMR 4166; validation/loads has no .308 Win load).</summary>
public sealed class Bnp1SolverTests
{
    readonly ITestOutputHelper _out;
    public Bnp1SolverTests(ITestOutputHelper output) => _out = output;

    static string LoadPath => Path.Combine(Reference.RepoRoot, "validation", "loads", "000 30-06_168_hhpbt_imr4166_3.330_oal_2x2_1.grtload");

    static (Bnp1Solver S, Work W, Propellant P) Run(Bnp1Options? o = null, Bnp1Base b = Bnp1Base.Single, double chargeScale = 1)
    {
        var (w, p) = GrtLoad.Read(LoadPath);
        p.mc *= chargeScale;
        var s = new Bnp1Solver(w, p, new Bnp1Powder(b, p.Ba), o);
        s.ComputeMain();
        return (s, w, p);
    }

    [SampleFact]
    public void Runs_308_ReachesMuzzle()
    {
        var r = Run().S.R; // GRT mode on this load: Pmax 3970.2 bar, v0 859.9 m/s, t 1.214 ms
        _out.WriteLine($"BNP1 Pmax {r.MaxPressure:F1} bar, v0 {r.MuzzleVelocity:F1} m/s, t {r.MuzzleTime:F3} ms, z {r.z:F3}, points {r.Points.Count}");
        Assert.False(r.invalidPressure);
        Assert.False(r.invalidData);
        Assert.InRange(r.MuzzleVelocity, 400, 1200);
        Assert.True(r.MaxPressure > 0);
        Assert.True(r.PointIdxPmax >= 0);
        Assert.Equal(r.MaxPressure, r.Points[r.PointIdxPmax].pressure);
    }

    /// <summary>BNP1 mode: no charge is invalid data too (Setup refuses C ≤ 0).</summary>
    [SampleTheory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void NoCharge_IsInvalidData(double chargeScale)
    {
        var r = Run(chargeScale: chargeScale).S.R;
        Assert.True(r.invalidData);
        Assert.Equal(0, r.LoadRatio);
    }

    /// <summary>Heat loss and friction use the load's groove diameter (Dz) and a wall at the load's temperature
    /// (the book's eq 7.32), not Aeff's diameter and P-Max's fixed 0 °C (deviations A1, A5).</summary>
    [SampleFact]
    public void Setup_UsesGrooveDiameterAndLoadTemperature()
    {
        var (s, w, p) = Run();
        Assert.True(w.Dz > Math.Sqrt(4 * w.Aeff / Math.PI));
        Assert.Equal(w.Dz, s.D);
        Assert.Equal(p.pt + 273.15, s.Twall, 9);
        var heat = s.R.Points[^1];
        Assert.Equal(Bnp1Model.HeatLoss(s.T0, heat.x, w.Dz, p.mc, p.pt + 273.15), heat.Eheat, 9);

        var (w2, p2) = GrtLoad.Read(LoadPath);
        w2.Dz = 0;   // no groove diameter: Aeff's
        var s2 = new Bnp1Solver(w2, p2, new Bnp1Powder(Bnp1Base.Single, p2.Ba));
        s2.ComputeMain();
        Assert.Equal(Math.Sqrt(4 * w2.Aeff / Math.PI), s2.D, 12);
    }

    /// <summary>The summary values GRT's model shows (recoil, OBT, lead time, IPSC/MIP, RPM) are filled in BNP1 mode too.</summary>
    [SampleFact]
    public void Summary_IsFilledLikeGrtMode()
    {
        var (s, w, _) = Run();
        var r = s.R;
        Assert.False(r.invalidData);
        Assert.True(r.Pmax10Time > 0 && r.Pmax10Time < r.Points[r.PointIdxPmax].time);
        Assert.Equal(r.MuzzleTime - r.Pmax10Time, r.BulletLeadTime10Pmax, 9);
        Assert.False(string.IsNullOrEmpty(r.OptimalBarrelTimeNode));
        Assert.True(r.OutflowVelocity > r.MuzzleVelocity);
        Assert.True(r.RecoilImpulse > 0);
        Assert.Equal(w.mgun > 0, r.RecoilEnergy > 0);
        Assert.Equal(w.mp / Units.Grain * r.MuzzleVelocity / Units.Foot / 1000, r.IPSCFaktor, 9);
        Assert.True(r.MIPFaktor > 0);
        Assert.Equal(w.twistlen > 0, r.MuzzleRPM > 0);
        Assert.Equal(r.MaxVelocity, r.Points[r.PointIdxVmax].velocity);
    }

    /// <summary>A powder without a density (pcd 0) has no load ratio: the powder is flagged, as in GRT mode.</summary>
    [SampleFact]
    public void MissingPowderDensity_FlagsThePropellant()
    {
        var (w, p) = GrtLoad.Read(LoadPath);
        p.pcd = 0;
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, p.Ba));
        s.ComputeMain();
        Assert.True(s.R.invalidPropellant);
        Assert.True(s.R.invalidData);
        Assert.True(double.IsFinite(s.R.LoadRatio));
    }

    [SampleFact]
    public void Conservation_NoLosses()
    {
        var (s, _, _) = Run(new Bnp1Options(HeatLoss: 0, Friction: false));
        var b = s.Powder.Base;
        double F = Bnp1Model.Force(b), k = Bnp1Model.K(b), C = s.C, Wb = s.Mb, A = s.A;
        foreach (var pt in s.R.Points)
        {
            double v = pt.velocity, z = pt.z;
            // P-Max (BNP1): the energy balance gives the chamber pressure, the reported pressure
            double pChamber = pt.pressure * 1e5;
            double V = s.V0 + A * pt.x - C / Bnp1Model.Density * (1 - z) - Bnp1Model.Covolume * C * z;
            double released = F * C * z;
            // Résal: Pchamber·V = F·C·Z − (k−1)·(½Wv² + Cv²/6)
            double rhs = pChamber * V + (k - 1) * (0.5 * Wb * v * v + C * v * v / 6);
            Assert.True(Math.Abs(released - rhs) / released < 1e-3, $"t {pt.time} ms: {released} vs {rhs}");
        }
    }

    /// <summary>Exercises the RK4 path: with losses off, the work of the base pressure Ps = Φ·Pchamber on the bullet,
    /// ∫Ps·A·dx over the stored points (trapezoid), must equal the bullet's kinetic energy ½·W·v² at the muzzle.</summary>
    [SampleFact]
    public void WorkEnergy_NoLosses()
    {
        foreach (bool british in new[] { true, false })
        {
            var o = new Bnp1Options(HeatLoss: 0, Friction: false) with { BritishRatio = british, PressureExponent = british ? 0.9 : 1 };
            var (s, _, _) = Run(o);
            WorkEqualsKineticEnergy(s, british);
        }
    }

    void WorkEqualsKineticEnergy(Bnp1Solver s, bool british)
    {
        double C = s.C, Wb = s.Mb, A = s.A;
        double PBase(ResultPoint pt) => pt.pressure * 1e5 * (british ? Bnp1Model.BritishPressureRatio(C, Wb, pt.z)
            : Bnp1Model.PressureRatio(C, Wb, A, pt.velocity, s.BaSi * Bnp1Model.FormFunction(pt.z), pt.z));
        double work = 0;
        for (int i = 1; i < s.R.Points.Count; i++)
        {
            ResultPoint a = s.R.Points[i - 1], b = s.R.Points[i];
            work += 0.5 * (PBase(a) + PBase(b)) * A * (b.x - a.x);
        }
        double v = s.R.MuzzleVelocity, ke = 0.5 * Wb * v * v;
        _out.WriteLine($"british {british}: work {work:F1} J, KE {ke:F1} J, rel {(work - ke) / ke:E2}");
        Assert.True(Math.Abs(work - ke) / ke < 0.01, $"work {work} J vs KE {ke} J");
    }

    // Direction check. "Off" is the classical no-covolume baseline η = 1/ρ (AMCP 706-150 eq 2-17a): burnt gas
    // keeps the grains' own volume. On this load (load ratio 0.92) on/off measured peak 1.30, speed 1.06
    // (η = 0 as "off" gave 1.90). Corner's "slightly less than 10 %" is for cannon loading densities; what
    // BNP1's "+10–15 %" measures is asked reply 3. Tighten once answered.
    [SampleFact]
    public void Covolume_RaisesPeakPressure()
    {
        var on = Run(new Bnp1Options(Covolume: true)).S.R;
        var off = Run(new Bnp1Options(Covolume: false)).S.R;
        _out.WriteLine($"on {on.MaxPressure:F1} bar {on.MuzzleVelocity:F1} m/s, off {off.MaxPressure:F1} bar {off.MuzzleVelocity:F1} m/s, peak ratio {on.MaxPressure / off.MaxPressure:F3}");
        Assert.True(on.MaxPressure > off.MaxPressure);
        Assert.True(on.MuzzleVelocity > off.MuzzleVelocity);
    }

    [SampleFact]
    public void HeatLoss_LowersSpeed()
    {
        var on = Run(new Bnp1Options(HeatLoss: 1)).S.R;
        var off = Run(new Bnp1Options(HeatLoss: 0)).S.R;
        _out.WriteLine($"heat on {on.MuzzleVelocity:F1} m/s, off {off.MuzzleVelocity:F1} m/s, Eheat {on.Points[^1].Eheat:F0} J");
        Assert.True(on.MuzzleVelocity < off.MuzzleVelocity);
        Assert.True(on.Points[^1].Eheat > 0);
    }

    /// <summary>BNP1 options 2: the heat-loss factor scales P-Max's heat loss, so 1 is
    /// P-Max's model exactly (the default), 0 none, and 0.5 lands between them with half the heat at each point.</summary>
    [SampleFact]
    public void HeatLossFactor_ScalesTheHeatLoss()
    {
        var full = Run().S.R;
        var one = Run(new Bnp1Options(HeatLoss: 1)).S.R;
        var half = Run(new Bnp1Options(HeatLoss: 0.5)).S.R;
        var none = Run(new Bnp1Options(HeatLoss: 0)).S.R;
        Assert.Equal(BitConverter.DoubleToInt64Bits(full.MaxPressure), BitConverter.DoubleToInt64Bits(one.MaxPressure));
        Assert.Equal(BitConverter.DoubleToInt64Bits(full.MuzzleVelocity), BitConverter.DoubleToInt64Bits(one.MuzzleVelocity));
        Assert.InRange(half.MuzzleVelocity, full.MuzzleVelocity, none.MuzzleVelocity);
        Assert.InRange(half.MaxPressure, full.MaxPressure, none.MaxPressure);
        Assert.All(none.Points, pt => Assert.Equal(0, pt.Eheat));
        var (s, w, p) = Run(new Bnp1Options(HeatLoss: 0.5));
        var last = s.R.Points[^1];
        Assert.Equal(0.5 * Bnp1Model.HeatLoss(s.T0, last.x, w.Dz, p.mc, p.pt + 273.15), last.Eheat, 9);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void HeatLossFactor_MustBeFromZeroToOne(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options(HeatLoss: bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options() with { HeatLoss = bad });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Settings { Bnp1HeatLoss = bad });
    }

    /// <summary>Erosive check option: off (k = 0, the default) runs bit for bit as before; on, the
    /// burn rate rises with bullet speed, so the bullet is faster; a threshold above the muzzle speed changes nothing.</summary>
    [SampleFact]
    public void Erosive_OffIsExact_OnSpeedsTheBurn()
    {
        var def = Run().S.R;
        var zero = Run(new Bnp1Options { ErosiveK = 0, ErosiveV0 = 300 }).S.R;
        var on = Run(new Bnp1Options { ErosiveK = 1e-4 }).S.R;
        var above = Run(new Bnp1Options { ErosiveK = 1e-4, ErosiveV0 = def.MaxVelocity + 100 }).S.R;
        Assert.Equal(BitConverter.DoubleToInt64Bits(def.MaxPressure), BitConverter.DoubleToInt64Bits(zero.MaxPressure));
        Assert.Equal(BitConverter.DoubleToInt64Bits(def.MuzzleVelocity), BitConverter.DoubleToInt64Bits(zero.MuzzleVelocity));
        Assert.True(on.MuzzleVelocity > def.MuzzleVelocity);
        Assert.True(on.MaxPressure >= def.MaxPressure);
        Assert.Equal(BitConverter.DoubleToInt64Bits(def.MuzzleVelocity), BitConverter.DoubleToInt64Bits(above.MuzzleVelocity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options { ErosiveK = -1e-4 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options { ErosiveV0 = double.NaN });
    }

    /// <summary>Additive erosive check option: off (k = 0, the default, any web) runs bit
    /// for bit as before, also with the non-British pressure ratio; on, the burn is faster, more so with a thinner web; the
    /// gain diagnostic is the term's share of the Vieille rate; k without a web is refused.</summary>
    [SampleFact]
    public void ErosiveAdd_OffIsExact_OnSpeedsTheBurn()
    {
        var def = Run().S.R;
        var zero = Run(new Bnp1Options { ErosiveAddK = 0, ErosiveWeb = 5e-4 }).S.R;
        var defP = Run(new Bnp1Options(BritishRatio: false)).S.R;
        var zeroP = Run(new Bnp1Options(BritishRatio: false) { ErosiveWeb = 5e-4 }).S.R;
        var thick = Run(new Bnp1Options { ErosiveAddK = 1.35e-4, ErosiveWeb = 1e-3 });
        var thin = Run(new Bnp1Options { ErosiveAddK = 1.35e-4, ErosiveWeb = 3e-4 }).S.R;
        foreach (var (a, b) in new[] { (def, zero), (defP, zeroP) })
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.MaxPressure), BitConverter.DoubleToInt64Bits(b.MaxPressure));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.MuzzleVelocity), BitConverter.DoubleToInt64Bits(b.MuzzleVelocity));
        }
        Assert.True(thick.S.R.MuzzleVelocity > def.MuzzleVelocity);
        Assert.True(thin.MuzzleVelocity > thick.S.R.MuzzleVelocity);
        Assert.True(thin.MaxPressure > thick.S.R.MaxPressure);
        // share k·v/(β·pⁿ) with β·pⁿ = Ba·p·PF·D/2: twice as large at half the pressure (n = 0.9 bends it by 2^0.1)
        double g1 = thick.S.ErosiveAddGain(2000e5, 500), g2 = thick.S.ErosiveAddGain(1000e5, 500);
        Assert.True(g1 > 0);
        Assert.Equal(Math.Pow(2, 0.9), g2 / g1, 12);
        Assert.Equal(0, Run().S.ErosiveAddGain(2000e5, 500));
        Assert.Throws<ArgumentException>(() => Run(new Bnp1Options { ErosiveAddK = 1.35e-4 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options { ErosiveWeb = -1e-3 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options { ErosiveAddK = double.PositiveInfinity });
    }

    /// <summary>Bore friction is Kolbe's constant force, so its work at the muzzle is that force times the travel
    /// (GRT's gfriction is not used in BNP1 mode).</summary>
    [SampleFact]
    public void Friction_ConstantForce_LowersSpeed()
    {
        var (on, _, _) = Run(new Bnp1Options(Friction: true));
        var off = Run(new Bnp1Options(Friction: false)).S.R;
        double force = Bnp1Model.FrictionForce(on.Mb, on.D);
        double ef = on.R.Points[^1].Efriction, work = force * on.R.Points[^1].x;
        _out.WriteLine($"friction {force:F0} N, Ef {ef:F1} J vs F·x {work:F1} J, speed on {on.R.MuzzleVelocity:F1} off {off.MuzzleVelocity:F1} m/s");
        Assert.Equal(work, ef, work * 0.01);
        Assert.True(on.R.MuzzleVelocity < off.MuzzleVelocity);
        Assert.InRange(off.MuzzleVelocity / on.R.MuzzleVelocity - 1, 0.002, 0.04);
    }

    /// <summary>BNP1 mode takes Kolbe's shot start, not the load's gpressure.</summary>
    [SampleFact]
    public void ShotStart_IsKolbes_NotTheLoads()
    {
        var (w, p) = GrtLoad.Read(LoadPath);
        w.ps = 999;
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, p.Ba));
        s.ComputeMain();
        Assert.Equal(Bnp1Model.ShotStartPressure, s.Pstart, 6);
        Assert.False(s.R.invalidData || s.R.invalidPressure);
    }

    /// <summary>Friction holds a bullet back but never pushes it backwards when the shot-start pressure is 0.</summary>
    [SampleFact]
    public void Friction_NoShotStart_BulletNeverMovesBackwards()
    {
        var (w, p) = GrtLoad.Read(LoadPath);
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, p.Ba), new Bnp1Options(ShotStart: false));
        s.ComputeMain();
        Assert.False(s.R.invalidData || s.R.invalidPressure);
        for (int i = 1; i < s.R.Points.Count; i++) Assert.True(s.R.Points[i].x >= s.R.Points[i - 1].x);
        Assert.All(s.R.Points, q => Assert.True(q.Efriction >= 0));
    }

    [SampleFact]
    public void DoubleBase_FasterThanSingle_SameBa()
    {
        var single = Run(b: Bnp1Base.Single).S.R;
        var dbl = Run(b: Bnp1Base.Double).S.R;
        Assert.True(dbl.MuzzleVelocity > single.MuzzleVelocity);
    }

    [SampleFact]
    public void TinyCharge_StopsAtTimeLimit_Flagged()
    {
        var r = Run(chargeScale: 0.01).S.R;
        Assert.True(r.invalidPressure);
        Assert.Equal(0, r.MuzzleVelocity);
        Assert.True(r.Points.Count <= 2500);
    }

    /// <summary>Φ ≤ 0 (C·v·Λ/(2A) ≥ 1) must flag the run, not return a negative or infinite breech pressure.
    /// No real load reached it: Φ is self-limiting (a bullet at 2 % mass bottomed out at Φ 0.35), so an internal
    /// hook shifts Φ down to force it.</summary>
    [SampleFact]
    public void NonPhysicalPressureRatio_Flagged()
    {
        var (w, p) = GrtLoad.Read(LoadPath);
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, p.Ba)) { PhiHook = phi => phi - 0.95 };
        s.ComputeMain();
        var r = s.R;
        _out.WriteLine($"invalidData {r.invalidData}, points {r.Points.Count}, min p {r.Points.Min(q => q.pressure):F1} bar, v0 {r.MuzzleVelocity:F1} m/s");
        Assert.True(r.invalidData);
        Assert.Equal(0, r.MuzzleVelocity);
        Assert.Equal(0, r.MuzzleTime);
        Assert.All(r.Points, q => Assert.True(q.pressure > 0 && double.IsFinite(q.pressure)));
    }

    /// <summary>A bullet at 5 % of its mass: (k−1)(KE + Eh) outgrows F·C·Z and the mean pressure goes negative
    /// (−30 bar unflagged before the guard). The run must be flagged, with no negative pressure stored.</summary>
    [SampleFact]
    public void NegativeMeanPressure_Flagged()
    {
        var (w, p) = GrtLoad.Read(LoadPath);
        w.mp *= 0.05;
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, p.Ba));
        s.ComputeMain();
        var r = s.R;
        _out.WriteLine($"invalidData {r.invalidData}, points {r.Points.Count}, min p {r.Points.Min(q => q.pressure):F1} bar, v0 {r.MuzzleVelocity:F1} m/s");
        Assert.True(r.invalidData);
        Assert.Equal(0, r.MuzzleVelocity);
        Assert.All(r.Points, q => Assert.True(q.pressure > 0));
    }

    [SampleFact]
    public void Points_Bounded()
    {
        var (s, _, _) = Run();
        var r = s.R;
        Assert.True(r.Points.Count <= 2500, $"{r.Points.Count} points");
        Assert.Equal(s.XeEff, r.Points[^1].x, 9);
        for (int i = 1; i < r.Points.Count; i++) Assert.True(r.Points[i].time > r.Points[i - 1].time);
        Assert.True(r.PointIdxBurnout >= 0 && r.PointIdxBurnout < r.Points.Count);
    }

    /// <summary>A step or time limit that is 0, negative or not finite would never end the
    /// time loop, so the options refuse it, through the constructor and through <c>with</c>.</summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(-1e-8)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Options_RefuseAStepOrTimeLimitThatNeverEnds(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options(Step: bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options(TimeLimit: bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options() with { Step = bad });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bnp1Options() with { TimeLimit = bad });
    }

    [Fact]
    public void Options_KeepTheirDefaults()
    {
        var o = new Bnp1Options();
        Assert.Equal((1.0, 0.02, 2e-8), (o.HeatLoss, o.TimeLimit, o.Step));
        Assert.Equal(1.0, new Settings().Bnp1HeatLoss);
        Assert.Equal(1e-5, new Bnp1Options(TimeLimit: 1e-5).TimeLimit);
        Assert.Equal(new Bnp1Options(), new Bnp1Options());
    }
}
