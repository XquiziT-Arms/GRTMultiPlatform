// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>GRT's bore shapes, in its dropdown's order: field/groove profile, "Vielrund" (rounded), "Vieleck" (many-sided).</summary>
public enum BoreShape { Standard, PolygonalRound, PolygonalSided }

/// <summary>Aeff and the three read-only values the assistant shows.</summary>
public sealed record BoreResult(double Aeff, double LandWidth, double GrooveAngleDeg, double LandHeight);

/// <summary>GRT's "Assist - eff. cross section" calculation (AssistAeffWin, function). Lengths in any one unit, Aeff in
/// that unit squared. No validation: the caller checks the inputs.</summary>
public static class BoreArea
{
    /// <param name="z">Grooves diameter</param><param name="f">Lands diameter</param>
    /// <param name="b">Width of the grooves</param><param name="n">Number of grooves</param>
    public static BoreResult Compute(BoreShape shape, double z, double f, double b, double n)
    {
        double landWidth = n > 0 ? (Math.PI * f - n * b) / n : 0;
        double angleDeg = b / (Math.PI * f) * 360;
        double landHeight = (z - f) / 2;
        double az = Math.PI / 4 * z * z, af = Math.PI / 4 * f * f;
        double aeff = shape switch
        {
            BoreShape.Standard => af + n * (angleDeg / 360) * (az - af),
            BoreShape.PolygonalRound => az - n * (Math.PI * (landWidth / 2) * ((z - f) / 1.5 / 2)) / 2,
            _ => n > 0 ? z / 2 * (z / 2) * n * Math.Sin(2 * Math.PI / n) / 2 : 0,
        };
        return new BoreResult(aeff, landWidth, angleDeg, landHeight);
    }
}
