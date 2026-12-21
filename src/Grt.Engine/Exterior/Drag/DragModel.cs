// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>A drag model returns the deceleration magnitude (m/s²) opposing air-relative motion.</summary>
public interface IDragModel
{
    double Retardation(double speed, Atmosphere atmosphere);
}

/// <summary>Bullet-specific drag from a measured Cd-vs-Mach curve (e.g. Doppler data).</summary>
/// <remarks>Not wired into GMP yet (tests only), so internal until a feature uses it.</remarks>
internal sealed class CustomDragCurve : IDragModel
{
    private readonly double[] _machs;
    private readonly double[] _cds;
    private readonly double _area;

    public double MassKg { get; }
    public double DiameterM { get; }

    /// <param name="points">(mach, cd) pairs; sorted ascending by mach.</param>
    public CustomDragCurve(IEnumerable<(double Mach, double Cd)> points, double massKg, double diameterM)
    {
        var sorted = points.OrderBy(p => p.Mach).ToArray();
        if (sorted.Length == 0) throw new ArgumentException("drag curve needs at least one point", nameof(points));
        if (!(massKg > 0.0)) throw new ArgumentOutOfRangeException(nameof(massKg), massKg, $"massKg must be > 0, was {massKg}");
        if (!(diameterM > 0.0)) throw new ArgumentOutOfRangeException(nameof(diameterM), diameterM, $"diameterM must be > 0, was {diameterM}");
        MassKg = massKg;
        DiameterM = diameterM;
        _area = System.Math.PI * diameterM * diameterM / 4.0;
        _machs = sorted.Select(p => p.Mach).ToArray();
        _cds = sorted.Select(p => p.Cd).ToArray();
    }

    public double Cd(double mach) => Interpolation.Interpolate(_machs, _cds, mach);

    public double Retardation(double speed, Atmosphere atmosphere)
    {
        double mach = speed / atmosphere.SpeedOfSound;
        return 0.5 * atmosphere.Density * speed * speed * Cd(mach) * _area / MassKg;
    }
}
