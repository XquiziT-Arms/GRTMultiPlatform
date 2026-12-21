// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Engine;

/// <summary>GRT's shared geometry helpers. Lengths in m, volumes in m³.</summary>
public static class Geometry
{
    /// <summary>Free case volume with the bullet seated [m³].</summary>
    public static double VbSeated(double casevol, double Dbul, double gdepth, double tdA, double tdB, double th, int tailtype)
    {
        double r = Dbul * 1000 / 2;
        double vin = Math.Max(0, Math.PI * r * r * gdepth * 1000) / 1000;
        double R = Math.Max(tdA, tdB) * 500, q = Math.Min(tdA, tdB) * 500;
        double vfr = Math.Max(0, Math.PI * th * 1000 / 3 * (R * R + R * q + q * q)) / 1000;
        double vcyl = Math.PI * r * r * th * 1000 / 1000;
        double vtail = tailtype switch
        {
            1 => vfr,
            2 => vfr > 0 && vfr < vcyl ? vcyl - vfr : 0,
            _ => 0,
        };
        return 0.9975 * (casevol * 1e6 - vin + vtail) / 1e6;
    }

    /// <summary>GRT's guided seating depth (gdepthc) as its list works it out (editUpdate_gdepthc): the
    /// seating depth, less the tail for a boattail (2) and then at least 0. Not used by the simulation.</summary>
    public static double GuidedSeatingDepth(double gdepth, int tailtype, double tailh) =>
        tailtype == 2 ? Math.Max(gdepth - tailh, 0) : gdepth;

    /// <summary>The guided depth as a percentage of the neck (case length less L2), rounded half away from zero as
    /// Xojo's Round; null when there is no neck (L2 0 or not below the case length), where GRT shows none.</summary>
    public static int? GuidedSeatingDepthPercent(double gdepthc, double caselen, double caselenL2) =>
        caselenL2 > 0 && caselenL2 < caselen
            ? (int)Math.Round(gdepthc / (caselen - caselenL2) * 100, MidpointRounding.AwayFromZero)
            : null;

    /// <summary>GRT's inspector warning (computeMain): the guided depth is under a third of the
    /// projectile's diameter.</summary>
    public static bool GuidedSeatingDepthTooSmall(double gdepthc, double Dbul) => gdepthc < Dbul / 3;

    public static double TwistRate(double D, double L) => D > 0 && L > 0 ? D / L : 0;

    public static double TwistAngle(double D, double L) =>
        D > 0 && L > 0 ? 90 - Math.Atan(L / (Math.PI * D)) * 180 / Math.PI : 0;

    public static double Z2Helper(double z1, double c, double d)
    {
        if (c == 0) c = 0.792;
        if (d == 0) d = 10;
        return z1 + Math.Min(0.99, Math.Max(0, c * (1 - z1) - Shape(3, 1.0, 0.8, z1) / d));
    }

    public static double Shape(int mode, double x, double e, double a) => mode switch
    {
        0 or 4 => Math.Pow(1 + a * x, e),
        1 => Math.Pow(1 - x, e),
        2 or 5 => Math.Pow(1 + a * (1 - x), e),
        3 => Math.Pow(a * x, e),
        _ => 0,
    };
}
