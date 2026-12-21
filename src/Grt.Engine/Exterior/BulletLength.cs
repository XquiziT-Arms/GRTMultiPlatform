// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

namespace Grt.Engine.Exterior;

/// <summary>Rough bullet length estimate from mass and diameter (equivalent cylinder of ~7.5 g/cm³).</summary>
public static class BulletLength
{
    private const double EffectiveDensityKgM3 = 7_500.0;

    /// <summary>Estimated length, m; 0 for non-positive inputs.</summary>
    public static double EstimateM(double massKg, double diameterM)
    {
        if (massKg <= 0.0 || diameterM <= 0.0) return 0.0;
        double r = diameterM / 2.0;
        double crossSection = System.Math.PI * r * r;
        return massKg / (EffectiveDensityKgM3 * crossSection);
    }
}
