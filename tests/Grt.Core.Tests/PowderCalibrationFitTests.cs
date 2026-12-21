// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>The automatic fit: a bounded
/// Nelder–Mead search on Ba, a0 (and z1, z2 with pressure data) for the smallest offsets.</summary>
public class PowderCalibrationFitTests
{
    static readonly Settings S = new() { HalfNodes = true };

    static XDocument Load006() => XDocument.Load(Repo.Load("006 "));

    static double Mc(XDocument load) => GrtLoad.Parse(load).P.mc;

    /// <summary>Load 006 with one Measurement tab: each charge shot once with the velocity and pressure
    /// <paramref name="model"/> predicts (pressure left out when <paramref name="pressure"/> is false).</summary>
    static CalibrationFile Measured(XDocument load, PowderModel model, double[] chargesKg, bool pressure)
    {
        var sim = model.ApplyTo(load);
        var copy = new XDocument(load);
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        int i = 0;
        foreach (var kg in chargesKg)
        {
            var r = LadderDriver.RunAt(sim, S, kg);
            tab.Add(new XElement("charge", new XAttribute("name", $"C{++i}"),
                new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", r.MuzzleVelocity.ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("pressure", (pressure ? r.MaxPressure : 0).ToString("R", CultureInfo.InvariantCulture)))));
        }
        copy.Descendants("appendix").Single().Add(tab);
        return PowderCalibration.Of("test.grtload", copy);
    }

    static double[] Charges(XDocument load) { var mc = Mc(load); return [mc * 0.96, mc, mc * 1.03]; }

    static PowderModel Off(PowderModel a) => a.With("Ba", a.Get("Ba") * 1.15).With("a0", a.Get("a0") + 0.05);

    [SampleFact]
    public void Fit_RecoversKnownModel()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var f = Measured(load, a, Charges(load), pressure: false);
        // Speeds alone cannot tell Ba from k (both raise speed), so k is locked to recover Ba.
        var fit = PowderCalibrationFit.Run(Off(a), [f], S, new FitOptions(Locked: new HashSet<string> { "k" }), null, default);
        Assert.False(fit.Aborted);
        Assert.InRange(fit.Model.Get("Ba") / a.Get("Ba"), 0.99, 1.01);
        Assert.True(Math.Abs(fit.Offsets.Vmax!.Average) < 0.002, $"{fit.Offsets.Vmax.Average}");
        Assert.InRange(fit.Runs, 1, 400);
    }

    [SampleFact]
    public void Fit_WithPressure_LowersTheScore()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var f = Measured(load, a, Charges(load), pressure: true);
        var start = Off(a);
        var before = PowderCalibrationFit.Score(PowderCalibration.Compute(start, [f], S), start, start, 0.5);
        var fit = PowderCalibrationFit.Run(start, [f], S, new FitOptions(MaxRuns: 150), null, default);
        Assert.True(fit.Score < before / 10, $"{fit.Score} vs {before}");
        Assert.NotNull(fit.Offsets.Pmax);
    }

    [SampleFact]
    public void Fit_WithoutPressure_LeavesZ1Z2()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var start = Off(a);
        var fit = PowderCalibrationFit.Run(start, [Measured(load, a, Charges(load), false)], S,
            new FitOptions(MaxRuns: 40), null, default);
        Assert.Equal(start.Get("z1"), fit.Model.Get("z1"));
        Assert.Equal(start.Get("z2"), fit.Model.Get("z2"));
        Assert.NotEqual(start.Get("Ba"), fit.Model.Get("Ba"));
    }

    [SampleFact]
    public void Fit_LockedParam_Unchanged()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var start = Off(a);
        var fit = PowderCalibrationFit.Run(start, [Measured(load, a, Charges(load), true)], S,
            new FitOptions(Locked: new HashSet<string> { "Ba" }, MaxRuns: 40), null, default);
        Assert.Equal(start.Get("Ba"), fit.Model.Get("Ba"));
        Assert.NotEqual(start.Get("a0"), fit.Model.Get("a0"));
    }

    [SampleFact]
    public void Fit_MovesK_ChargesVelocityOnly()
    {
        // k is fitted with Ba, a0, z1, z2, like the OBT tool's k + Ba calibration.
        var load = Load006();
        var a = PowderModel.From(load);
        var start = a.With("k", a.Get("k") * 0.97);
        var fit = PowderCalibrationFit.Run(start, [Measured(load, a, Charges(load), false)], S,
            new FitOptions(Locked: new HashSet<string> { "Ba", "a0" }, MaxRuns: 60), null, default);
        Assert.NotEqual(start.Get("k"), fit.Model.Get("k"));
        Assert.True(Math.Abs(fit.Offsets.Vmax!.Average) < 0.002, $"{fit.Offsets.Vmax.Average}");
    }

    [SampleFact]
    public void Fit_LockedK_Unchanged()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var start = Off(a).With("k", a.Get("k") * 0.97);
        var fit = PowderCalibrationFit.Run(start, [Measured(load, a, Charges(load), true)], S,
            new FitOptions(Locked: new HashSet<string> { "k" }, MaxRuns: 40), null, default);
        Assert.Equal(start.Get("k"), fit.Model.Get("k"));
    }

    [Fact]
    public void Fitted_IsBaA0Z1Z2K() =>
        Assert.Equal(["Ba", "a0", "z1", "z2", "k"], PowderCalibrationFit.Fitted);

    // One arrow press moved k, z1 and z2 full scale, Ba and a0 10x too far; Ba 0.001
    [Theory]
    [InlineData("Ba", 0.001), InlineData("a0", 0.1), InlineData("k", 0.001), InlineData("z1", 0.01), InlineData("z2", 0.01),
     InlineData("Qex", 1), InlineData("pc", 1), InlineData("pcd", 1)]
    public void Step_IsTheArrowKeyStep(string name, double step) =>
        Assert.Equal(step, PowderCalibrationFit.Step(name));

    [Fact]
    public void Step_NullForAValueWithNoRange() => Assert.Null(PowderCalibrationFit.Step("eta"));

    // Qex, pc and pcd get a slider (a range) and a lock box; the fit moves them only when asked
    [SampleFact]
    public void OptIn_QexPcPcd_HaveARange_FittedOnlyWhenAsked()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        foreach (var n in PowderCalibrationFit.OptIn)
            Assert.True(PowderCalibrationFit.Range(n, a) is var (min, max) && min < a.Get(n) && a.Get(n) < max, n);
        var start = a.With("Qex", a.Get("Qex") * 0.97);
        var files = new[] { Measured(load, a, Charges(load), true) };
        var off = PowderCalibrationFit.Run(start, files, S, new FitOptions(MaxRuns: 40), null, default);
        Assert.All(PowderCalibrationFit.OptIn, n => Assert.Equal(start.Get(n), off.Model.Get(n)));
        var on = PowderCalibrationFit.Run(start, files, S,
            new FitOptions(Locked: new HashSet<string> { "pc" }, MaxRuns: 40, Also: new HashSet<string> { "Qex", "pc" }), null, default);
        Assert.NotEqual(start.Get("Qex"), on.Model.Get("Qex"));
        Assert.Equal(start.Get("pc"), on.Model.Get("pc"));     // locked wins over Also
        Assert.Equal(start.Get("pcd"), on.Model.Get("pcd"));   // not asked for
    }

    // His 10-step ladder with one pressure (top charge), all free but pcd. The first Fit stopped after
    // 33 runs with the pressure offset hardly moved; a second Fit went on for 148 runs and brought it near zero.
    [SampleFact]
    public void Fit_SevenFree_OnePressure_DoesNotStopEarly()
    {
        var load = XDocument.Load(Repo.Load("104 "));
        var start = PowderModel.From(load);
        var files = new[] { PowderCalibration.Of("104.grtload", load) };
        var s = S with { Model = InteriorModel.Grt };
        var options = new FitOptions(Locked: new HashSet<string> { "pcd" }, Also: new HashSet<string>(PowderCalibrationFit.OptIn));
        var first = PowderCalibrationFit.Run(start, files, s, options, null, default);
        var before = PowderCalibration.Compute(start, files, s);
        Assert.False(first.Aborted);
        Assert.True(Math.Abs(first.Offsets.Pmax!.Average) < 0.01,
            $"pmax {first.Offsets.Pmax.Average:P2} (start {before.Pmax!.Average:P2}) after {first.Runs} runs");
        // a second Fit from the first one's result finds little more
        var second = PowderCalibrationFit.Run(first.Model, files, s, options, null, default);
        var data = (CalibrationResult r) => PowderCalibrationFit.Score(r, start, start, 0.5);
        Assert.True(data(second.Offsets) > data(first.Offsets) * 0.5,
            $"second fit {data(second.Offsets)} vs first {data(first.Offsets)} ({first.Runs} then {second.Runs} runs)");
    }

    // Pressing Fit again on its result gave a different model each time, most at pressure weight
    // 0.5, where Ba, a0 and z1 trade off along a nearly flat valley. A Fit started on its own result gives it back.
    [SampleTheory]
    [InlineData(0.5, false)]
    [InlineData(0.0, false)]
    [InlineData(2.0, false)]
    [InlineData(0.25, false)]
    [InlineData(1.0, false)]
    [InlineData(0.5, true)]
    [InlineData(0.25, true)]
    public void Fit_AgainOnItsResult_GivesTheSameModel(double weight, bool lowestOff)
    {
        var load = XDocument.Load(Repo.Load("104 "));
        var file = PowderCalibration.Of("104.grtload", load);
        // The lowest charge of the ladder unticked
        var low = file.Charges.Min(c => c.ChargeKg);
        if (lowestOff) file = file with { Charges = file.Charges.Select(c => c.ChargeKg == low ? c with { Off = true } : c).ToList() };
        var files = new[] { file };
        var s = S with { Model = InteriorModel.Grt };
        var start = PowderModel.From(load);
        // the window's defaults: Qex, pc and pcd locked, anchored on the start model
        var options = new FitOptions(weight, new HashSet<string>(PowderCalibrationFit.OptIn),
            Also: new HashSet<string>(PowderCalibrationFit.OptIn), Anchor: start);
        var first = PowderCalibrationFit.Run(start, files, s, options, null, default);
        Assert.True(first.Runs < options.MaxRuns, $"first fit stopped at the run limit ({first.Runs})");
        var second = PowderCalibrationFit.Run(first.Model, files, s, options, null, default);
        foreach (var n in PowderCalibrationFit.Fitted)
            Assert.Equal(first.Model.Get(n), second.Model.Get(n));
        Assert.Equal(first.Score, second.Score);
    }

    [SampleFact]
    public void Clamp_KeepsKInGrtRange()
    {
        var m = PowderModel.From(Load006()).With("k", 2);
        Assert.Equal(1.5, PowderCalibrationFit.Clamp(m).Get("k"));
        Assert.Equal(1.0001, PowderCalibrationFit.Clamp(m.With("k", 0.5)).Get("k"));
    }

    [SampleFact]
    public void Fit_StaysInBounds()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var start = a.With("Ba", 19.9).With("a0", 98.9).With("z1", 0.93).With("z2", 0.995);
        var fit = PowderCalibrationFit.Run(start, [Measured(load, a, Charges(load), true)], S,
            new FitOptions(MaxRuns: 40), null, default);
        var m = fit.Model;
        Assert.InRange(m.Get("Ba"), 0.1, 20);
        Assert.InRange(m.Get("a0"), -0.9, 99);
        Assert.InRange(m.Get("z2"), 0.15, 0.999);
        Assert.InRange(m.Get("z1"), 0.1, Math.Min(0.94, m.Get("z2") - 0.05 + 1e-12));
    }

    // A value that starts on its bound used to stay there: the first step went outward, was clamped back and never
    // moved. The step now goes inward when the outward one would leave the bounds. The shots are made with the value
    // a little inside its bound. (Ba is left out: this load's runs fail at and near both its bounds, 0.1 and 20, so no
    // step there can score better.)
    [SampleTheory]
    [InlineData("k", 1.5, 1.45)]
    [InlineData("a0", -0.9, -0.7)]
    [InlineData("z2", 0.999, 0.95)]
    public void Fit_ValueOnItsBound_MovesAway(string name, double bound, double truth)
    {
        var load = Load006();
        var a = PowderModel.From(load).With(name, truth);
        var f = Measured(load, a, Charges(load), true);
        var start = a.With(name, bound);
        var locked = new HashSet<string>(PowderCalibrationFit.Fitted.Where(n => n != name));
        var fit = PowderCalibrationFit.Run(start, [f], S, new FitOptions(Locked: locked), null, default);
        var startScore = PowderCalibrationFit.Score(PowderCalibration.Compute(start, [f], S), start, start, 0.5);
        Assert.NotEqual(bound, fit.Model.Get(name));
        Assert.True(fit.Score < startScore * 0.5, $"{name}: {fit.Score} vs start {startScore} at {fit.Model.Get(name)}");
    }

    // The fit is deterministic, and fits from different starts on speeds only (k locked) agree closely on Ba.
    [SampleFact]
    public void Fit_FromSeveralStarts_Converges()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var f = Measured(load, a, Charges(load), false);
        var options = new FitOptions(Locked: new HashSet<string> { "k" });
        PowderModel Start(double fb, double da) => a.With("Ba", a.Get("Ba") * fb).With("a0", a.Get("a0") + da);
        var fits = new[] { Start(1.15, 0.05), Start(0.85, -0.05), Start(1.1, 0.2), Start(0.9, 0.1) }
            .Select(st => PowderCalibrationFit.Run(st, [f], S, options, null, default)).ToList();
        foreach (var fit in fits)
            Assert.InRange(fit.Model.Get("Ba") / a.Get("Ba"), 0.999, 1.001);
        var again = PowderCalibrationFit.Run(Start(1.15, 0.05), [f], S, options, null, default);
        Assert.Equal(fits[0].Model.Get("Ba"), again.Model.Get("Ba"));
        Assert.Equal(fits[0].Runs, again.Runs);
    }

    [SampleFact]
    public void Fit_Cancelled_ReturnsBestSoFar()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var start = Off(a);
        var f = Measured(load, a, Charges(load), false);
        var startScore = PowderCalibrationFit.Score(PowderCalibration.Compute(start, [f], S), start, start, 0.5);
        using var cts = new CancellationTokenSource();
        var reports = new List<FitProgress>();
        var progress = new SyncProgress(p => { reports.Add(p); cts.Cancel(); });
        var fit = PowderCalibrationFit.Run(start, [f], S, new FitOptions(), progress, cts.Token);
        Assert.True(fit.Aborted);
        Assert.True(fit.Score <= startScore);
        Assert.Equal(1, fit.Runs);
        Assert.Equal(new FitProgress(1, 2000, startScore), Assert.Single(reports));
    }

    [SampleFact]
    public void Score_FailedRowCostsOne()
    {
        var load = Load006();
        var m = PowderModel.From(load);
        var mc = Mc(load);
        var ok = PowderCalibration.Compute(m, [Measured(load, m, [mc], false)], S);
        var failed = PowderCalibration.Compute(m,
            [PowderCalibration.Of("t.grtload", WithCharge(load, 0.5))], S);
        Assert.True(failed.Rows.Single().Failed);
        Assert.Equal(0, PowderCalibrationFit.Score(ok, m, m, 0.5), 9);
        Assert.Equal(1.0, PowderCalibrationFit.Score(failed, m, m, 0.5), 12);
    }

    // A charge ticked off in the offsets list is still run and shown, but left out of the stats and the fit.
    [SampleFact]
    public void OffCharge_ShownButNotInStatsOrFit()
    {
        var load = Load006();
        var a = PowderModel.From(load);
        var f = Measured(load, a, Charges(load), pressure: false);
        // the third charge measured far off: with it on, the fit is pulled away from the true model
        f = f with { Charges = [f.Charges[0], f.Charges[1], f.Charges[2] with { VelocityMs = f.Charges[2].VelocityMs * 0.9, Off = true }] };
        var r = PowderCalibration.Compute(a, [f], S);
        Assert.Equal(3, r.Rows.Count);
        Assert.True(r.Rows[2].Off);
        Assert.Equal(2, r.Rows[2].ChargeIndex);
        Assert.Equal("test.grtload", r.Rows[2].Path);
        Assert.InRange(r.Rows[2].VmaxDev!.Value, 0.09, 0.11);   // still run
        Assert.Equal(2, r.Vmax!.Count);
        Assert.Equal(0, r.Vmax.Average, 6);
        Assert.Equal(0, PowderCalibrationFit.Score(r, a, a, 0.5), 9);
        var fit = PowderCalibrationFit.Run(Off(a), [f], S, new FitOptions(Locked: new HashSet<string> { "k" }), null, default);
        Assert.InRange(fit.Model.Get("Ba") / a.Get("Ba"), 0.99, 1.01);
        Assert.Equal(3, fit.Offsets.Rows.Count);
    }

    [Fact]
    public void Score_PenalisesDistanceFromStart()
    {
        var empty = new CalibrationResult([], null, null);
        var start = new PowderModel(new XElement("propellant")).With("Ba", 1).With("a0", 0).With("z1", 0.4).With("z2", 0.8);
        Assert.Equal(1e-4, PowderCalibrationFit.Score(empty, start.With("Ba", 1 + 19.9), start, 0.5), 12);
    }

    static XDocument WithCharge(XDocument load, double kg)
    {
        var copy = new XDocument(load);
        copy.Descendants("appendix").Single().Add(new XElement("measurement", new XAttribute("index", 5),
            new XAttribute("title", "M"), new XElement("charge", new XAttribute("name", "Big"),
                new XAttribute("value", kg.ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"), new XAttribute("velocity", "800"),
                    new XAttribute("pressure", "0")))));
        return copy;
    }

    /// <summary>An IProgress that reports on the calling thread (Progress&lt;T&gt; posts to the thread pool).</summary>
    sealed class SyncProgress(Action<FitProgress> on) : IProgress<FitProgress>
    {
        public void Report(FitProgress value) => on(value);
    }
}
