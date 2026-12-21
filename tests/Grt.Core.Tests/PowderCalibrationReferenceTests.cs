// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;
using Xunit;

namespace Grt.Core.Tests;

/// <summary>Powder calibration against Gordon's Specialist GRT (2021.2030-NIGHTLY, on Windows): with the
/// file's own powder, the offsets' predicted values are what GRT's results pane shows at that charge, so the
/// deviations (1 − measured ÷ predicted) match GRT's to 0.1 percentage point.</summary>
public sealed class PowderCalibrationReferenceTests
{
    static readonly Settings S = new();

    [SampleTheory]
    // 30-06 IMR 4166, 53 gr at 13 °C: GRT 859.9 m/s, 3970 bar
    [InlineData("000 30-06", 53.00, 859.9, 3970)]
    // 22 ARC H4350 OBT, 29.5 gr at 21 °C: GRT 856.7 m/s, 3620 bar
    [InlineData("080 ", 29.50, 856.7, 3620)]
    public void Offsets_MatchGrtSpecialist(string file, double grain, double grtMs, double grtBar)
    {
        var f = PowderCalibration.Read(Repo.Load(file));
        var res = PowderCalibration.Compute(PowderModel.From(f.Load), [f], S, TestContext.Current.CancellationToken);
        var rows = res.Rows.Where(r => Math.Abs(r.ChargeKg / Grt.Engine.Units.Grain - grain) < 0.005).ToList();
        Assert.NotEmpty(rows);
        foreach (var r in rows)
        {
            Assert.Equal(grtMs, r.PredictedMs!.Value, 0.15);   // GRT shows one decimal
            Assert.Equal(grtBar, r.PredictedBar!.Value, 0.5);  // and whole bar
            Assert.Equal(1 - r.MeasuredMs / grtMs, r.VmaxDev!.Value, 0.001);
            if (r.MeasuredBar is { } mb) Assert.Equal(1 - mb / grtBar, r.PmaxDev!.Value, 0.001);
        }
    }
}
