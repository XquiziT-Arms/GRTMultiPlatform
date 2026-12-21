// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>File ▸ Export simulation results as..'s settings (GRT's ExportResultsWinConfig): the ticked result values
/// (GRT's keys), the four spec sections, the whole ladder or the load only, the format (xml, json, csv, ods), the
/// curves and their resolution (0 &lt; r ≤ 1, 1 = every point).</summary>
public sealed record ExportResultsConfig(
    IReadOnlyList<string> ResultValues, bool CaliberSpec, bool GunSpec, bool ProjectileSpec, bool PropellantSpec,
    bool Ladder, string Format, bool Curves, double Resolution)
{
    /// <summary>GRT's result keys in the order its JSONResult writes them (PeakSpecPressure never reaches a UI export).</summary>
    public static readonly IReadOnlyList<string> ResultKeys =
    [
        "PeakPressure", "MuzzlePressure", "MuzzleEnergy", "MuzzleVelocity", "BarrelTime", "BulletLeadTime",
        "OptimalBarrelTime", "OptimalBarrelTimeNode", "LoadRatio", "BurnRatio", "BurnEfficiency", "IPSCFactor",
        "MIPFactor", "Impulse", "ImpulseProjectile", "ImpulsePropellant", "OutflowVelocity", "RecoilForce",
        "RecoilVelocity", "RecoilEnergy",
    ];

    public static readonly IReadOnlyList<string> Formats = ["xml", "json", "csv", "ods"];

    /// <summary>Everything ticked, the load only, XML, curves at full resolution.</summary>
    public static readonly ExportResultsConfig Default = new(ResultKeys, true, true, true, true, false, "xml", true, 1);

    /// <summary>The config with unknown keys and formats dropped and the resolution kept in (0, 1]; null → Default.</summary>
    public static ExportResultsConfig Valid(ExportResultsConfig? c)
    {
        if (c == null) return Default;
        var keys = ResultKeys.Where(k => c.ResultValues?.Contains(k, StringComparer.OrdinalIgnoreCase) == true).ToList();
        var format = Formats.Contains(c.Format) ? c.Format : Default.Format;
        var r = double.IsFinite(c.Resolution) && c.Resolution > 0 ? Math.Min(c.Resolution, 1) : 1;
        return c with { ResultValues = keys, Format = format, Resolution = r };
    }
}
