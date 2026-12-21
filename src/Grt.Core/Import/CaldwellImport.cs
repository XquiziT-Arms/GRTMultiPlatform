// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>Caldwell chronograph CSV. A "#",unit row starts a series (fps, ft/s,
/// mps or m/s; any other unit starts none), an AVG row ends it; a row with field 1 &gt; 0 and field 2 &gt; 100 is a shot.
/// Rows with fewer than 3 fields are skipped. A series with no shots is kept, as in GRT.</summary>
public static class CaldwellImport
{
    public static ImportResult Read(string text, string fileName)
    {
        var charges = new List<XElement>();
        XElement? series = null;
        double factor = 1;
        foreach (var line in ImportText.Lines(text))
        {
            var f = ImportText.Fields(line, ',');
            if (f.Count < 3) continue;
            if (f[0] == "#")
            {
                series = null;
                factor = f[1].ToLowerInvariant() switch { "fps" or "ft/s" => ImportText.FtToM, "mps" or "m/s" => 1, _ => 0 };
                if (factor == 0) continue;
                series = MeasurementEdit.NewCharge($"Caldwell {charges.Count + 1}", "Caldwell", $"Caldwell \"{fileName}\"");
                charges.Add(series);
            }
            else if (ImportText.Is(f[0], "AVG")) series = null;
            else if (series != null && ImportText.TryNumber(f[0], ',', out var n) && n > 0
                     && ImportText.TryNumber(f[1], ',', out var v) && v > 100)
                series.Add(MeasurementEdit.NewShot("", v * factor, ""));
        }
        return new(charges);
    }
}
