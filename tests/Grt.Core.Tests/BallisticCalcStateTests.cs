// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>Extras ▸ Ballistic calculator's saved inputs: defaults, the bad-value check and the session round trip.</summary>
public sealed class BallisticCalcStateTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "grt-ballistic-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void Default_IsInMetresOrYards()
    {
        var m = BallisticCalcState.Default(false);
        Assert.Equal((100.0, 100.0, 100.0, 1000.0), (m.ZeroRangeM, m.RangeStartM, m.RangeStepM, m.RangeMaxM));
        var y = BallisticCalcState.Default(true);
        Assert.Equal(91.44, y.ZeroRangeM, 9);
        Assert.Equal(914.4, y.RangeMaxM, 9);
        Assert.Equal(0.0381, m.SightHeightM, 9);
        Assert.Equal(101325, m.StationPressurePa);
    }

    [Fact]
    public void StationPressure_FromAltitude_IsTheStandardAtmosphere()
    {
        var s = BallisticCalcState.Default(false) with { UseAltitude = true, AltitudeM = 1000 };
        Assert.Equal(89875, s.StationPressurePa, 0);
    }

    [Fact]
    public void Checked_ReplacesBadValuesOnly()
    {
        var d = BallisticCalcState.Default(false);
        var bad = d with { ZeroRangeM = double.NaN, RangeStepM = 0, HumidityPct = 150, LatitudeDeg = 95, TemperatureC = 30, Coriolis = true };
        var s = bad.Checked(d);
        Assert.Equal(d with { TemperatureC = 30, Coriolis = true }, s);
    }

    [Fact]
    public void LastOpen_RoundTripsTheState_AndAnOldFileHasNone()
    {
        var state = BallisticCalcState.Default(true) with { WindSpeedMs = 4.5, WindClock = false, Coriolis = true, LatitudeDeg = 45.5 };
        LastOpen.Write(_file, new LastOpen(["/a.grtload"], 0, Ballistic: state));
        Assert.Equal(state, LastOpen.Read(_file).Ballistic);

        File.WriteAllText(_file, """{"Paths":["/a.grtload"],"OnTop":0}""");
        Assert.Null(LastOpen.Read(_file).Ballistic);

        File.WriteAllText(_file, """{"Paths":["/a.grtload"],"OnTop":0,"Ballistic":"bad","FindText":"x"}""");
        var read = LastOpen.Read(_file);
        Assert.Null(read.Ballistic);
        Assert.Equal("x", read.FindText);
    }
}
