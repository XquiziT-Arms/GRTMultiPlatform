// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class ResultViewTests
{
    static ComputeOutcome Outcome(string path) => LadderDriver.Compute(System.Xml.Linq.XDocument.Load(path), new Settings());

    /// <summary>GRT's results, row for row (Windows PC, 6.5 Creedmoor ladder): seven rows a column, labels as GRT words them.</summary>
    [SampleFact]
    public void Summary_IsGrtsFourteenRows()
    {
        var r = Outcome(Samples.First).Main;
        var rows = ResultView.Summary(r, UnitSet.Metric);
        Assert.Equal(new[] { "Maximum pressure", "Muzzle pressure", "Projectile energy", "Muzzle velocity",
            "Barrel time, total (BT)", "Bullet lead time from 10% Pmax (BLT)", $"Optimal Barrel Time (OBT {r.OptimalBarrelTimeNode})" },
            rows.Where(x => x.Column == 0).Select(x => x.Label));
        Assert.Equal(new[] { "Gas outflow velocity", "Projectile spin", "Recoil energy", "IPSC/MIP factor", "Load ratio",
            "Burnt propellant", "Effective efficiency rate" }, rows.Where(x => x.Column == 1).Select(x => x.Label));
    }

    /// <summary>The two numbers most users want, big above GRT's lists, whatever the lists hold.</summary>
    [Fact]
    public void Headline_IsPeakPressureAndMuzzleVelocity()
    {
        var r = new Result { MaxPressure = 3619.78, MuzzleVelocity = 856.71 };
        var rows = ResultView.Headline(r, UnitSet.Metric);
        Assert.Equal(new[] { "Maximum pressure", "Muzzle velocity" }, rows.Select(x => x.Label));
        Assert.Equal(new[] { "3620 bar", "856.7 m/s" }, rows.Select(x => x.Value));
        Assert.Equal(new[] { ResultKind.Pressure, ResultKind.Velocity }, rows.Select(x => x.Kind));
        Assert.Equal(new[] { "Maximum pressure" }, ResultView.Summary(r, UnitSet.Metric, "maxpressure").Select(x => x.Label));
        Assert.Matches(@"^\d+ psi$", ResultView.Headline(r, UnitSet.Imperial)[0].Value);
        Assert.Empty(ResultView.Headline(new Result { invalidData = true, MaxPressure = 1234 }, UnitSet.Metric));
    }

    /// <summary>A row whose value has a unit the Results pane can change (pressure, velocity, energy,
    /// impulse, force) names its quantity for the row's ruler; percent, ms, krpm and the factors have no ruler.</summary>
    [SampleFact]
    public void Summary_RowsWithAChangeableUnit_NameTheirQuantity_TheRestHaveNoRuler()
    {
        var r = Outcome(Samples.First).Main;
        var names = "maxpressure muzzlepressure muzzleenergy muzzlevelocity muzzletime bulletleadtime optimalbarreltime " +
            "outflowvelocity muzzlerpm recoilenergy factors loadratio burnratio efficiency impulse recoilforce recoilvelocity";
        var rows = ResultView.Summary(r, UnitSet.Metric, names.Replace(' ', '\n'));
        Quantity? Unit(string key) => rows.Single(x => x.Label == ResultView.Label(key)).Unit;
        Assert.Equal(Quantity.Pressure, Unit("maxpressure"));
        Assert.Equal(Quantity.Pressure, Unit("muzzlepressure"));
        Assert.Equal(Quantity.Energy, Unit("muzzleenergy"));
        Assert.Equal(Quantity.Energy, Unit("recoilenergy"));
        Assert.Equal(Quantity.Velocity, Unit("muzzlevelocity"));
        Assert.Equal(Quantity.Velocity, Unit("outflowvelocity"));
        Assert.Equal(Quantity.Velocity, Unit("recoilvelocity"));
        Assert.Equal(Quantity.Impulse, Unit("impulse"));
        Assert.Equal(Quantity.Force, Unit("recoilforce"));
        foreach (var key in new[] { "muzzletime", "bulletleadtime", "muzzlerpm", "factors", "loadratio", "burnratio", "efficiency" })
            Assert.Null(Unit(key));
        Assert.Null(rows.Single(x => x.Label.StartsWith("Optimal Barrel Time")).Unit);
        Assert.All(rows, x => Assert.Equal(x.Unit != null, x.HasRuler));
        // the big line has no ruler of its own: the toolbar's units button and the rows' rulers set its units
        Assert.All(ResultView.Headline(r, UnitSet.Metric), x => Assert.False(x.HasRuler));
    }

    [SampleFact]
    public void Summary_ValuesAsGrtShowsThem()
    {
        var r = Outcome(Samples.First).Main;
        var v = ResultView.Summary(r, UnitSet.Imperial).Select(x => x.Value).ToList();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Matches(@"^\d+ psi$", v[0]);
        Assert.Matches(@"^\d+ ft-lb$", v[2]);
        Assert.Matches(@"^\d+\.\d ft/s$", v[3]);
        Assert.Equal(r.MuzzleTime.ToString("0.0000", inv) + " ms", v[4]);                 // 1.3473 ms
        Assert.Equal(r.BulletLeadTime10Pmax.ToString("0.0000", inv) + " ms", v[5]);
        Assert.Equal(r.OptimalBarrelTime.ToString("0.0000", inv) + " ms", v[6]);
        Assert.Equal((r.OutflowVelocity / 0.3048).ToString("0.0", inv) + " ft/s", v[7]);  // 3181.5 ft/s
        Assert.Equal($"{r.IPSCFaktor.ToString("0", inv)}, {r.MIPFaktor.ToString("0", inv)}", v[10]);   // 355, 702
        Assert.Equal((r.LoadRatio * 100).ToString("0.0", inv) + " %", v[11]);
        Assert.Equal((r.z * 100).ToString("0.0", inv) + " %", v[12]);
        Assert.Equal((r.Efficiency * 100).ToString("0.0", inv) + " %", v[13]);
    }

    [SampleFact]
    public void Summary_FollowsChangeUnits()
    {
        var r = Outcome(Samples.First).Main;
        var u = UnitSet.Metric.CycleResult(Quantity.Pressure).CycleResult(Quantity.Energy).CycleResult(Quantity.Velocity);
        var v = ResultView.Summary(r, u).Select(x => x.Value).ToList();
        Assert.Matches(@"^\d+ psi$", v[0]);
        Assert.Matches(@"^\d+ ft-lb$", v[2]);
        Assert.Matches(@"^\d+\.\d ft/s$", v[3]);
        Assert.EndsWith(" ft/s", v[7]);
    }

    [Fact]
    public void Summary_SpinAndRecoil_DashWithoutTwistOrGunWeight()
    {
        var rows = ResultView.Summary(new Result { MaxPressure = 3000, BurnoutInBarrel = true }, UnitSet.Metric);
        Assert.Equal("-", rows[8].Value);
        Assert.Equal("-", rows[9].Value);
        rows = ResultView.Summary(new Result { MaxPressure = 3000, MuzzleRPM = 246200, RecoilEnergy = 12.345 }, UnitSet.Metric);
        Assert.Equal("246.2 krpm", rows[8].Value);
        Assert.Equal("12.35 J", rows[9].Value);
    }

    /// <summary>GRT's configured lists: a column per blank-line block, names in any case,
    /// unknown names skipped, the values GRT adds beyond its default (labels as GRT's report help words them).</summary>
    [Fact]
    public void Summary_FromConfiguredLists()
    {
        var r = new Result { MaxPressure = 3000, IPSCFaktor = 355.4, MIPFaktor = 702.2, RecoilImpulse = 12.3456,
            RecoilImpulseProjectile = 8.1, RecoilImpulsePropellant = 4.2, RecoilForce = 1.2344, RecoilVelocity = 3.456 };
        var rows = ResultView.Summary(r, UnitSet.Metric, "maxpressure\nNoSuchValue\n\nFactorIPSC\nFactorMIP\n\n"
            + "Impulse\nImpulseProjectile\nImpulsePropellant\nRecoilForce\nRecoilVelocity");
        Assert.Equal(new[] { 0, 1, 1, 2, 2, 2, 2, 2 }, rows.Select(x => x.Column));
        Assert.Equal(new[] { "Maximum pressure", "IPSC factor", "MIP-Factor", "Overall impulse", "Projectile impulse",
            "Propellant impulse", "Recoil force", "Recoil velocity" }, rows.Select(x => x.Label));
        Assert.Equal(new[] { "3000 bar", "355", "702", "12.35 Ns", "8.10 Ns", "4.20 Ns", "1234 N", "3.5 m/s" },
            rows.Select(x => x.Value));
        Assert.Equal(ResultKind.Velocity, rows[^1].Kind);
    }

    [Fact]
    public void Summary_RecoilValues_DashWithoutGunWeight()
    {
        var rows = ResultView.Summary(new Result { MaxPressure = 3000 }, UnitSet.Metric,
            "Impulse\nImpulseProjectile\nImpulsePropellant\nRecoilForce\nRecoilVelocity");
        Assert.All(rows, x => Assert.Equal("-", x.Value));
    }

    [SampleFact]
    public void Summary_BlankLists_IsTheDefault()
    {
        var r = Outcome(Samples.First).Main;
        Assert.Equal(ResultView.Summary(r, UnitSet.Metric), ResultView.Summary(r, UnitSet.Metric, " \n"));
    }

    /// <summary>GRT colors label and value alike: pressure red, velocity violet, energy teal, time yellow.</summary>
    [SampleFact]
    public void Summary_ColoredByKind()
    {
        var kinds = ResultView.Summary(Outcome(Samples.First).Main, UnitSet.Metric).Select(x => x.Kind);
        ResultKind P = ResultKind.Pressure, E = ResultKind.Energy, V = ResultKind.Velocity, T = ResultKind.Time, N = ResultKind.Plain;
        Assert.Equal(new[] { P, P, E, V, T, T, T, V, N, E, N, N, N, E }, kinds);
    }

    [SampleFact]
    public void Summary_Imperial_UsesPsiAndFps()
    {
        var r = Outcome(Samples.First).Main;
        var rows = ResultView.Summary(r, UnitSet.Imperial).ToDictionary(x => x.Label, x => x.Value);
        Assert.EndsWith(" psi", rows[Strings.Get("Result_MaxPressure")]);
        Assert.EndsWith(" ft/s", rows[Strings.Get("Result_MuzzleVelocity")]);
        Assert.EndsWith(" ft-lb", rows[Strings.Get("Result_MuzzleEnergy")]);
    }

    [Fact]
    public void InvalidData_ShowsMessagesNotNumbers()
    {
        var r = new Result { invalidData = true, PropellantChargeTooHigh = true, MaxPressure = 1234 };
        Assert.False(ResultView.HasNumbers(r));
        Assert.Empty(ResultView.Summary(r, UnitSet.Metric));
        Assert.Contains(Strings.Get("Flag_invalidData"), ResultView.Messages(r));
        Assert.Contains(Strings.Get("Flag_PropellantChargeTooHigh"), ResultView.Messages(r));
    }

    [Fact]
    public void Warnings_KeepNumbers()
    {
        var r = new Result { PropellantChargeTooHigh = true, BurnoutInBarrel = true, MaxPressure = 1234 };
        Assert.True(ResultView.HasNumbers(r));
        Assert.NotEmpty(ResultView.Summary(r, UnitSet.Metric));
        Assert.Equal(new[] { Strings.Get("Flag_PropellantChargeTooHigh") }, ResultView.Messages(r));
    }

    /// <summary>GRT's inspector note (gdepthc &lt; Dbul/3), in GRT's words, after the result's own messages.</summary>
    [Fact]
    public void GuidedSeatingDepthTooSmall_WarnsInGmpsWords()
    {
        var r = new Result { GuidedSeatingDepthTooSmall = true, BurnoutInBarrel = true, MaxPressure = 1234 };
        Assert.Equal(new[] { "The bullet sits too shallow in the case to be guided!" }, ResultView.Messages(r));
        r.invalidData = true;
        Assert.Equal(new[] { Strings.Get("Flag_invalidData"), "The bullet sits too shallow in the case to be guided!" }, ResultView.Messages(r));
    }

    /// <summary>GRT's other notes on a valid result, in GMP's words: friction with the errors, the rest after the
    /// burnout line, both load-ratio notes as GRT shows them; the numbers stay.</summary>
    [Fact]
    public void GrtNotes_InGmpsWords_KeepNumbers()
    {
        var r = new Result { MaxPressure = 1234, FrictionTooLow = true, PoorBurn = true, CompressedCharge = true,
            ImpossibleFill = true, ShotShell = true, GuidedSeatingDepthTooSmall = true };
        Assert.True(ResultView.HasNumbers(r));
        Assert.Equal(new[] { "Flag_FrictionTooLow", "Flag_NoBurnoutInBarrel", "Flag_PoorBurn", "Flag_CompressedCharge",
            "Flag_ImpossibleFill", "Flag_ShotShell", "Flag_GuidedSeatingDepthTooSmall" }.Select(Strings.Get), ResultView.Messages(r));
        Assert.Equal("Compressed charge: the load ratio is over 103 %.", Strings.Get("Flag_CompressedCharge"));
    }

    [Fact]
    public void PressureUnderTheMax_NoWarning_EvenThroughPressureMax()
    {
        var r = new Result { MaxPressure = 3757, ThruPressureMax = true, BurnoutInBarrel = true };
        Assert.Empty(ResultView.Messages(r, maxAllowedPressure: 4400));
    }

    [Fact]
    public void PressureOverTheMax_Warns_AndKeepsNumbers()
    {
        var r = new Result { MaxPressure = 3757, BurnoutInBarrel = true };
        Assert.Equal(new[] { Strings.Get("Flag_PressureOverMax") }, ResultView.Messages(r, maxAllowedPressure: 3500));
        Assert.True(ResultView.HasNumbers(r));
    }

    [Fact]
    public void PressureAboveNinetyPercentOfTheMax_WarnsNearMax()   // GRT: Pmax > 0.9 · pMaxZul (InnerBallistikData.JSONResult)
    {
        var r = new Result { MaxPressure = 3200, BurnoutInBarrel = true };
        Assert.Equal(new[] { Strings.Get("Flag_PressureNearMax") }, ResultView.Messages(r, maxAllowedPressure: 3500));
    }

    [Fact]
    public void PressureAtNinetyPercent_NoWarning() =>
        Assert.Empty(ResultView.Messages(new Result { MaxPressure = 3150, BurnoutInBarrel = true }, maxAllowedPressure: 3500));

    [Fact]
    public void PressureEqualToTheMax_IsOverpressure() =>   // GRT tests Pmax < pMaxZul for the near branch
        Assert.Equal(new[] { Strings.Get("Flag_PressureOverMax") },
            ResultView.Messages(new Result { MaxPressure = 3500, BurnoutInBarrel = true }, maxAllowedPressure: 3500));

    [Fact]
    public void NoMaxAllowedPressure_NoWarning() =>
        Assert.Empty(ResultView.Messages(new Result { MaxPressure = 3757, BurnoutInBarrel = true }, maxAllowedPressure: 0));

    [SampleFact]
    public void Ladder_OneRowPerStep_AndTheLoad()
    {
        var o = Outcome(Samples.Load(Samples.Ladder));
        Assert.NotEmpty(o.Steps);
        var rows = ResultView.Ladder(o, UnitSet.Imperial);
        Assert.Equal(o.Steps.Count + 1, rows.Count);
        Assert.Equal(o.Steps.Select(s => (s.Index + 1).ToString()).Order(), rows.Where(r => !r.IsLoad).Select(r => r.Step).Order());
        Assert.False(rows[0].IsLoad);
        Assert.Matches(@"^\d+\.\d\d gr$", rows[0].Charge);   // GRT: 45.10, not 45.1
        Assert.EndsWith(" psi", rows[0].MaxPressure);
        Assert.Matches(@"^\d+\.\d %$", rows[0].LoadRatio);
        var load = Assert.Single(rows, r => r.IsLoad);
        Assert.Equal(Strings.Get("Ladder_Load"), load.Step);
        Assert.Equal(ResultView.Charge(o.MainChargeKg, UnitSet.Imperial), load.Charge);
        Assert.Equal((o.Main.LoadRatio * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " %", load.LoadRatio);
    }

    /// <summary>GRT's strip reads from the smallest charge to the largest (39.50 … 45.50 grain), the load in
    /// its place; ours ran in step order (largest first) with the load tacked on.</summary>
    [Fact]
    public void Ladder_RunsFromSmallestToLargestCharge_LoadInItsPlace()
    {
        static LadderStep Step(int i, double kg) => new(i, kg, new Result { MaxPressure = 3000, BurnoutInBarrel = true });
        var o = new ComputeOutcome(new Result { MaxPressure = 3000, BurnoutInBarrel = true },
            [Step(0, 0.004), Step(1, 0.002)], MaxAllowedPressure: 3500, MainChargeKg: 0.003);
        Assert.Equal(new[] { "2", Strings.Get("Ladder_Load"), "1" }, ResultView.Ladder(o, UnitSet.Metric).Select(r => r.Step));
    }

    /// <summary>Run names what a box selects: the step's index, or -1 for the load. Amount is the charge without its unit.</summary>
    [SampleFact]
    public void Ladder_RowsNameTheirRun()
    {
        var o = Outcome(Samples.Load(Samples.Ladder));
        var rows = ResultView.Ladder(o, UnitSet.Imperial);
        Assert.Equal(-1, rows.Single(r => r.IsLoad).Run);
        foreach (var s in o.Steps)
            Assert.Equal(ResultView.Charge(s.ChargeKg, UnitSet.Imperial), rows.Single(r => r.Run == s.Index).Charge);
        Assert.Equal(rows[0].Charge.Split(' ')[0], rows[0].Amount);
    }

    [SampleFact]
    public void Ladder_Sample_Ascends_LoadLast()
    {
        var rows = ResultView.Ladder(Outcome(Samples.Load(Samples.Ladder)), UnitSet.Metric);
        var kg = rows.Select(r => double.Parse(r.Charge.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(kg.Order(), kg);
        Assert.True(rows[^1].IsLoad);
    }

    [SampleFact]
    public void Ladder_ChargeInGrams_HasThreeDecimals() =>   // 0.4 gr steps are 0.026 g apart
        Assert.Matches(@"^\d+\.\d{3} g$", ResultView.Ladder(Outcome(Samples.Load(Samples.Ladder)), UnitSet.Metric)[0].Charge);

    [Fact]
    public void Ladder_FlagsRowsNearOrOverTheMax()
    {
        static LadderStep Step(int i, double p) => new(i, 0.003, new Result { MaxPressure = p, BurnoutInBarrel = true });
        var o = new ComputeOutcome(new Result { MaxPressure = 5000, BurnoutInBarrel = true },
            [Step(0, 3200), Step(1, 3150), Step(2, 3000)], MaxAllowedPressure: 3500, MainChargeKg: 0.003);
        Assert.Equal(new[] { true, false, false, true }, ResultView.Ladder(o, UnitSet.Metric).Select(r => r.Warn));
    }

    [Fact]
    public void Ladder_InvalidStep_SaysSoInTheBox_NoPressureMark()   // GRT's triangle means Pmax > 0.9·max, nothing else
    {
        var o = new ComputeOutcome(new Result { MaxPressure = 3000, BurnoutInBarrel = true },
            [new LadderStep(0, 0.003, new Result { invalidData = true })], MaxAllowedPressure: 3500, MainChargeKg: 0.003);
        var step = ResultView.Ladder(o, UnitSet.Metric)[0];
        Assert.Equal(Strings.Get("Ladder_Invalid"), step.LoadRatio);
        Assert.False(step.Warn);
        Assert.False(step.Hazard);
        Assert.Equal(Strings.Get("Ladder_Invalid"), step.Tip);
    }

    [SampleFact]
    public void Ladder_Tip_HasTheStepsResults()   // the strip shows charge and ratio; the rest is on hover
    {
        var row = ResultView.Ladder(Outcome(Samples.Load(Samples.Ladder)), UnitSet.Metric)[0];
        Assert.Contains($"{Strings.Get("Result_MaxPressure")}: {row.MaxPressure}", row.Tip);
        Assert.Contains($"{Strings.Get("Result_MuzzleVelocity")}: {row.MuzzleVelocity}", row.Tip);
        Assert.Contains($"{Strings.Get("Result_MuzzleEnergy")}: {row.MuzzleEnergy}", row.Tip);
        Assert.Contains($"{Strings.Get("Result_Burnt")}: {row.Burnt}", row.Tip);
    }

    [SampleFact]
    public void Ladder_Off_IsEmpty() => Assert.Empty(ResultView.Ladder(Outcome(Samples.First), UnitSet.Metric));
}
