// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Engine.Tests;

/// <summary>The two .30 cal worked examples in AMCP 706-150 (1965).
/// Neither names its powder; both loads use IMR 4895 (the M2 Ball powder) as a stand-in. Case volume is set
/// so the free volume behind the seated bullet matches the handbook, and xe so the travel matches.</summary>
public sealed class HandbookCasesTests
{
    const double Psi = 14.5037738; // per bar
    readonly ITestOutputHelper _out;
    public HandbookCasesTests(ITestOutputHelper output) => _out = output;

    static string Load(string name) => Path.Combine(Reference.RepoRoot, "validation", "loads", name);
    const string Frankford = "101 ib1965 30 cal M2 frankford.grtload";
    const string Strittmater = "102 ib1965 30 cal strittmater.grtload";

    static Result RunGrt(string file, double baScale = 1)
    {
        var (w, p) = GrtLoad.Read(Load(file));
        p.Ba *= baScale;
        var s = new Solver(w, p);
        s.ComputeMain();
        return s.R;
    }

    /// <summary>Handbook p 2-41: Frankford Cal .30 Ball M2, 150 gr, 49.9 gr, recorded 2832 fps.</summary>
    [SampleFact]
    public void FrankfordM2_GrtMode_MatchesRecordedVelocity()
    {
        var r = RunGrt(Frankford);
        double v = r.MuzzleVelocity / Units.Foot;
        _out.WriteLine($"GRT: v0 {v:F0} fps, Pmax {r.MaxPressure * Psi:F0} psi");
        Assert.False(r.invalidData);
        Assert.InRange(v, 2832 * 0.97, 2832 * 1.03);
    }

    [SampleFact]
    public void FrankfordM2_Bnp1Mode_MatchesRecordedVelocity()
    {
        var (w, p) = GrtLoad.Read(Load(Frankford));
        // BNP1 mode takes P-Max's IMR 4895 vivacity (60.9 per 100 bar), not GRT's 0.5535 in the load
        var s = new Bnp1Solver(w, p, new Bnp1Powder(Bnp1Base.Single, 0.59722));
        s.ComputeMain();
        double v = s.R.MuzzleVelocity / Units.Foot;
        _out.WriteLine($"BNP1: v0 {v:F0} fps, Pmax {s.R.MaxPressure * Psi:F0} psi");
        Assert.False(s.R.invalidData);
        Assert.InRange(v, 2832 * 0.95, 2832 * 1.05);
    }

    /// <summary>Handbook p 2-40: Strittmater's example, measured 2565 fps and 35,890 psi with an unnamed powder.
    /// Fit Ba to the measured velocity (as Powder Calibration would), then the predicted peak pressure must land
    /// near the measured one.</summary>
    [SampleFact]
    public void Strittmater_BaFitToVelocity_PredictsMeasuredPressure()
    {
        double lo = 0.5, hi = 1.5;
        for (int i = 0; i < 30; i++)
        {
            double m = (lo + hi) / 2;
            if (RunGrt(Strittmater, m).MuzzleVelocity / Units.Foot > 2565) hi = m; else lo = m;
        }
        var r = RunGrt(Strittmater, lo);
        double v = r.MuzzleVelocity / Units.Foot, pPsi = r.MaxPressure * Psi;
        _out.WriteLine($"Ba x{lo:F4}: v0 {v:F0} fps, Pmax {pPsi:F0} psi");
        Assert.False(r.invalidData);
        Assert.InRange(v, 2560, 2570);
        Assert.InRange(lo, 0.8, 1.0); // a slower powder than IMR 4895: unfitted it runs ~170 fps fast
        Assert.InRange(pPsi, 35890 * 0.90, 35890 * 1.10);
    }
}
