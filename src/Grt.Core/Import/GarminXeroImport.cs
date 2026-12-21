// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>Garmin Xero C1 Pro / C1 / C2 CSV and C2 .xlsx from the ShotView app. Every
/// U+FEFF is dropped (files have one at each end, C1 one per line); C2's U+202F before AM/PM becomes a space. The header is the 9-field #,SPEED (&lt;unit&gt),Δ AVG …
/// in any case, split on ',' (or ';', which also takes a ',' decimal), on the first line or below a session name line; FPS is converted (unless speedsInMs: a session recorded with the
/// Xero on m/s and the app on FPS), M/S and MPS stored as they are, and any other unit refuses the file (<see cref="ImportResult.UnknownUnit"/>), never guessed from the speeds. One
/// group per file, named after the session name line, else the file without its extension. Shot rows (field 1 &gt; 0, speed &gt; 0; "1,118.0" has a thousands
/// comma) run until the "-" separator or the first average row: name "Shot #n" as ProChrono's, note = time, " cold bore" / " clean bore" when set,
/// the shot note. Δ AVG, KE and power factor are left out. The group note names the file, then the Session Note, the
/// Date and a footer other than "All shots included in the calculations"; the averages, projectile weight and energy rows
/// are left out. All shots are imported either way. A file with no shots gives no group.</summary>
public static partial class GarminXeroImport
{
    const string AllIncluded = "All shots included in the calculations";

    sealed record Header(double Factor, string Unit);   // Factor 0: a unit we cannot read

    /// <summary>The first non-empty line is a Garmin Xero header with a unit we can read (FPS, M/S or MPS).</summary>
    public static bool Detect(string text) => Start(Rows(text, out _)) is { H.Factor: > 0 };

    public static ImportResult Read(string text, string fileName, bool speedsInMs = false) =>
        Read(Rows(text, out var sep), sep, fileName, speedsInMs);

    /// <summary>A C2 .xlsx: each sheet holds a CSV's cells (no "-" line before the averages); one group per sheet with
    /// shots, in tab order. A unit we cannot read is reported when no sheet gave a group.</summary>
    public static ImportResult ReadXlsx(Stream stream, string fileName, bool speedsInMs = false) =>
        ReadSheets(XlsxSheets.Read(stream), fileName, speedsInMs);

    /// <summary>A C1 .xls: as <see cref="ReadXlsx"/> (its sheets keep the CSV's "-" lines). Throws InvalidDataException
    /// when the workbook is damaged.</summary>
    public static ImportResult ReadXls(Stream stream, string fileName, bool speedsInMs = false) =>
        ReadSheets(XlsSheets.Read(stream), fileName, speedsInMs);

    static ImportResult ReadSheets(IReadOnlyList<XlsxSheet> sheets, string fileName, bool speedsInMs)
    {
        var charges = new List<XElement>();
        string? unknown = null;
        var fps = false;
        // A shared string is one instance in every cell that shows it: clean it once, or one long string repeated in
        // many cells makes a copy per cell.
        var cleaned = new Dictionary<string, string>(ReferenceEqualityComparer.Instance);
        string CleanOnce(string c) => cleaned.TryGetValue(c, out var t) ? t : cleaned[c] = Clean(c).Trim();
        foreach (var sheet in sheets)
        {
            var result = Read(sheet.Rows.Select(r => r.Select(CleanOnce).ToList()).ToList(), ',', fileName, speedsInMs);
            charges.AddRange(result.Charges);
            unknown ??= result.UnknownUnit;
            fps |= result.LabelledFps;
        }
        return new(charges, charges.Count > 0 ? null : unknown, fps);
    }

    static ImportResult Read(List<List<string>> rows, char sep, string fileName, bool speedsInMs)
    {
        if (Start(rows) is not var (h, at, session)) return new([]);
        if (h.Factor == 0) return new([], h.Unit);
        var fps = h.Factor != 1;
        var factor = fps && speedsInMs ? 1 : h.Factor;

        var name = session.Length > 0 ? session : Path.GetFileNameWithoutExtension(fileName);
        var charge = MeasurementEdit.NewCharge(name, "Garmin Xero");
        List<string> note = [$"Garmin Xero \"{fileName}\""];
        var shots = true;
        foreach (var f in rows.Skip(at + 1))
        {
            string Col(int i) => i < f.Count ? f[i] : "";
            if (shots && ImportText.TryInt(f[0], out var n) && n > 0 && Number(Col(1), sep, out var v) && v > 0)
                charge.Add(MeasurementEdit.NewShot($"Shot #{n}", v * factor, ShotNote(Col(5), Col(6), Col(7), Col(8))));
            else if (shots && !Summary().IsMatch(f[0]) && f[0] != "-") continue;
            else
            {
                shots = false;
                if (ImportText.Is(f[0], "Session Note") || ImportText.Is(f[0], "Date")) note.Add(Col(1));
                else if (!(f[0] == "-" || Summary().IsMatch(f[0]) || ImportText.Is(f[0], AllIncluded))) note.Add(f[0]);
            }
        }
        if (!charge.Elements("shot").Any()) return new([]);
        charge.SetAttributeValue("note", MeasurementEdit.Text(string.Join(" – ", note.Where(s => s.Length > 0))));
        return new([charge], LabelledFps: fps);
    }

    // The header, its row index and the session name row above it ("" when the header is the first row).
    static (Header H, int At, string Session)? Start(List<List<string>> rows)
    {
        if (rows.Count > 0 && HeaderOf(rows[0]) is { } h0) return (h0, 0, "");
        if (rows.Count > 1 && HeaderOf(rows[1]) is { } h1) return (h1, 1, rows[0][0]);
        return null;
    }

    // CSV lines split on the header's separator: ';' when the first or second line has 9 ';' fields, else ','.
    static List<List<string>> Rows(string text, out char sep)
    {
        var lines = ImportText.Lines(Clean(text)).ToList();
        sep = lines.Take(2).Any(l => ImportText.Fields(l, ';').Count == 9) ? ';' : ',';
        var s = sep;
        return lines.Select(l => ImportText.Fields(l, s)).ToList();
    }

    // C2 writes a narrow no-break space before AM/PM ("3:21\u202FPM"); notes keep a plain one.
    static string Clean(string text) => text.Replace("\ufeff", "").Replace('\u202F', ' ');

    static Header? HeaderOf(List<string> f)
    {
        if (f.Count != 9 || f[0] != "#" || SpeedHeader().Match(f[1]) is not { Success: true } m
            || !(f[2].StartsWith('Δ') || f[2].StartsWith('D') || f[2].StartsWith('d'))
            || !f[2].Contains("AVG", StringComparison.OrdinalIgnoreCase)) return null;
        var unit = m.Groups[1].Value.Trim();
        return new(unit.ToUpperInvariant() switch { "FPS" => ImportText.FtToM, "M/S" or "MPS" => 1, _ => 0 }, unit);
    }

    // A ',' decimal in a ',' file can only come quoted ("2835,8"); a ';' file takes it in TryNumber.
    // C1 writes speeds over 999 quoted with a thousands comma ("1,118.0").
    static bool Number(string s, char sep, out double v) =>
        ImportText.TryNumber(sep == ',' && Thousands().IsMatch(s) ? s.Replace(",", "")
            : sep == ',' && CommaDecimal().IsMatch(s) ? s.Replace(',', '.') : s, sep, out v);

    internal static string ShotNote(string time, string cleanBore, string coldBore, string note) =>
        string.Join(" ", new[] { time, coldBore.Length > 0 ? "cold bore" : "", cleanBore.Length > 0 ? "clean bore" : "", note }
            .Where(p => p.Length > 0));

    [GeneratedRegex(@"^SPEED \((.+)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex SpeedHeader();

    [GeneratedRegex(@"^-?\d+,\d+$")]
    private static partial Regex CommaDecimal();

    [GeneratedRegex(@"^-?\d{1,3}(,\d{3})+\.\d+$")]
    private static partial Regex Thousands();

    // AVERAGE, AVERAGE SPEED, AVERAGE POWER FACTOR, STD DEV, SPREAD, Projectile Weight (GRAINS), AVG KINETIC ENERGY
    [GeneratedRegex(@"^(AVERAGE|AVG |STD DEV|SPREAD|PROJECTILE WEIGHT)", RegexOptions.IgnoreCase)]
    private static partial Regex Summary();
}
