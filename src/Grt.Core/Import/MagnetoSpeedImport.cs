// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>MagnetoSpeed CSV: every line with exactly 4 fields series;shot;velocity;unit
/// (';', else ','), series and shot &gt; 0, velocity &gt; 0, a unit. A new series starts whenever the series number
/// changes. ft/s, ft/sec and fps are converted; any other unit is stored as it is. The shot number is not stored.</summary>
public static class MagnetoSpeedImport
{
    public static ImportResult Read(string text, string fileName)
    {
        var charges = new List<XElement>();
        XElement? series = null;
        var number = 0;
        foreach (var line in ImportText.Lines(text))
        {
            var sep = ';';
            var f = ImportText.Fields(line, sep);
            if (f.Count != 4) f = ImportText.Fields(line, sep = ',');
            if (f.Count != 4) continue;
            if (!ImportText.TryInt(f[0], out var s) || s <= 0 || !ImportText.TryInt(f[1], out var shot) || shot <= 0
                || !ImportText.TryNumber(f[2], sep, out var v) || v <= 0 || f[3].Length == 0) continue;
            if (series == null || s != number)
            {
                number = s;
                series = MeasurementEdit.NewCharge($"Series {s}", "MagnetoSpeed", $"MagnetoSpeed \"{fileName}\"");
                charges.Add(series);
            }
            series.Add(MeasurementEdit.NewShot("", ImportText.Ms(v, f[3]), ""));
        }
        return new(charges);
    }
}
