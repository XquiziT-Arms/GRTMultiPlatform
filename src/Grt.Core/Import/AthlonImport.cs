// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>Athlon Rangecraft .xlsx, in the app's language: a profile block, the session title, its
/// label|value rows, then the shot table. The header is "&lt;shot&gt; #" | "&lt;speed&gt; (&lt;unit&gt)" | …, found by its
/// shape, not its words (column 0 exactly "#" is Garmin Xero's); FPS is converted, M/S and MPS stored as they are, any
/// other unit refuses the sheet (<see cref="ImportResult.UnknownUnit"/>). Columns as Garmin Xero's: 0 shot, 1 speed,
/// 5 time, 6 clean bore, 7 cold bore, 8 note. One group per sheet with shots, named after the title's first line (the one-cell
/// row above the label|value rows, not a weather row ending in ':'), else the file without its extension. Shot rows (whole shot number &gt; 0,
/// speed &gt; 0) run until the first other row: name "Shot #n", note as Garmin Xero's. The group note names the file, then
/// the values above the projectile weight (date and time, English only), the weight and the session notes (the last
/// label|value row); the averages are left out.</summary>
public static partial class AthlonImport
{
    const string Source = "Athlon Rangecraft";

    public static ImportResult ReadXlsx(Stream stream, string fileName) => ReadSheets(XlsxSheets.Read(stream), fileName);

    public static ImportResult ReadSheets(IReadOnlyList<XlsxSheet> sheets, string fileName)
    {
        var charges = new List<XElement>();
        string? unknown = null;
        foreach (var sheet in sheets)
        {
            var rows = sheet.Rows.Select(r => r.Select(c => c.Trim()).ToList()).ToList();
            if (Read(rows, fileName, out var u) is { } charge) charges.Add(charge);
            unknown ??= u;
        }
        return new(charges, charges.Count > 0 ? null : unknown);
    }

    static XElement? Read(List<List<string>> rows, string fileName, out string? unknown)
    {
        unknown = null;
        var at = rows.FindIndex(IsHeader);
        if (at < 0) return null;
        var unit = SpeedHeader().Match(rows[at][1]).Groups[1].Value.Trim();
        double factor = unit.ToUpperInvariant() switch { "FPS" => ImportText.FtToM, "M/S" or "MPS" => 1, _ => 0 };
        if (factor == 0)
        {
            unknown = unit;
            return null;
        }

        // The label|value rows above the header (an empty session note leaves its row one cell), then the title above them.
        var start = at > 1 && rows[at - 1].Count == 1 && rows[at - 2].Count == 2 ? at - 1 : at;
        while (start > 0 && rows[start - 1].Count == 2) start--;
        var pairs = rows.GetRange(start, at - start);
        var title = start > 0 && rows[start - 1].Count == 1 && !rows[start - 1][0].EndsWith(':') ? FirstLine(rows[start - 1][0]) : "";
        var charge = MeasurementEdit.NewCharge(title.Length > 0 ? title : Path.GetFileNameWithoutExtension(fileName), Source);
        foreach (var f in rows.Skip(at + 1))
        {
            string Col(int i) => i < f.Count ? f[i] : "";
            if (!(ImportText.TryNumber(f[0], ',', out var n) && n > 0 && n == Math.Floor(n)
                  && ImportText.TryNumber(Col(1), ',', out var v) && v > 0)) break;
            charge.Add(MeasurementEdit.NewShot($"Shot #{n:0}", v * factor, GarminXeroImport.ShotNote(Col(5), Col(6), Col(7), Col(8))));
        }
        if (!charge.Elements("shot").Any()) return null;

        List<string> note = [$"{Source} \"{fileName}\""];
        var weight = pairs.FindIndex(p => p.Count > 1 && p[1].EndsWith(" gr", StringComparison.OrdinalIgnoreCase));
        note.AddRange(pairs.Take(weight + 1).Select(p => p.Count > 1 ? p[1] : ""));   // date, time, weight
        if (pairs.Count > weight + 1 && pairs[^1].Count > 1) note.Add(pairs[^1][1]);   // session notes
        charge.SetAttributeValue("note", MeasurementEdit.Text(string.Join(" – ", note.Where(s => s.Length > 0))));
        return charge;
    }

    // "SHOT #" / "SPARO #" … then "SPEED (FPS)" / "VELOCITÀ (MPS)" …; Garmin Xero's column 0 is "#" alone.
    static bool IsHeader(List<string> f) =>
        f.Count >= 2 && f[0].Length > 1 && f[0].EndsWith('#') && SpeedHeader().IsMatch(f[1]);

    static string FirstLine(string s) => s.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";

    [GeneratedRegex(@"\(([^()]+)\)$")]
    private static partial Regex SpeedHeader();
}
