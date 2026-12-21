// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>GRT's parametric powder search engine, InnerBallistikToleranceSynthesis.</summary>
public class PowderSynthesisTests
{
    static readonly Settings S = new();
    static double Gr(double kg) => Math.Round(kg / Units.Grain, 2);
    static SynthSample At(double p = 0, double v = 0, double bt = 0, double blt = 0, double lv = 0.5, bool bltValid = true) =>
        new(p, v, bt, blt, bltValid, lv);

    // ---- steps -----------------------------------------------------------------------------------------------

    [Fact]
    public void StepTable_IsGrts() =>
        Assert.Equal([50, 30, 20, 10, 5, 3, 1, 0.5, 0.1, 0.05, 0.01], PowderSynthesis.StepsGrain);

    [Fact]
    public void InitSteps_BottomUp_StartsAt1Grain_FirstStepUnderAnEighth()
    {
        var s = PowderSynthesis.InitSteps(61.239 * Units.Grain, 0, 0, bottomUp: true);
        Assert.Equal(6120, s.Max);     // truncated to 0.1 gr, in 0.01 gr
        Assert.Equal(100, s.Start);
        Assert.Equal(4, s.FirstStep);  // 5 gr < 61.2/8
    }

    [Fact]
    public void InitSteps_TopDown_StartsAtMax_FirstStepUnderASixteenth()
    {
        var s = PowderSynthesis.InitSteps(61.239 * Units.Grain, 0, 0, bottomUp: false);
        Assert.Equal(6120, s.Start);
        Assert.Equal(5, s.FirstStep);  // 3 gr < 61.2/16
    }

    [Fact]
    public void InitSteps_LoadRatioBounds_ScaleMaxAndStart()
    {
        var s = PowderSynthesis.InitSteps(61.239 * Units.Grain, 0.8, 0.9, bottomUp: true);
        Assert.Equal(5510, s.Max);     // 55.115 → 55.1
        Assert.Equal(4400, s.Start);   // 55.1 · 0.8 = 44.08 → 44.0
    }

    // An absurd load ratio max (1e6 %, 1e300 %) must not overflow the grid or run a 1e5-trial search
    [Theory]
    [InlineData(10_000.0)]
    [InlineData(1e300)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void InitSteps_AbsurdLoadRatioMax_IsCappedAt200Percent(double lvMax)
    {
        foreach (var up in new[] { true, false })
        {
            var s = PowderSynthesis.InitSteps(61.239 * Units.Grain, 0, lvMax, up);
            Assert.Equal(PowderSynthesis.InitSteps(61.239 * Units.Grain, 0, 2, up), s);
            Assert.InRange(s.Max, 1, 20_000);
            Assert.InRange(s.Start, 1, s.Max);
        }
    }

    [Fact]
    public void InitSteps_AbsurdCapacity_DoesNotWrap()
    {
        var s = PowderSynthesis.InitSteps(1e300, 0, 1, bottomUp: false);
        Assert.True(s.Max > 0 && s.Start > 0, $"{s}");
    }

    [Theory]
    [InlineData(10_000.0, 2.0)]
    [InlineData(double.PositiveInfinity, 2.0)]
    [InlineData(1.5, 1.5)]
    public void Normalized_LoadRatioMax_CappedAt200Percent(double lvMax, double want) =>
        Assert.Equal(want, new SynthTargets(V: new(0, 800, 900), LvMax: lvMax).Normalized().LvMax);

    // ---- Analyse, bottom-up ----------------------------------------------------------------------------------

    [Fact]
    public void BottomUp_SingleTarget_TrueUntilReached()
    {
        var t = new SynthTargets(P: new(3000));
        Assert.True(PowderSynthesis.Analyse(At(p: 2999), t, bottomUp: true));
        Assert.True(PowderSynthesis.Analyse(At(p: 3000), t, bottomUp: true));
        Assert.False(PowderSynthesis.Analyse(At(p: 3001), t, bottomUp: true));
    }

    [Fact]
    public void BottomUp_TimesRunTheOtherWay()
    {
        var t = new SynthTargets(Bt: new(1.2));
        Assert.True(PowderSynthesis.Analyse(At(bt: 1.3), t, bottomUp: true));
        Assert.False(PowderSynthesis.Analyse(At(bt: 1.1), t, bottomUp: true));
    }

    [Fact]
    public void BottomUp_OtherTargetedQuantity_MustStayInsideItsWindow()
    {
        var t = new SynthTargets(P: new(3000), V: new(900, 850, 950));
        Assert.True(PowderSynthesis.Analyse(At(p: 2000, v: 940), t, bottomUp: true));    // p ahead, v inside
        Assert.False(PowderSynthesis.Analyse(At(p: 2000, v: 960), t, bottomUp: true));   // v over its max
    }

    [Fact]
    public void BottomUp_OtherTargetWithoutBounds_IsNeverInside()   // GRT: a quantity with no bounds is never "ok"
    {
        var t = new SynthTargets(P: new(3000), V: new(900));
        Assert.False(PowderSynthesis.Analyse(At(p: 2000, v: 800), t, bottomUp: true));
    }

    [Fact]
    public void BottomUp_LoadRatioOverMax_Stops()
    {
        var t = new SynthTargets(P: new(3000), LvMax: 0.9);
        Assert.True(PowderSynthesis.Analyse(At(p: 2000, lv: 0.9), t, bottomUp: true));
        Assert.False(PowderSynthesis.Analyse(At(p: 2000, lv: 0.91), t, bottomUp: true));
    }

    [Fact]
    public void BottomUp_InvalidBlt_NeverAhead()
    {
        var t = new SynthTargets(Blt: new(0.5));
        Assert.True(PowderSynthesis.Analyse(At(blt: 0.6), t, bottomUp: true));
        Assert.False(PowderSynthesis.Analyse(At(blt: 0.6, bltValid: false), t, bottomUp: true));
    }

    // ---- Analyse, top-down -----------------------------------------------------------------------------------

    [Fact]
    public void TopDown_IsTheMirror()
    {
        var t = new SynthTargets(P: new(3000), V: new(900, 850, 950), LvMin: 0.5);
        Assert.True(PowderSynthesis.Analyse(At(p: 3500, v: 860, lv: 0.6), t, bottomUp: false));
        Assert.False(PowderSynthesis.Analyse(At(p: 3500, v: 840, lv: 0.6), t, bottomUp: false));   // v under its min
        Assert.False(PowderSynthesis.Analyse(At(p: 3500, v: 860, lv: 0.4), t, bottomUp: false));   // Lv under min
        Assert.False(PowderSynthesis.Analyse(At(p: 2900, v: 1000, lv: 0.6), t, bottomUp: false));  // both past
    }

    // ---- the loop --------------------------------------------------------------------------------------------

    static readonly Func<double, SynthSample> Linear = kg => At(p: 61.3 * (kg / Units.Grain));   // 61.3 bar a grain

    [Fact]
    public void Search_BottomUp_LastChargeUnderTheTarget()
    {
        var kg = PowderSynthesis.Search(Linear, new(P: new(3000)), bottomUp: true, 100 * Units.Grain, TestContext.Current.CancellationToken);
        Assert.Equal(48.93, Gr(kg!.Value));   // 3000 / 61.3 = 48.9396
    }

    [Fact]
    public void Search_TopDown_LastChargeOverTheTarget()
    {
        var kg = PowderSynthesis.Search(Linear, new(P: new(3000)), bottomUp: false, 100 * Units.Grain, TestContext.Current.CancellationToken);
        Assert.Equal(48.94, Gr(kg!.Value));
    }

    [Fact]
    public void Search_TargetPassedAtTheStart_Fails() =>
        Assert.Null(PowderSynthesis.Search(Linear, new(P: new(30)), bottomUp: true, 100 * Units.Grain, TestContext.Current.CancellationToken));

    [Fact]
    public void Search_TargetNeverReached_StopsAtTheMaximum()
    {
        var kg = PowderSynthesis.Search(Linear, new(P: new(99999)), bottomUp: true, 61.239 * Units.Grain, TestContext.Current.CancellationToken);
        Assert.Equal(61.2, Gr(kg!.Value));
    }

    [Fact]
    public void Search_Cancel_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            PowderSynthesis.Search(Linear, new(P: new(3000)), true, 100 * Units.Grain, cts.Token));
    }

    // ---- targets as the window passes them ----------------------------------------------------------------------

    [Fact]
    public void Normalized_TargetFromMinMax_AndLoadRatioMaxFix()
    {
        var t = new SynthTargets(V: new(0, 800, 900), LvMin: 0.8, LvMax: 0.5).Normalized();
        Assert.Equal(850, t.V.Target);
        Assert.Equal(1.0, t.LvMax);
        Assert.True(t.Any);
        Assert.False(new SynthTargets(LvMin: 0.8).Any);
    }

    [Fact]
    public void Normalized_TargetWithoutBothBounds_IsDropped()   // viasynth_Compute: target = 0 unless min > 0 and max > 0
    {
        var t = new SynthTargets(P: new(3000), V: new(800, 780), Bt: new(1.2, 0, 1.3), Blt: new(0.9, 0.8, 1.0)).Normalized();
        Assert.Equal(0, t.P.Target);
        Assert.Equal(0, t.V.Target);
        Assert.Equal(0, t.Bt.Target);
        Assert.Equal(0.9, t.Blt.Target);
        Assert.False(new SynthTargets(P: new(3000)).Normalized().Any);
    }

    // ---- result filters (SynthResultCheckFilters_IsValid) --------------------------------------------------

    static readonly SynthTargets Window = new SynthTargets(P: new(3000, 2900, 3100), V: new(800, 790, 810),
        Bt: new(1.0, 0.9, 1.1), Blt: new(0.5, 0.4, 0.6), LvMin: 0.8, LvMax: 1.0, ZMin: 0.9).Normalized();

    static SynthSample In(double p = 3000, double v = 800, double bt = 1.0, double blt = 0.5, double lv = 0.9,
        double z = 0.95, bool bltValid = true) => new(p, v, bt, blt, bltValid, lv, z);

    [Fact]
    public void IsValid_NoFilterOn_KeepsEverything() =>
        Assert.True(PowderSynthesis.IsValid(In(p: 9999, v: 1, bltValid: false, z: 0), Window, new SynthFilters()));

    [Fact]
    public void IsValid_EachFilter_DiscardsOnlyItsSide_BoundsKept()
    {
        Assert.False(PowderSynthesis.IsValid(In(p: 2899), Window, new(PMin: true)));
        Assert.True(PowderSynthesis.IsValid(In(p: 2899), Window, new(PMax: true)));
        Assert.True(PowderSynthesis.IsValid(In(p: 2900), Window, new(PMin: true)));   // equal to a bound is kept
        Assert.False(PowderSynthesis.IsValid(In(p: 3101), Window, new(PMax: true)));
        Assert.False(PowderSynthesis.IsValid(In(v: 789), Window, new(VMin: true)));
        Assert.False(PowderSynthesis.IsValid(In(v: 811), Window, new(VMax: true)));
        Assert.False(PowderSynthesis.IsValid(In(bt: 0.89), Window, new(BtMin: true)));
        Assert.False(PowderSynthesis.IsValid(In(bt: 1.11), Window, new(BtMax: true)));
        Assert.False(PowderSynthesis.IsValid(In(lv: 0.79), Window, new(LvMin: true)));
        Assert.False(PowderSynthesis.IsValid(In(lv: 1.01), Window, new(LvMax: true)));
        Assert.False(PowderSynthesis.IsValid(In(z: 0.894), Window, new(ZMin: true)));
        Assert.True(PowderSynthesis.IsValid(In(z: 0.896), Window, new(ZMin: true)));   // z and its min rounded to 2 digits
    }

    [Fact]
    public void IsValid_Blt_UsesTheBltWindow_AndDropsAnInvalidBlt()
    {
        Assert.False(PowderSynthesis.IsValid(In(blt: 0.39), Window, new(BltMin: true)));
        Assert.False(PowderSynthesis.IsValid(In(blt: 0.61), Window, new(BltMax: true)));
        Assert.True(PowderSynthesis.IsValid(In(blt: 0.45), Window, new(BltMin: true, BltMax: true)));
        Assert.False(PowderSynthesis.IsValid(In(bltValid: false), Window, new(BltMax: true)));
    }

    [Fact]
    public void IsValid_RowWithoutTarget_IsNotFiltered()
    {
        var t = new SynthTargets(V: new(800, 790, 810)).Normalized();
        Assert.True(PowderSynthesis.IsValid(In(p: 1, bt: 9, blt: 9, lv: 9, z: 0), t,
            new(PMin: true, BtMax: true, BltMax: true, LvMax: true, ZMin: true)));
    }

    // ---- result marks (SynthResultDisplayValues_Create) ------------------------------------------------------

    [Fact]
    public void Marks_DeviationFromTarget_OutsideTheWindowIsOut()
    {
        var m = PowderSynthesis.Marks(In(p: 3150, v: 792, lv: 0.7, z: 0.5, bltValid: false), Window);
        Assert.Equal(new SynthMark(true, true, 5.0), m.P);
        Assert.Equal(new SynthMark(true, false, -1.0), m.V);
        Assert.Equal(new SynthMark(false, true, 0), m.Blt);          // an invalid BLT is always out, never a target
        Assert.Equal(new SynthMark(true, true, -12.5), m.Lv);        // Min(min, Lv) / min
        Assert.Equal(new SynthMark(true, false, 0), PowderSynthesis.Marks(In(lv: 1.5), Window).Lv);   // no max check
        Assert.True(m.Z.Out);
        Assert.False(PowderSynthesis.Marks(In(), new SynthTargets()).P.Targeted);
    }

    [Theory]
    [InlineData(0.99, 0), InlineData(1, 1), InlineData(-2.9, 1), InlineData(3, 2), InlineData(5, 3),
     InlineData(-10, 4), InlineData(19.9, 4), InlineData(20, 5), InlineData(double.NaN, 5)]
    public void DeviationBand_AsGrtsColourSteps(double deviation, int band) =>
        Assert.Equal(band, PowderSynthesis.DeviationBand(deviation));

    [Fact]
    public void Rounded_AsReadResultsRounded()
    {
        var r = new Result { MaxPressure = 3352.6, MuzzleVelocity = 858.04, MuzzleTime = 1.234567, BulletLeadTime10Pmax = 0.765432,
            LoadRatio = 0.9123456, z = 0.94321 };
        var s = PowderSynthesis.Rounded(r, ps: 250);
        Assert.Equal(new SynthSample(3353, 858.0, 1.2346, 0.7654, true, 0.91235, 0.94321), s);
        Assert.False(PowderSynthesis.Rounded(r, ps: 340).BltValid);   // valid only while ps < 10 % of Pmax
    }

    // ---- one powder on a real load -------------------------------------------------------------------------

    [SampleFact]
    public void Compute_Load006_OwnPowder_MatchesTheChargeSearch()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var r = PowderSynthesis.Compute(load, S, new SynthTargets(P: new(54244 * UnitCatalog.Psi.Factor, 3000, 4000)));
        Assert.Null(r.Error);
        Assert.False(r.BottomUp);
        Assert.Equal(57.37, Gr(r.ChargeKg));   // ChargeSearchTests.Pmax_MatchesGrt
        Assert.NotNull(r.Result);
    }

    [SampleFact]
    public void Compute_ReportsEachTrialOfTheSearch()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var trials = new List<(double Kg, Result R)>();
        var r = PowderSynthesis.Compute(load, S, new SynthTargets(P: new(54244 * UnitCatalog.Psi.Factor, 3000, 4000)),
            trial: (kg, res) => trials.Add((kg, res)));
        Assert.True(trials.Count > 2);
        Assert.All(trials, t => Assert.True(t.R.MaxPressure > 0));
        Assert.Contains(trials, t => Math.Abs(t.Kg - r.ChargeKg) < 1e-12);
    }

    [SampleFact]
    public void WithPropellant_PutsTheCandidateIntoACopy()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var row = new Dictionary<string, string> { ["mname"] = "Hodgdon", ["pname"] = "Clays", ["Ba"] = "6.56", ["pcd"] = "500" };
        var copy = PowderSynthesis.WithPropellant(load, c => row.TryGetValue(c, out var v) ? v : "");
        var (_, p) = GrtLoad.Parse(copy);
        Assert.Equal(6.56, p.Ba);
        Assert.Equal(500, p.pcd);
        Assert.NotEqual(6.56, GrtLoad.Parse(load).P.Ba);   // the load is untouched
    }

    /// <summary>A load with no charge yet is searched as GRT does (capacity = pcd·Vb, whatever the charge).</summary>
    [SampleFact]
    public void Compute_LoadWithoutCharge_FindsTheSameCharge()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var empty = new XDocument(load);
        empty.Descendants("propellant").Elements("input").Single(e => (string?)e.Attribute("name") == "mc").SetAttributeValue("value", "0");
        var targets = new SynthTargets(P: new(54244 * UnitCatalog.Psi.Factor, 3000, 4000));
        var r = PowderSynthesis.Compute(empty, S, targets);
        Assert.Null(r.Error);
        Assert.Equal(PowderSynthesis.Compute(load, S, targets).ChargeKg, r.ChargeKg, 12);
    }

    /// <summary>A case with no room for powder fails with its own error, so the window can say why.</summary>
    [SampleFact]
    public void Compute_CaseWithoutVolume_SaysSo()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        foreach (var e in load.Descendants("input").Where(e => (string?)e.Attribute("name") == "casevol")) e.SetAttributeValue("value", "0");
        Assert.Equal(PowderSynthesis.NoCaseVolume, PowderSynthesis.Compute(load, S, new SynthTargets(P: new(3500, 3000, 4000))).Error);
    }

    [SampleFact]
    public void Compute_NoPowderDensity_IsAnError()
    {
        var load = XDocument.Load(Repo.Load("006 "));
        var copy = PowderSynthesis.WithPropellant(load, c => c == "pcd" ? "0" : "");
        Assert.NotNull(PowderSynthesis.Compute(copy, S, new SynthTargets(P: new(3000))).Error);
    }
}
