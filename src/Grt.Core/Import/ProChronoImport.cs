// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>ProChrono CSV. A name,&lt;text&gt; row before the first series names the
/// series (else "ProChrono"; the name carries over); a Shot List,Index,velocity header starts one. Shot rows need 9
/// columns and an index &gt; 0: name "Shot #idx", velocity in m/s or ft/s as the user said, note from the other
/// columns. Rows with one field or none are skipped.</summary>
public static class ProChronoImport
{
    public static ImportResult Read(string text, string fileName, bool metric)
    {
        var charges = new List<XElement>();
        XElement? series = null;
        var name = "";
        foreach (var line in ImportText.Lines(text))
        {
            var f = ImportText.Fields(line, ',');
            if (f.Count <= 1) continue;
            if (charges.Count == 0 && ImportText.Is(f[0], "name"))
            {
                name = f[1];
                continue;
            }
            if (f.Count >= 3 && ImportText.Is(f[0], "Shot List") && ImportText.Is(f[1], "Index") && ImportText.Is(f[2], "velocity"))
            {
                series = MeasurementEdit.NewCharge(name.Length > 0 ? name : "ProChrono", "ProChrono", $"ProChrono \"{fileName}\"");
                charges.Add(series);
                continue;
            }
            if (series == null || f.Count < 9 || !ImportText.TryInt(f[1], out var idx) || idx <= 0
                || !ImportText.TryNumber(f[2], ',', out var v)) continue;
            series.Add(MeasurementEdit.NewShot($"Shot #{idx}", metric ? v : v * ImportText.FtToM, Note(f)));
        }
        return new(charges);
    }

    // Date/time, temperature (°F), pressure (Hg), weight (grain), energy (ft/lbs), power factor, note; empty columns left out.
    static string Note(List<string> f)
    {
        string[] parts =
        [
            f[0],
            f[3].Length > 0 ? f[3].Split('F')[0] + " °F" : "",
            f[4].Length > 0 ? f[4].Split(' ')[0] + " Hg" : "",
            f[5].Length > 0 ? f[5] + " grain" : "",
            f[6].Length > 0 ? f[6] + " ft/lbs" : "",
            f[7].Length > 0 ? "PF " + f[7] : "",
            f[8],
        ];
        return string.Join(", ", parts.Where(p => p.Length > 0));
    }
}
