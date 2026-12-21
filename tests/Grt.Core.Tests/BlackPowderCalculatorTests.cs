// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>Extras ▸ Black Powder Calculator: the powder table, the six velocity
/// formulas, the result's rounding and the session state.</summary>
public sealed class BlackPowderCalculatorTests
{
    // ---- powders -----------------------------------------------------------------------------------------

    [Fact]
    public void Powders_ThreeGrades()
    {
        Assert.Equal(
            [("Goex Fg", 1463.0, 0.066), ("Goex FFg", 1602.0, 0.047), ("Goex FFFg", 1742.0, 0.033)],
            BlackPowderCalculator.Powders.Select(p => (p.Name, p.P, p.KernelIn)));
    }

    /// <summary>Kolbe, Classical Internal Ballistics: For the Digital Age, eq. 9.71 (Don Miller): v = K·l^¼·√(C/(m + C/2))
    /// ft/s, K 1050 / 1150 / 1250 for Fg / FFg / FFFg. The muzzle loader round ball form with the table's P stays
    /// within 0.5% of it on .440-.570 lead balls, 40-120 gr, 24 and 32 in.</summary>
    [Theory]
    [InlineData("Goex Fg", 1050)]
    [InlineData("Goex FFg", 1150)]
    [InlineData("Goex FFFg", 1250)]
    public void Powders_P_MatchesMillersK(string name, double k)
    {
        double p = BlackPowderCalculator.Find(name)!.P;
        (double ball, double charge)[] loads =
            [(0.440, 40), (0.440, 60), (0.490, 50), (0.490, 70), (0.490, 100), (0.530, 80), (0.530, 120), (0.570, 90)];
        foreach (var (dia, charge) in loads)
            foreach (double barrel in new[] { 24.0, 32.0 })
            {
                double m = 4.0 / 3 * Math.PI * Math.Pow(dia / 2, 3) * 0.4097 * 7000;
                double miller = k * Math.Pow(barrel, 0.25) * Math.Sqrt(charge / (m + 0.5 * charge));
                double v = BlackPowderCalculator.Velocity(BlackPowderFormula.MuzzleLoader, p, barrel, m, BlackPowderBullet.RoundBall, charge)!.Value;
                Assert.InRange(v / miller, 0.995, 1.005);
            }
    }

    // ---- Kolbe's numerical model (ours, BNP1) ---------------------------------------------------------------------

    [Fact]
    public void Kolbe_GoexFFg_50Ball_70Gr_28In_IsTheEngineRun()
    {
        double ball = 4.0 / 3 * Math.PI * Math.Pow(0.245, 3) * 0.4097 * 7000; // .490 lead ball, grains
        var r = BlackPowderCalculator.Kolbe(BlackPowderCalculator.Find("Goex FFg"), 0.5, 28, ball, 70)!.Value;
        // BNP1's final black powder settings; before them 1516.5 ft/s, 12,169 psi
        Assert.Equal(1583.1, r.Fps, 0.002 * 1583.1);
        Assert.Equal(13027, r.Psi, 0.002 * 13027);
    }

    /// <summary>BNP1's graphs get the run thinned to about TracePoints steps: ignition, the peak and the muzzle kept.</summary>
    [Fact]
    public void Kolbe_Trace_IsThinned_KeepingIgnitionPeakAndMuzzle()
    {
        double ball = 4.0 / 3 * Math.PI * Math.Pow(0.245, 3) * 0.4097 * 7000;
        var r = BlackPowderCalculator.Kolbe(BlackPowderCalculator.Find("Goex FFg"), 0.5, 28, ball, 70)!.Value;
        var t = r.Trace;
        Assert.InRange(t.Count, BlackPowderCalculator.TracePoints / 2, BlackPowderCalculator.TracePoints + 1);
        Assert.Equal(0, t[0].Time);
        Assert.Equal(r.Fps, t[^1].Velocity / 0.3048, 1e-6);
        Assert.Equal(r.Psi, t.Max(s => s.Pressure) / 6894.757293168, 1e-6);
        for (int i = 1; i < t.Count; i++) Assert.True(t[i].Time > t[i - 1].Time);
    }

    [Theory]
    [InlineData(null, 0.5, 28, 177, 70)]
    [InlineData("Goex FFg", 0, 28, 177, 70)]
    [InlineData("Goex FFg", 0.5, 0, 177, 70)]
    [InlineData("Goex FFg", 0.5, 28, 0, 70)]
    [InlineData("Goex FFg", 0.5, 28, 177, 0)]
    public void Kolbe_NeedsAPowderAndEveryInput(string? powder, double bore, double barrel, double bullet, double charge) =>
        Assert.Null(BlackPowderCalculator.Kolbe(BlackPowderCalculator.Find(powder), bore, barrel, bullet, charge));

    [Fact]
    public void Find_ByName_UnknownIsNull()
    {
        Assert.Equal(1602, BlackPowderCalculator.Find("Goex FFg")!.P);
        Assert.Null(BlackPowderCalculator.Find("Swiss FFFg"));
        Assert.Null(BlackPowderCalculator.Find(""));
        Assert.Null(BlackPowderCalculator.Find(null));
        Assert.Null(BlackPowderCalculator.Find("Goex FFFFg"));
    }

    // ---- formulas: P 1544, 32 in, 493 gr bullet, 65 gr charge ---------------------------------------------

    [Theory]
    [InlineData(BlackPowderFormula.MuzzleLoader, BlackPowderBullet.RoundBall, 916.8630884413371)]
    [InlineData(BlackPowderFormula.MuzzleLoader, BlackPowderBullet.RoundNose, 1011.0807448566354)]
    [InlineData(BlackPowderFormula.MuzzleLoader, BlackPowderBullet.Minie, 1054.4654197570658)]
    [InlineData(BlackPowderFormula.Cartridge, BlackPowderBullet.RoundBall, 1099.3874865970834)]
    [InlineData(BlackPowderFormula.Cartridge, BlackPowderBullet.RoundNose, 1202.5483950429018)]
    [InlineData(BlackPowderFormula.Cartridge, BlackPowderBullet.Minie, 1216.971139243345)]
    public void Velocity_SixFormulas(BlackPowderFormula formula, BlackPowderBullet bullet, double fps)
    {
        double? v = BlackPowderCalculator.Velocity(formula, 1544, 32, 493, bullet, 65);
        Assert.NotNull(v);
        Assert.Equal(fps, v!.Value, 9);
    }

    /// <summary>Another point per formula (other powder, barrel and ratio) so a wrong exponent cannot hide.</summary>
    [Theory]
    [InlineData(BlackPowderFormula.MuzzleLoader, BlackPowderBullet.RoundBall, 1200.423793838282)]
    [InlineData(BlackPowderFormula.Cartridge, BlackPowderBullet.RoundNose, 1530.6877616159645)]
    public void Velocity_GoexFg_28In_230Gr_70Gr(BlackPowderFormula formula, BlackPowderBullet bullet, double fps) =>
        Assert.Equal(fps, BlackPowderCalculator.Velocity(formula, 1418, 28, 230, bullet, 70)!.Value, 9);

    /// <summary>GRT's (German) help screenshot shows 335 m/s (1099 ft/s) for "Rundkopf" on the cartridge formula, which is
    /// the round-ball value; round nose gives 367 m/s (1203 ft/s). "Rundkopf" is Round Nose, and the English GRT matches our
    /// round nose (RoundNose_GrtScreenshot), so the help picture is GRT's own slip.</summary>
    [Fact]
    public void HelpScreenshot_RoundNose1203_RoundBallMatchesTheScreenshot()
    {
        var nose = BlackPowderCalculator.Velocity(BlackPowderFormula.Cartridge, 1544, 32, 493, BlackPowderBullet.RoundNose, 65)!.Value;
        Assert.Equal((367, 1203), BlackPowderCalculator.Rounded(nose));
        var ball = BlackPowderCalculator.Velocity(BlackPowderFormula.Cartridge, 1544, 32, 493, BlackPowderBullet.RoundBall, 65)!.Value;
        Assert.Equal((335, 1099), BlackPowderCalculator.Rounded(ball));
    }

    /// <summary>a screenshot of GRT: cartridge formula, P 1628, 8 in barrel, 160 gr round nose,
    /// 35 gr charge → 337 m/s, 1107 ft/s.</summary>
    [Fact]
    public void RoundNose_GrtScreenshot()
    {
        var v = BlackPowderCalculator.Velocity(BlackPowderFormula.Cartridge, 1628, 8, 160, BlackPowderBullet.RoundNose, 35)!.Value;
        Assert.Equal((337, 1107), BlackPowderCalculator.Rounded(v));
    }

    [Theory]
    [InlineData(0, 32, 493, 65)]
    [InlineData(1544, 0, 493, 65)]
    [InlineData(1544, 32, 0, 65)]
    [InlineData(1544, 32, 493, 0)]
    [InlineData(1544, -32, 493, 65)]
    [InlineData(1544, 32, -493, 65)]
    [InlineData(1544, 32, 493, -65)]
    [InlineData(1544, double.NaN, 493, 65)]
    public void Velocity_NeedsEveryInputAboveZero(double p, double barrel, double bullet, double charge) =>
        Assert.Null(BlackPowderCalculator.Velocity(BlackPowderFormula.Cartridge, p, barrel, bullet, BlackPowderBullet.RoundNose, charge));

    [Fact]
    public void Velocity_NeedsABulletType() =>
        Assert.Null(BlackPowderCalculator.Velocity(BlackPowderFormula.MuzzleLoader, 1544, 32, 493, null, 65));

    /// <summary>m/s = ft/s / 3.2808398950131, both rounded to whole numbers.</summary>
    [Fact]
    public void Rounded_MetresAndFeetPerSecond()
    {
        Assert.Equal((305, 1000), BlackPowderCalculator.Rounded(1000));
        Assert.Equal((0, 1), BlackPowderCalculator.Rounded(0.5));
    }

    // ---- session state -------------------------------------------------------------------------------------

    [Fact]
    public void State_Default_MuzzleLoaderNothingElse()
    {
        Assert.Equal(new BlackPowderState("MuzzleLoader", "", "", 0, 0, 0), BlackPowderState.Default);
    }

    [Fact]
    public void State_Checked_UnknownNamesDropped_BadNumbersZero()
    {
        var s = new BlackPowderState("Laser", "Goex FFFFg", "Sabot", double.NaN, -1, double.PositiveInfinity, -0.5).Checked();
        Assert.Equal(new BlackPowderState("MuzzleLoader", "", "", 0, 0, 0), s);
        var ok = new BlackPowderState("Cartridge", "Goex FFg", "Minie", 30, 400, 60, 0.45);
        Assert.Equal(ok, ok.Checked());
        Assert.Equal(BlackPowderState.Default, new BlackPowderState(null!, null!, null!, 0, 0, 0).Checked());
    }

    /// <summary>A session saved with a powder that is no longer listed opens with the powder of that grade.</summary>
    [Fact]
    public void State_Checked_APowderNoLongerListed_IsTheOneOfItsGrade()
    {
        foreach (var (was, now) in new[] { ("Swiss 1.5 Fg", "Goex FFg"), ("Swiss FFFg", "Goex FFFg"), ("Wano PP", "Goex FFg"), ("Wano PPP", "Goex FFFg") })
        {
            Assert.Null(BlackPowderCalculator.Find(was));
            Assert.Equal(now, new BlackPowderState("Cartridge", was, "RoundBall", 28, 230, 70).Checked().Powder);
        }
        Assert.Equal("", new BlackPowderState("Cartridge", "Goex FFFFg", "RoundBall", 28, 230, 70).Checked().Powder);   // never listed
        Assert.Null(BlackPowderCalculator.ForSession(null));
    }

    [Fact]
    public void State_KeysOfTheEnums()
    {
        var s = new BlackPowderState("Cartridge", "Goex FFg", "RoundNose", 1, 1, 1);
        Assert.Equal(BlackPowderFormula.Cartridge, s.FormulaValue);
        Assert.Equal(BlackPowderBullet.RoundNose, s.BulletValue);
        Assert.Null(BlackPowderState.Default.BulletValue);
        Assert.Equal(BlackPowderFormula.MuzzleLoader, BlackPowderState.Default.FormulaValue);
    }

    [Fact]
    public void LastOpen_KeepsTheState_OlderFileHasNone()
    {
        var file = Path.Combine(Path.GetTempPath(), $"grt-bp-{Guid.NewGuid():N}.json");
        try
        {
            var s = new BlackPowderState("Cartridge", "Goex Fg", "RoundNose", 32, 493, 65.5, 0.45);
            LastOpen.Write(file, new LastOpen([], 0, BlackPowder: s));
            Assert.Equal(s, LastOpen.Read(file).BlackPowder);
            // a file from before the bore diameter reads it as not set
            File.WriteAllText(file, File.ReadAllText(file).Replace(",\"BoreDiameter\":0.45", ""));
            Assert.Equal(s with { BoreDiameter = 0 }, LastOpen.Read(file).BlackPowder);
            LastOpen.Write(file, new LastOpen([], 0));
            Assert.Null(LastOpen.Read(file).BlackPowder);
        }
        finally { File.Delete(file); }
    }
}
