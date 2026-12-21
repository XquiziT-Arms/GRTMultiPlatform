// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
// Ported from the author's own MIT-licensed strelok ballistics-core.

using System.Globalization;

namespace Grt.Engine.Exterior;

/// <summary>Cd-vs-Mach reference table.</summary>
public sealed class DragTable
{
    private readonly double[] _machs;
    private readonly double[] _cds;

    internal DragTable(double[] machs, double[] cds)
    {
        _machs = machs;
        _cds = cds;
    }

    public double Cd(double mach) => Interpolation.Interpolate(_machs, _cds, mach);

    /// <summary>Parses <c>mach,cd</c> CSV text (header and # lines skipped), sorted by mach.</summary>
    public static DragTable Parse(string csv, string source = "csv")
    {
        var rows = new List<(double Mach, double Cd)>();
        foreach (var raw in csv.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("mach", StringComparison.OrdinalIgnoreCase) || line.StartsWith('#')) continue;
            var parts = line.Split(',').Select(p => p.Trim()).ToArray();
            if (parts.Length < 2) throw new ArgumentException($"malformed line in {source}: '{line}'", nameof(csv));
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double m) ||
                !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double cd))
                throw new ArgumentException($"malformed line in {source}: '{line}'", nameof(csv));
            rows.Add((m, cd));
        }
        var sorted = rows.OrderBy(r => r.Mach).ToArray();
        if (sorted.Length == 0) throw new ArgumentException($"empty drag table: {source}", nameof(csv));
        return new DragTable(sorted.Select(r => r.Mach).ToArray(), sorted.Select(r => r.Cd).ToArray());
    }
}
