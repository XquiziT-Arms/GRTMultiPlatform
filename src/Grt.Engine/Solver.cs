// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

#pragma warning disable IDE1006

/// <summary>
/// Port of GRT's InnerBallistikCore. Method names keep GRT's so each one
/// can be checked against the spec. One instance runs one load, on a freshly parsed Work/Propellant:
/// ComputeBaseValues does not reset every W field (tdelta, time, thetaB, Vx, pLoss*, ...), so never rerun one.
/// </summary>
public sealed class Solver
{
    readonly Work W;
    readonly Propellant P;
    readonly Settings S;
    public readonly Result R = new();

    public Solver(Work w, Propellant p, Settings? settings = null)
    {
        W = w;
        P = p;
        S = settings ?? new Settings();
    }

    public static Result Run(string grtloadPath, Settings? settings = null)
    {
        var (w, p) = GrtLoad.Read(grtloadPath);
        var s = new Solver(w, p, settings);
        s.ComputeMain();
        return s.R;
    }

    // ---- setup -------------------------------------------------------------

    /// <summary>GRT's standard temperature coefficients (BaPt), used for a powder's tcc or tch of 0.</summary>
    public const double DefaultTcc = -0.0214, DefaultTch = 0.0381;

    /// <summary>The coefficients a run uses: a 0 is the standard value. GRT uses the standard pair only when both are 0;
    /// GMP takes each on its own, so a powder with only a tested tcc keeps it and gets the
    /// standard tch.</summary>
    public static (double Tcc, double Tch) Coefficients(double tcc, double tch) =>
        (tcc == 0 ? DefaultTcc : tcc, tch == 0 ? DefaultTch : tch);

    public void ComputeBaseValues()
    {
        W.state = 0;
        W.mc = P.mc;
        (W.tcc, W.tch) = Coefficients(P.tcc, P.tch);
        W.xeEff = XeEff(W);
        R.Leakage.Clear();
        if (W.Leakage != null)
            for (int i = 0; i < W.Leakage.Count; i++)
            {
                var leak = W.Leakage[i];
                leak.Setup(W);
                if (leak.HasError) continue;
                var copy = leak.Copy();
                copy.Index = i;
                R.Leakage.Add(copy);
            }
        W.Vb = VbSeated();
        W.gAwirk = W.Dz * W.gLen * 0.6 * Math.PI;
        W.Lv = W.isShotShell ? 1.0 : W.mc / P.pcd / W.Vb; // GRT editUpdate_Lv
        R.LoadRatio = W.Lv;
        W.Vr = W.Aeff * W.xeEff;
        W.mcDelta = W.mc / W.Vb;
        W.mStern = fn_mStern(-1);
        W.xiE = W.xeEff * W.Aeff / fn_VbStern();
        W.twistrate = Geometry.TwistRate(W.Dz, W.twistlen / 1000);
        W.twistangle = Geometry.TwistAngle(W.Dz, W.twistlen / 1000);
        R.gjumpTime = 0;
        W.gjumpratio = 0;
        if (W.gjump > 0)
        {
            R.gjumpTime = 1000 * fn_jumpTime(W.Aeff * S.PrimerEnergyFactor / W.Vb, W.mp, W.gjump);
            if (R.gjumpTime > 0) W.gjumpratio = W.gjump / R.gjumpTime;
        }
        W.Ba = BaPt(P.Ba, P.pt, W.tcc, W.tch);
        W.Ba0 = W.Ba;
        W.z = W.xiPmax = W.BaCnt = W.BaPhi = W.pFIR = W.pMid = W.pLoss = 0;
        W.xpos = W.xposz1 = W.xposv = W.xpunkt = W.xpunktold = W.xiold = W.pLast = 0;
        W.Eair = W.Erot = W.EfrictionI = W.EfrictionU = W.Efriction = 0;
        R.xpOffset = 0;
        W.BaFIR = W.Ba1FIR = W.Ba0;
        W.BaFIRG = W.Ba1FIRG = W.Ba0;
        W.BaPhiG = W.zGLast = 0;
        P.AutoCompute_zb();
        P.AutoCompute_z2();
        W.pMaxStart = 0.6 * fn_pAbs();
    }

    /// <summary>The projectile path: bullet base at rest to the muzzle.</summary>
    public static double XeEff(Work w) => Math.Max(0, w.gdepth + w.xe - w.caselen);

    public static double BaPt(double Ba, double T, double tcc, double tch)
    {
        double dT = T - 21;
        return Ba + (dT > 0 ? tch * dT * Ba / 39 : dT < 0 ? tcc * dT * Ba / -41 : 0);
    }

    // Shot shells: GRT leaves the bullet tail out of the free volume (captures 099/100: zeroing
    // gTailType does not change GRT's result).
    double VbSeated() => Geometry.VbSeated(W.casevol, W.Dbul, W.gdepth, W.gtaildiaA, W.gtaildiaB, W.gtailh,
        W.isShotShell ? 0 : W.gtailtype);

    // ---- driver ------------------------------------------------------------

    public void ComputeMain()
    {
        ComputeBaseValues();
        // A charge of a powder without a density (pcd 0 or less: a hand-edited row or file) has no load ratio. GRT
        // shows an infinite one and "charge too high"; the powder is the reason, so that is the flag. An empty load
        // (mc 0) is left to the other checks, as in GRT.
        bool noDensity = !W.isShotShell && P.mc > 0 && !(P.pcd > 0);
        if (noDensity) W.Lv = R.LoadRatio = 0;
        // GMP: no charge (mc 0 or less, e.g. a ladder step below 0) is invalid data. GRT computes a negative charge and
        // shows numbers that look real; a valid charge is unchanged.
        bool noCharge = !(P.mc > 0);
        if (noCharge && W.Lv < 0) W.Lv = R.LoadRatio = 0;
        R.PropellantChargeTooHigh = W.Lv > 1.2;
        if (W.xeEff > 0 && W.xeEff < W.xe) R.xpOffset = W.xe - W.xeEff;
        double dx = Math.Max(0.001, W.xiE / 10 * 0.005);

        bool ok = P.zb > 0 && W.caselen > 0 && !R.PropellantChargeTooHigh && W.casevol > 0 && W.Aeff > 0
                  && W.xiE > 0 && W.xiE < 300 && fn_VbStern() > 0 && fn_mStern(-1) > 0 && W.mp > 0
                  && W.ps < W.pMaxStart && R.xpOffset > 0 && !noDensity && !noCharge;
        if (P.zb <= 0 || noDensity) R.invalidPropellant = true;

        double x = 0;
        if (ok)
        {
            // Phase A: burning
            int i = 0;
            double psum = 0;
            while (x <= W.xiE && W.z <= 1)
            {
                var pt = compute_BurnAphi(x);
                Add(pt, i);
                x += dx;
                psum += pt.pressure;
                if (R.PointIdxZ1 < 0 && pt.z >= P.z1) R.PointIdxZ1 = i;
                if (R.PointIdxZ2 < 0 && pt.z >= P.z2) R.PointIdxZ2 = i;
                if (R.PointIdxBurnedEnergy95 < 0 && W.z >= 0.95) R.PointIdxBurnedEnergy95 = i;
                i++;
            }
            R.PointIdxBurnout = i; // GRT reports the loop count, one past the last burning point
            W.pMid = i > 0 ? psum / i : 0;
            R.invalidPressure = R.MaxPressure > 0 && R.MaxPressure < 2 * W.ps;
            compute_BurnAphi_End(x);
            W.state = -1;

            // Phase B: after burnout
            while (x <= W.xiE)
            {
                Add(compute_BurnBphi(x), i++);
                x += dx;
            }
            R.PointIdxBurnout = Math.Min(R.PointIdxBurnout, R.Points.Count - 1);

            // GRT does this only for a load it computed (mc > 0 here); an empty one (mc 0) keeps z 0, not NaN
            R.pLossMc = P.mc - W.mc;
            R.pLossMcDelta = 1 - W.mc / P.mc;
            R.z = Math.Max(0, R.z - R.pLossMcDelta);
        }

        W.Ba = W.Ba0;
        R.PropellantChargeTooSmall = R.MaxPressure > 0 && (W.xiPmax <= 1.5 * W.ps || W.xiPmax < W.pMaxZul / 8);
        // GRT's inspector note; set before the invalid-data return (GRT's notes also cover sebert < 0)
        R.GuidedSeatingDepthTooSmall = Geometry.GuidedSeatingDepthTooSmall(
            Geometry.GuidedSeatingDepth(W.gdepth, W.gtailtype, W.gtailh), W.Dbul);
        // GRT: a charge too small or too high gives no result, and an invalid run reports no peak (PointIdxPmax -1)
        R.invalidData = R.PropellantChargeTooSmall || R.PropellantChargeTooHigh
                        || R.Points.Count == 0 || R.PointIdxBurnout < 0 || R.PointIdxPmax < 0
                        || R.invalidPropellant || W.sebert < 0;
        if (R.invalidData) { R.PointIdxPmax = -1; return; }

        var last = R.Points[^1];
        R.BurnoutInBarrel = R.PointIdxBurnout < R.Points.Count - 1 && !R.pLossFullBeforeMuzzle;
        R.MuzzleVelocity = last.velocity;
        R.MuzzlePressure = last.pressure;
        R.MuzzleEnergy = 0.5 * W.mp * last.velocity * last.velocity;
        R.Efficiency = R.MuzzleEnergy / (P.Qex * P.mc * 1000);
        R.MuzzleEfriction = W.Efriction + fn_EfrictionInternal(1);
        R.Eair = W.Eair;
        R.Erot = W.Erot;
        R.EfrictionI = W.EfrictionI;
        R.EfrictionU = W.EfrictionU;
        R.Efriction = W.Efriction;
        // Out-of-range input (hand-edited file, IPC) can give NaN or absurd curves: flag, don't show them
        if (!R.Points.All(pt => double.IsFinite(pt.velocity) && double.IsFinite(pt.pressure))
            || !double.IsFinite(R.MuzzleEnergy) || !double.IsFinite(R.MaxPressure)) { R.invalidData = true; return; }
        Summarize(R, W, P.k, W.mc, W.Vr + W.Vb, S.HalfNodes);
        if (R.invalidData) return;
        // GRT's notes for the user on a valid result (its InspectorNotes): numbers stay, the app words them
        R.FrictionTooLow = R.MuzzleEfriction < 0;   // GRT: Efriction < -EfrictionInternal(1)
        R.ShotShell = W.isShotShell;
        R.CompressedCharge = W.Lv > 1.03;
        R.ImpossibleFill = !(W.Lv < 1.15);
        R.PoorBurn = !W.isShotShell && R.z < 0.85;
    }

    /// <summary>The values both models derive from a finished run: IPSC/MIP factors, muzzle RPM, the 10 %-of-peak
    /// lead time, recoil and the nearest OBT node. <paramref name="k"/>, <paramref name="mc"/> and
    /// <paramref name="Vr"/> (bore plus case volume, m³) are the model's own. Sets invalidData on a non-finite result.</summary>
    internal static void Summarize(Result R, Work W, double k, double mc, double Vr, bool halfNodes)
    {
        double grains = W.mp / Units.Grain, fps = R.MuzzleVelocity / Units.Foot;
        R.IPSCFaktor = grains * fps / 1000;
        R.MIPFaktor = W.mp * 1000 * R.MuzzleVelocity / 10;
        R.MuzzleRPM = W.twistlen > 0 ? R.MuzzleVelocity / (W.twistlen / 1000) * 60 : 0;
        compute_LeadTimePmax10(R, W.ps);
        if (R.invalidData) return;
        compute_Recoil(R, W, k, mc, Vr);
        compute_OBT(R, W.xe, halfNodes);
        // A degenerate curve (a zero mid-curve velocity) or recoil on an emptied charge must not show NaN/Infinity
        if (!SummaryFinite(R)) R.invalidData = true;
    }

    static readonly System.Reflection.FieldInfo[] ResultDoubles =
        typeof(Result).GetFields().Where(f => f.FieldType == typeof(double)).ToArray();

    /// <summary>True when every double summary value of <paramref name="r"/> and every point's time is finite.</summary>
    internal static bool SummaryFinite(Result r) =>
        ResultDoubles.All(f => double.IsFinite((double)f.GetValue(r)!)) && r.Points.All(pt => double.IsFinite(pt.time));

    /// <summary>Append a point (Result.AddPoint) and do the driver's per-step bookkeeping.</summary>
    void Add(ResultPoint pt, int i)
    {
        R.AddPoint(pt);
        if (pt.pressure > R.MaxPressure) { R.MaxPressure = pt.pressure; R.PointIdxPmax = i; }
        if (pt.velocity > R.MaxVelocity) { R.MaxVelocity = pt.velocity; R.PointIdxVmax = i; }
        W.tdelta = R.tdelta;
        W.time = R.MuzzleTime;
        fn_VbAdjust_gjump(W.time);
    }

    // ---- phase A -----------------------------------------------------------

    ResultPoint compute_BurnAphi(double x)
    {
        double xi = Math.Min(x, W.xiE);
        double dxi = (x - W.xiold) / W.xiE;
        double dt = W.tdelta / 1000;
        double X = W.xeEff / W.xiE * xi;
        double theta = fn_theta(xi);
        W.Ba = fn_BaZ();
        double v = fn_XpunktTheta(theta);
        W.z = PnActive ? fn_ZPn(v) : fn_Z(v);
        double p = fn_pm(xi, theta);
        W.xiPmax = Math.Max(W.xiPmax, p);
        p += (1 - W.z) * W.ps;
        W.Vx = fn_Vx(X);
        double pL = fn_pLoss(dxi, dt, p, X);
        p = fn_pFIR(p - pL, 0.27);

        double mS = fn_mStern(-1);
        double Eprop = W.z * P.Qex * W.mc * 1000;
        double Etran = 0.5 * mS * v * v;
        var (Eair, EfrI, EfrU, Erot) = StepEnergies(dxi, v);
        double F = W.Aeff * p * 1e5 - W.Efriction - W.Eair - Erot;
        double a = F / mS;
        double v2 = Math.Sqrt(W.xposv * W.xposv + 2 * a * (X - W.xpos));
        double Vgas = Math.Max(0, (Eprop - Etran) * p / 1e5);

        W.thetaB = theta;
        W.xpos = W.xposz1 = X;
        W.xposv = W.xpunkt = v2;
        W.xpunktold = v;
        W.Vgas = Vgas;
        W.xiold = xi;
        W.pLast = p;
        W.vaLast = a;
        return new ResultPoint
        {
            x = X, xp = R.xpOffset + X, z = W.z, velocity = v2, pressure = p, energy = 0.5 * W.mp * v2 * v2,
            xi = xi, thetasigma = theta, Vx = W.Vx, Vgas = Vgas, Veff = fn_VbStern() + W.Vx - fn_coVol(W.z),
            Eprop = Eprop, Etran = Etran, Erot = Erot, Eair = Eair, Efriction = EfrU + EfrI, Eeff = Math.Truncate(F),
        };
    }

    /// <summary>Per-step loss energies, accumulated into W (shared by phases A and B). No time step: GRT passes one to
    /// fn_gDrag and fn_Etwist and neither reads it, so none of these scales with dt.</summary>
    (double Eair, double EfrI, double EfrU, double Erot) StepEnergies(double dxi, double v)
    {
        double Eair = W.pLossDelta * fn_gDrag(dxi, v, 1);
        double EfrI = W.pLossDelta * fn_EfrictionInternal(dxi);
        double EfrU = 0.5 * dxi * v * v * fn_mFriction();
        double Erot = fn_Etwist(dxi, v);
        W.Eair += Eair;
        W.Erot += Erot;
        W.EfrictionI += EfrI;
        W.EfrictionU += EfrU;
        W.Efriction += EfrU + EfrI;
        return (Eair, EfrI, EfrU, Erot);
    }

    void compute_BurnAphi_End(double x)
    {
        fn_theta(x); // result unused, kept as GRT's compute_BurnAphi_End
        R.z = W.z;
        W.thetaPm = (P.k - 1) / (2 * P.k);
        R.ThruPressureMax = W.thetaB >= W.thetaPm;
        if (!R.ThruPressureMax) W.thetaPm = W.thetaB;
        double vB = fn_XpunktTheta(W.thetaB);
        // REALbasic Round is half away from zero (as z2 in Model.cs)
        R.Ekin = Math.Round(0.5 * fn_mStern(-1) * vB * vB, MidpointRounding.AwayFromZero);
        R.Eprop = Math.Round(R.z * P.Qex * W.mc * 1000, MidpointRounding.AwayFromZero);
        if (R.PointIdxBurnout >= 0)
        {
            var pt = R.Points[Math.Min(R.PointIdxBurnout, R.Points.Count - 1)];
            R.BurnoutPressure = (int)Math.Round(pt.pressure, MidpointRounding.AwayFromZero);
            R.z = Math.Min(1, pt.z);
        }
    }

    // ---- phase B -----------------------------------------------------------

    ResultPoint compute_BurnBphi(double x)
    {
        double xi = Math.Min(x, W.xiE);
        double dxi = (x - W.xiold) / W.xiE;
        double dt = W.tdelta / 1000;
        double X = W.xeEff / W.xiE * xi;
        double sigma = fn_Sigma(xi);
        double v = fn_XpunktSigma(sigma);
        W.Vx = fn_Vx(X);

        double mS = fn_mStern(-1);
        double Eprop = P.Qex * W.mc * 1000;
        double Etran = 0.5 * mS * v * v;
        double Vg = (W.Vx + fn_VbStern()) / (P.k - 1);
        double p = (Eprop - Etran) / (Vg * 1e5);
        var (Eair, EfrI, EfrU, Erot) = StepEnergies(dxi, v);   // before fn_pLoss: last step's pLossDelta (unlike phase A)
        double pL = fn_pLoss(dxi, dt, p, X);
        p = fn_pFIR(p - pL, 0.18);
        double F = W.Aeff * p * 1e5 - W.Efriction - W.Eair - Erot;
        if (F < 0) Vg = 0;
        double a = F / mS;
        if (W.pLossDelta > 0) a = Blend(W.vaLast, a, 0.05);
        double v2 = Math.Sqrt(W.xposv * W.xposv + 2 * a * (X - W.xpos));

        W.xpos = X;
        W.xposv = W.xpunkt = v2;
        W.xpunktold = v;
        W.Vgas = Vg;
        W.xiold = xi;
        W.pLast = p;
        W.vaLast = a;
        return new ResultPoint
        {
            x = X, xp = R.xpOffset + X, z = 1, velocity = v2, pressure = p, energy = 0.5 * W.mp * v2 * v2,
            xi = xi, thetasigma = sigma, Vx = W.Vx, Vgas = Vg,
            Eprop = Eprop, Etran = Etran, Erot = Erot, Eair = Eair, Efriction = EfrU + EfrI, Eeff = Math.Truncate(F),
        };
    }

    static double Blend(double old, double now, double alpha) => alpha * now + (1 - alpha) * old;

    // ---- form function -----------------------------------------------------

    const double PnReferenceBar = 3000, PnFloorBar = 200;

    /// <summary>GMP's pressure exponent is in use; pn 1 (or none) is Gordon's Reloading Tool, untouched.</summary>
    bool PnActive => P.pn != 1 && P.pn > 0;

    double fn_BaZ()
    {
        double ba1 = W.z <= P.z1
            ? P.PhiProg(W.z) * W.Ba0
            : Math.Max(P.PhiDeg(P.z2), P.PhiDeg(W.z)) * W.Ba0;
        if (!PnActive) return BaChain(ba1, ref W.Ba1FIR, ref W.BaPhi, ref W.BaCnt, ref W.BaFIR);
        // GMP's pressure exponent: rate ∝ p^pn, as a factor (p / 3000 bar)^(pn − 1) on the form function's Ba (1 at
        // 3000 bar; the Ba a Fit finds still moves with pn). Below 200 bar the factor holds still so an exponent under 1
        // can't blow up at ignition. Gordon's chain runs beside it for fn_ZPn.
        double cnt = W.BaCnt;
        W.BaG = BaChain(ba1, ref W.Ba1FIRG, ref W.BaPhiG, ref cnt, ref W.BaFIRG);
        ba1 *= Math.Pow(Math.Max(W.pLast, PnFloorBar) / PnReferenceBar, P.pn - 1);
        return BaChain(ba1, ref W.Ba1FIR, ref W.BaPhi, ref W.BaCnt, ref W.BaFIR);
    }

    /// <summary>GRT's Ba smoothing: a first filter, the running mean of its output, then an optional second filter.</summary>
    double BaChain(double ba1, ref double ba1Fir, ref double baPhi, ref double baCnt, ref double baFir)
    {
        double a1 = S.AlphaBa1;
        ba1Fir = ba1Fir == 0 ? ba1 : ba1Fir * (1 - a1) + a1 * ba1;
        baPhi += ba1Fir;
        baCnt += 1;
        double ba = fn_FactorBaPs(ba1Fir) * baPhi / baCnt;
        double a2 = S.AlphaBaFir;
        if (a2 != 0)
        {
            baFir = baFir == 0 ? ba : baFir * (1 - a2) + a2 * ba;
            ba = baFir;
        }
        return ba;
    }

    /// <summary>Burnt fraction with the pressure exponent. Phase A's closed form z ∝ v·Ba uses the running mean of Ba,
    /// so a falling pn factor after peak pressure would un-burn powder. Instead each
    /// step adds Gordon's step of z (pn-free Ba) weighted by this step's Ba / Gordon's Ba: as pn → 1 it is Gordon's z,
    /// and z falls no more than in Gordon's own degressive phase.</summary>
    double fn_ZPn(double v)
    {
        double zG = v * fn_mStern(-1) * W.BaG / (W.Aeff * W.po);
        double z = W.z + W.Ba / W.BaG * (zG - W.zGLast);
        W.zGLast = zG;
        return z;
    }

    // ---- gas leakage, seating jump -----------------------------------------

    /// <summary>Gas lost through the load's openings; bar. Latches each opening's
    /// XsTime and updates XeTime while the bullet base is over it.</summary>
    double fn_pLoss(double dxi, double dt, double p, double X)
    {
        W.pLossArea = W.pLossDelta = W.pLossDeltaA = W.pLossDeltaP = 0;
        if (W.Leakage is not { Count: > 0 } || dt <= 0) return 0;
        foreach (var L in R.Leakage)
        {
            if (!(0 < L.XsPos && L.XsPos <= X && L.XsPos < L.XePos)) continue;
            double open = Math.Max(0, Math.Min(1, (X - L.XsPos) / L.Width)) * L.Area;
            if (open > 0)
            {
                if (L.XsTime == 0) L.XsTime = W.time;
                if (X <= L.XePos) L.XeTime = W.time;
                W.pLossArea += open;
            }
        }
        W.pLossArea = Math.Min(W.Aeff, W.pLossArea);
        if (W.pLossArea > 0)
        {
            double target = Math.Min(p, Math.Sqrt(W.pLossArea / W.Aeff) * p);
            W.pLoss = Math.Min(p, Blend(W.pLoss, target, 0.15));
            if (W.pLoss > 0)
            {
                W.pLossDelta = Math.Clamp(W.pLossArea / W.Aeff, 0, 1);
                W.pLossDeltaA = W.pLossArea / W.Aeff;
                W.pLossDeltaP = W.pLoss / p;
                W.pLossMc = dxi * W.pLossDeltaP * (1 - W.z) * W.sebert * W.mc;
                W.mc = Math.Max(0, W.mc - W.pLossMc);
            }
        }
        else W.pLoss = 0;
        return W.pLoss;
    }

    static double fn_jumpTime(double F, double m, double s) => Math.Sqrt(2) * Math.Sqrt(s) / Math.Sqrt(F / m);

    /// <summary>The Primer Impulse Jump: while the primer pushes the bullet across the jump (t · gjumpratio,
    /// m, up to gjump), the bullet sits that much less deep, so the case holds more gas room and the pressure is
    /// lower, as GRT's warning says. The shorter seating depth is our reading (no validated load has gjump != 0).</summary>
    void fn_VbAdjust_gjump(double t)
    {
        double moved = t * W.gjumpratio;
        if (W.gjumpratio > 0 && moved <= W.gjump)
        {
            W.Vb = Geometry.VbSeated(W.casevol, W.Dbul, W.gdepth - moved, W.gtaildiaA, W.gtaildiaB, W.gtailh,
                W.isShotShell ? 0 : W.gtailtype);
            W.mcDelta = W.mc / W.Vb;
            W.xiE = W.xeEff * W.Aeff / fn_VbStern();
        }
    }

    // ---- formula helpers ---------------------------------

    double fn_mStern(double x) => W.mp + W.sebert * W.mc + fn_mFriction() + fn_mAir(x) + (1 - W.z) * fn_mPs();
    double fn_mFriction() => W.Aeff * W.gfriction * 0.10197162129779;

    double fn_mAir(double x)
    {
        if (!S.MAirEnabled) return 0;
        double xx = x < 0 ? W.xpos : x;
        return 0.5 * (W.xeEff - xx - 0.9 * W.gLen) * W.Aeff * W.po / 112813.794;
    }

    double fn_mPs() => S.MPsEnabled ? (fn_Vx(W.xpos) + fn_VbStern()) * W.ps * 1e5 / 112813.794 : 0;
    double fn_Vx(double x) => x * W.Aeff;
    double fn_VbStern() => W.Vb - W.mc / P.pc;
    double fn_coVol(double x) => x * W.mc * P.eta / 1000;
    double fn_Z(double x) => x * fn_mStern(-1) * W.Ba / (W.Aeff * W.po);
    double fn_XpunktTheta(double x) => x * 2000 * P.Qex * W.mc * W.Ba / (W.Aeff * W.po);
    double fn_XpunktSigma(double x) => Math.Sqrt(1000 * 2 * x * P.Qex * W.mc / fn_mStern(-1));
    double fn_theta(double x) => 1 - 1 / Math.Pow(1 + x, (P.k - 1) / 2);
    double fn_Sigma(double x) => 1 - 1 / (Math.Pow(1 + x, P.k - 1) * (1 - W.thetaB));
    double fn_FactorBaPs(double x) => W.isShotShell ? 1 : 1 + x * S.FaktorFba * W.ps;
    double fn_pm(double xi, double theta) => 10 * fn_pAbs() * (theta - theta * theta) / (1 + xi);

    double fn_pAbs()
    {
        double e = P.Qex * W.mc * W.Ba;
        return 2 * (P.k - 1) * fn_mStern(-1) * e * e / (W.Aeff * W.Aeff * W.po * W.po * fn_VbStern());
    }

    double fn_EfrictionInternal(double x) => x * W.xeEff * W.gAwirk * S.FrictionInternalGawirk * 1e6;
    double fn_Etwist(double x, double v) => S.ETwistEnabled ? x * W.twistrate * v * v * W.mp * Math.PI * Math.PI / 4 : 0;
    double fn_gDrag(double x, double v, double c) => S.EAirDragEnabled ? x * W.Aeff * c * v * v * P.k : 0;

    double fn_pFIR(double x, double alpha)
    {
        W.pFIR = W.pFIR == 0 ? x : W.pFIR * (1 - alpha) + alpha * x;
        return W.pFIR;
    }

    // ---- post-processing ---------------------------------------------------

    /// <summary>Time of the last 10 %-of-peak crossing before the curve first exceeds it. GRT takes
    /// the points up to that first exceedance as (time·10, pressure), densifies them with a
    /// Catmull-Rom spline (densify, m.acaabd) and walks the dense curve backwards.</summary>
    static void compute_LeadTimePmax10(Result R, double ps)
    {
        R.Pmax10Pressure = 0.1 * R.MaxPressure;
        R.Pmax10Time = 0;
        if (!(ps < R.Pmax10Pressure)) return;
        var pts = new List<(double x, double y)>();
        foreach (var pt in R.Points)
        {
            pts.Add((pt.time * 10, pt.pressure));
            if (R.Pmax10Pressure < pt.pressure) break;
        }
        if (Densify(pts) is not { } dense) { R.invalidData = true; return; }
        for (int i = dense.Count - 1; i >= 0; i--)
        {
            if (dense[i].y <= R.Pmax10Pressure)
            {
                R.Pmax10Time = dense[i].x / 10;
                return;
            }
        }
    }

    /// <summary>GRT's curve densifier (m.acaabd with step 1): per segment, Catmull-Rom samples at
    /// t = k/n for k = 0..Int(n-1), n = Max(2, |P0-P3| summed over both axes). Null when a segment
    /// would need more than MaxSegmentPoints (absurd input; the 98 validated loads stay under 250).</summary>
    const double MaxSegmentPoints = 10_000;

    internal static List<(double x, double y)>? Densify(List<(double x, double y)> p)
    {
        var dense = new List<(double x, double y)>();
        int U = p.Count - 1;
        for (int i = 0; i < U; i++)
        {
            var p0 = p[Math.Max(0, i - 1)];
            var p1 = p[i];
            var p2 = i > U - 2 ? p[U] : p[i + 1];
            var p3 = i > U - 2 ? p[U] : p[i + 2];
            double n = Math.Max(2, Math.Abs(p0.x - p3.x) + Math.Abs(p0.y - p3.y));
            if (!(n <= MaxSegmentPoints)) return null;
            int kmax = (int)(n - 1);
            for (int k = 0; k <= kmax; k++)
            {
                double t = k / n;
                dense.Add((CatmullRom(p0.x, p1.x, p2.x, p3.x, t), CatmullRom(p0.y, p1.y, p2.y, p3.y, t)));
            }
        }
        return dense;
    }

    /// <summary>GRT's cubic spline; the order of the terms is kept, so the rounding is the same.</summary>
    internal static double CatmullRom(double a1, double a2, double a3, double a4, double t) =>
        a2 + t * (a3 / 2.0 + -a1 / 2.0)
           + t * t * ((a3 * 2.0 + (a1 - a2 * 5.0 / 2.0)) - a4 / 2.0)
           + t * t * t * (a4 / 2.0 + ((a2 * 3.0 / 2.0 + -a1 / 2.0) - a3 * 3.0 / 2.0));

    static void compute_OBT(Result R, double xe, bool halfNodes)
    {
        double lead = R.BulletLeadTime10Pmax = R.MuzzleTime - R.Pmax10Time;
        if (Obt.Nearest(Obt.Nodes(xe, lead, halfNodes)) is not { } best) return;
        R.OptimalBarrelTime = best.Time;
        R.OptimalBarrelTimeNode = best.Name;
    }

    /// <summary>Gas velocity at the muzzle (m/s); 0 when there is no gas mass or no positive muzzle pressure
    /// (leakage can empty mc, phase B pressure is not clamped), where GRT's formula would give NaN/Infinity.</summary>
    internal static double GasOutflowVelocity(double k, double Vr, double pm, double mc) =>
        mc > 0 && pm > 0 ? Math.Sqrt(k * Vr * pm / (2 * mc) * Math.Pow(2 / (k + 1), k / (k - 1))) : 0;

    static void compute_Recoil(Result R, Work W, double l, double mc, double Vr)
    {
        double mp = W.mp, mw = W.mgun, v0 = R.MuzzleVelocity;
        double pm = R.MuzzlePressure * 1e5, t = R.MuzzleTime / 1000;
        double vm = GasOutflowVelocity(l, Vr, pm, mc);
        double va = R.OutflowVelocity = Math.Sqrt(v0 * v0 + vm * vm);
        double ip = v0 * mp, ic = v0 * mc * W.sebert, iN = va * mc, ir = ip + ic + iN;
        R.RecoilImpulse = ir;
        R.RecoilImpulseProjectile = ip;
        R.RecoilImpulsePropellant = ic;
        if (mw > 0)
        {
            R.RecoilEnergy = ir * ir / (2 * mw);
            R.RecoilVelocity = ir / mw;
            if (t > 0) // a one-point run (xeEff ~ 0) has MuzzleTime 0
            {
                R.RecoilAcceleration = R.RecoilVelocity / t;
                R.RecoilForce = R.RecoilAcceleration * mw / 1000;
            }
        }
    }
}
