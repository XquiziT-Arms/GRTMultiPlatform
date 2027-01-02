// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>LabRadar report CSV and its TRK track files. ';'-separated, or the
/// sep= line's character. Series No, Units velocity and Units distances set the series and units; the Shot ID row names
/// the columns. Each data row with all columns is a shot: name Shot&lt;n&gt; (Shot1, as GRT saves it), velocity V0, note "Date Time", and a V&lt;n&gt; attribute in m/s
/// per V-column that holds a number, as GRT saves them. Every series
/// is kept (GRT kept only the last). The charge's menu holds the V-columns (V0, as GRT saves it), menuvalue the first,
/// menuunit the distance unit (yd → yard), sourceoptions "{}". A track file whose Shot No matches adds
/// &lt;track time(ms) velo(m/s) dist(m)&gt; points with velocity &gt; 0, and such a shot gets
/// showtrackdiagraminreport="true". Checked against a tester's GRT save.</summary>
public static class LabradarImport
{
    sealed record Point(double Ms, double Velocity, double Metres);
    sealed record Track(int ShotNo, int SeriesNo, IReadOnlyList<Point> Points);

    public static ImportResult Read(string text, string fileName, IReadOnlyList<string> trackFiles)
    {
        var tracks = trackFiles.Select(ReadTrack).ToList();
        if (LxSeparator(text) is { } lx) return ReadLx(text, fileName, lx, tracks);
        var charges = new List<XElement>();
        XElement? series = null;
        int number = 0, seriesNumber = 0;
        string velocityUnit = "", distanceUnit = "";
        List<string>? cols = null;
        List<string> vcols = [];
        var sep = ';';
        foreach (var line in ImportText.Lines(text))
        {
            if (SepLine(line) is { } s)
            {
                sep = s;
                continue;
            }
            var f = ImportText.Fields(line, sep);
            var value = f.Count > 1 ? f[1] : "";
            if (ImportText.Is(f[0], "Series No")) number = ImportText.TryInt(value, out var n) ? n : 0;
            else if (ImportText.Is(f[0], "Units velocity")) velocityUnit = value;
            else if (ImportText.Is(f[0], "Units distances")) distanceUnit = ImportText.Is(value, "yd") ? "yard" : value;
            else if (ImportText.Is(f[0], "Shot ID"))
            {
                cols = f.Select(c => c.ToUpperInvariant()).ToList();
                vcols = cols.Where(c => c.Length > 1 && c[0] == 'V' && ImportText.TryInt(c[1..], out var d) && d >= 0)
                    .Select(c => "V" + int.Parse(c[1..], System.Globalization.CultureInfo.InvariantCulture)).ToList();
            }
            else if (number > 0 && cols != null && velocityUnit.Length > 0 && f.Count >= cols.Count && ImportText.TryInt(f[0], out var shotNo))
            {
                var v0 = cols.IndexOf("V0");
                double v = 0;
                if (v0 >= 0 && !ImportText.TryNumber(f[v0], sep, out v)) continue;
                if (series == null || number != seriesNumber)
                {
                    seriesNumber = number;
                    series = MeasurementEdit.NewCharge($"Series {number}", "Labradar", $"Labradar \"{fileName}\"");
                    series.SetAttributeValue("menu", MeasurementEdit.Text(string.Join(";", vcols)));
                    series.SetAttributeValue("menuvalue", MeasurementEdit.Text(vcols.FirstOrDefault() ?? ""));
                    series.SetAttributeValue("menuunit", MeasurementEdit.Text(distanceUnit));
                    series.SetAttributeValue("sourceoptions", MeasurementEdit.Text("{}"));
                    charges.Add(series);
                }
                string Col(string name) => cols.IndexOf(name) is var i and >= 0 ? f[i] : "";
                var shot = MeasurementEdit.NewShot($"Shot{shotNo}", ImportText.Ms(v, velocityUnit), $"{Col("DATE")} {Col("TIME")}".Trim());
                for (var i = 0; i < cols.Count; i++)
                    // a V header beyond int range (V99999999999) is not a column, as in vcols above
                    if (LoadAppendix.IsColumn(cols[i]) && ImportText.TryInt(cols[i][1..], out var d) && ImportText.TryNumber(f[i], sep, out var cv))
                        shot.SetAttributeValue("V" + d, MeasurementEdit.Number(ImportText.Ms(cv, velocityUnit)));
                foreach (var p in tracks.Where(t => t.ShotNo == shotNo).SelectMany(t => t.Points))
                    shot.Add(new XElement("track", new XAttribute("time", MeasurementEdit.Number(p.Ms)),
                        new XAttribute("velo", MeasurementEdit.Number(p.Velocity)), new XAttribute("dist", MeasurementEdit.Number(p.Metres))));
                if (shot.Element("track") != null) shot.SetAttributeValue("showtrackdiagraminreport", "true");
                series.Add(shot);
            }
        }
        return new(charges);
    }

    /// <summary>The report files in <paramref name="folder"/> and its direct subfolders (ordinal order): *.csv whose base
    /// name's second space-separated word is "Report".</summary>
    public static IReadOnlyList<string> FindReports(string folder) =>
        new[] { folder }.Concat(Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
            .SelectMany(d => Directory.GetFiles(d).Order(StringComparer.Ordinal))
            .Where(IsReport).ToList();

    static bool IsReport(string path) =>
        ImportText.Is(Path.GetExtension(path), ".csv")
        && (Path.GetFileNameWithoutExtension(path).Split(' ') is [_, var second, ..] && ImportText.Is(second, "Report")
            || LxName.IsMatch(Path.GetFileNameWithoutExtension(path)));

    /// <summary>A LabRadar LX series file name: Series9.csv.</summary>
    internal static bool IsLxSeriesFile(string path) =>
        ImportText.Is(Path.GetExtension(path), ".csv") && LxName.IsMatch(Path.GetFileNameWithoutExtension(path));

    /// <summary>A LabRadar LX track file name: Shot1.csv.</summary>
    internal static bool IsLxShotFile(string path) =>
        ImportText.Is(Path.GetExtension(path), ".csv") && LxShotName.IsMatch(Path.GetFileNameWithoutExtension(path));

    static readonly Regex LxShotName = new(@"^Shot ?\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // a LabRadar LX series file: Series9.csv
    static readonly Regex LxName = new(@"^Series ?\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // an LX velocity column: V0.00m, V9.14m (the distance and its unit)
    static readonly Regex LxColumn = new(@"^V\s*(\d+(?:[.,]\d+)?)\s*(m|yd|ft)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The separator of a LabRadar LX file, or null for the original LabRadar report. An LX shot table starts
    /// with a "Shot Number" column, or has V-columns named by distance and unit (V9.15m), where the report's are bare
    /// (V10). The LX writes its headings in the device's language ("Numéro du coup"), so the V-columns, not the
    /// words, mark the table.</summary>
    static char? LxSeparator(string text)
    {
        foreach (var line in ImportText.Lines(text))
        {
            if (line.StartsWith("Shot Number", StringComparison.OrdinalIgnoreCase) && line.Length > 11 && line[11] is ',' or ';' or '\t')
                return line[11];
            foreach (var sep in new[] { ',', ';', '\t' })
                if (line.Contains(sep) && IsLxTable(ImportText.Fields(line, sep))) return sep;
        }
        return null;
    }

    /// <summary>The LX shot table's header: "Shot Number" or "Shot ID" first, or <see cref="IsLxTable"/>.</summary>
    static bool IsLxHeader(List<string> f) => ImportText.Is(f[0], "Shot Number") || ImportText.Is(f[0], "Shot ID") || IsLxTable(f);

    /// <summary>A header in any language: a label, then a V-column named by distance and unit (V0.00m), or by a distance
    /// with decimals and no unit (V10.00, a newer LX firmware; the report's are whole: V10).</summary>
    static bool IsLxTable(List<string> f) => f.Count > 2 && !ImportText.TryNumber(f[0], ',', out _) && f.Skip(1).Any(IsLxVColumn);

    static bool IsLxVColumn(string cell) => LxColumn.Match(cell) is { Success: true } m
        && (m.Groups[2].Success || m.Groups[1].Value.IndexOfAny(['.', ',']) >= 0);

    static bool IsVelocityUnit(string unit) =>
        ImportText.Is(unit, "m/s") || ImportText.Is(unit, "fps") || ImportText.Is(unit, "ft/s") || ImportText.Is(unit, "ft/sec");

    static readonly Regex DateValue = new(@"^(\d{4}-\d{1,2}-\d{1,2}|\d{1,2}[./]\d{1,2}[./]\d{2,4})$", RegexOptions.CultureInvariant);
    static readonly Regex TimeValue = new(@"^\d{1,2}:\d{2}(:\d{2}([.,]\d+)?)?$", RegexOptions.CultureInvariant);

    /// <summary>A LabRadar LX series file (the report reader above finds nothing in it): "Series Number,9",
    /// then a "Shot Number,V0.00m,V9.14m,KE9.14m,…,Date,Time" header, a units row (",ft/s,ft/s,J,…") and one row per
    /// shot. As for the report: one charge "Series n", a shot Shot&lt;n&gt; per row with the first V-column as its
    /// velocity, note "Date Time", and a V&lt;distance&gt; attribute in m/s per V-column. The LX names its distances in
    /// metres (9.14 m even when set to 10 yd), so the menu unit is m and the columns keep their metre names (V9.14).</summary>
    static ImportResult ReadLx(string text, string fileName, char sep, IReadOnlyList<Track> tracks)
    {
        // "Series Number,9" names the series; in another language the file name does (Series4.csv)
        var number = LxName.Match(Path.GetFileNameWithoutExtension(fileName)) is { Success: true } byName
            && ImportText.TryInt(Regex.Replace(byName.Value, @"\D", ""), out var fromName) ? fromName : 0;
        List<string>? cols = null;
        var seriesCol = -1;
        List<(int Index, string Name)> vcols = [];
        string distanceUnit = "", velocityUnit = "";
        // a file without a units row under its header (newer LX firmware) gives the unit on its lines above the
        // table instead: "Stats - Average;960.05;m/s;"
        var unitAbove = "";
        var unitsRowNext = false;
        XElement? series = null;
        var charges = new List<XElement>();
        // a tab file's units row starts with a tab (no unit for the shot number), which must stay
        foreach (var line in ImportText.Lines(text, keepTabs: sep == '\t'))
        {
            var f = ImportText.Fields(line, sep);
            if (unitsRowNext)
            {
                unitsRowNext = false;
                if (f[0].Length == 0)
                {
                    if (vcols.Count > 0 && vcols[0].Index < f.Count) velocityUnit = f[vcols[0].Index];
                    continue;
                }
            }
            if (SepLine(line) is not null) continue;
            if (cols == null && unitAbove.Length == 0 && f.Count >= 3 && ImportText.TryNumber(f[1], sep, out _) && IsVelocityUnit(f[2]))
                unitAbove = f[2];
            if (ImportText.Is(f[0], "Series Number") || ImportText.Is(f[0], "Series No")) number = f.Count > 1 && ImportText.TryInt(f[1], out var n) ? n : 0;
            else if (IsLxHeader(f))
            {
                cols = f;
                seriesCol = f.FindIndex(c => ImportText.Is(c, "Series Number"));   // Series9Shots.csv names it per row
                (vcols, distanceUnit) = LxVColumns(f);
                velocityUnit = "";
                unitsRowNext = true;
            }
            else if (cols != null && vcols.Count > 0 && (velocityUnit.Length > 0 || unitAbove.Length > 0) && f.Count >= cols.Count
                     && ImportText.TryInt(f[0], out var shotNo) && ImportText.TryNumber(f[vcols[0].Index], sep, out var v))
            {
                if (velocityUnit.Length == 0) velocityUnit = unitAbove;
                if (seriesCol > 0 && ImportText.TryInt(f[seriesCol], out var rowSeries)) number = rowSeries;
                if (series == null)
                {
                    series = MeasurementEdit.NewCharge($"Series {number}", "Labradar", $"Labradar \"{fileName}\"");
                    series.SetAttributeValue("menu", MeasurementEdit.Text(string.Join(";", vcols.Select(c => c.Name))));
                    series.SetAttributeValue("menuvalue", MeasurementEdit.Text(vcols[0].Name));
                    series.SetAttributeValue("menuunit", MeasurementEdit.Text(distanceUnit));
                    series.SetAttributeValue("sourceoptions", MeasurementEdit.Text("{}"));
                    charges.Add(series);
                }
                // Date and Time by name, or (headings in another language: Date, Heure) the first cell that reads as one
                string Col(string name, Regex value) => cols.FindIndex(c => ImportText.Is(c, name)) is var i and >= 0 ? f[i]
                    : f.Skip(1).FirstOrDefault(value.IsMatch) ?? "";
                var shot = MeasurementEdit.NewShot($"Shot{shotNo}", ImportText.Ms(v, velocityUnit), $"{Col("Date", DateValue)} {Col("Time", TimeValue)}".Trim());
                foreach (var (i, name) in vcols)
                    if (ImportText.TryNumber(f[i], sep, out var cv))
                        shot.SetAttributeValue(name, MeasurementEdit.Number(ImportText.Ms(cv, velocityUnit)));
                foreach (var p in tracks.Where(t => t.ShotNo == shotNo && (t.SeriesNo == 0 || number == 0 || t.SeriesNo == number)).SelectMany(t => t.Points))
                    shot.Add(new XElement("track", new XAttribute("time", MeasurementEdit.Number(p.Ms)),
                        new XAttribute("velo", MeasurementEdit.Number(p.Velocity)), new XAttribute("dist", MeasurementEdit.Number(p.Metres))));
                if (shot.Element("track") != null) shot.SetAttributeValue("showtrackdiagraminreport", "true");
                series.Add(shot);
            }
        }
        return new(charges);
    }

    /// <summary>The header's V-columns as (index, V&lt;whole distance&gt;) and the distance unit (see ReadLx).</summary>
    static (List<(int, string)>, string) LxVColumns(List<string> header)
    {
        var found = new List<(int Index, double Metres)>();
        for (var i = 1; i < header.Count; i++)
            if (LxColumn.Match(header[i]) is { Success: true } m
                && double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
                found.Add((i, d * m.Groups[2].Value.ToLowerInvariant() switch { "yd" => Grt.Engine.Units.Yard, "ft" => ImportText.FtToM, _ => 1 }));
        // the LX writes its distances in metres (V9.14m even when it was set to 10 yd), so the series stays in metres,
        // named by its metre distance to two places (V0, V9.14, V25)
        var cols = found.Select(c => (c.Index, "V" + Math.Round(c.Metres, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)))
            .DistinctBy(c => c.Item2).ToList();
        return (cols, "m");
    }

    static char? SepLine(string line) =>
        line.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && line.Length > 4 ? line[4] : null;

    /// <summary>A track file: the report's TRK/*.csv (';', "Shot No"), or an LX Shot&lt;n&gt;.csv beside the series file
    /// (',', "Series Number", "Shot Number"). Without a sep= line the separator is the one after the "Time (…)" header.</summary>
    static Track ReadTrack(string text)
    {
        var sep = TrackSeparator(text);
        int shotNo = 0, seriesNo = 0;
        double time = 0, velocity = 0, distance = 0;   // unit factors; 0 = no header yet, or a unit not known
        var points = new List<Point>();
        bool labelled = false, header = false;
        var numbers = new List<int>();   // "label,whole number" lines before the table, in order
        foreach (var line in ImportText.Lines(text))
        {
            if (SepLine(line) is { } s)
            {
                sep = s;
                continue;
            }
            var f = ImportText.Fields(line, sep);
            if (ImportText.Is(f[0], "Shot No") || ImportText.Is(f[0], "Shot Number")) { shotNo = f.Count > 1 && ImportText.TryInt(f[1], out var n) ? n : 0; labelled = true; }
            else if (ImportText.Is(f[0], "Series Number")) { seriesNo = f.Count > 1 && ImportText.TryInt(f[1], out var sn) ? sn : 0; labelled = true; }
            else if (TrackUnits(f) is { } units)
            {
                (time, velocity, distance) = units;
                header = true;
            }
            else if (!header && f.Count == 2 && ImportText.TryInt(f[1], out var number)) numbers.Add(number);
            else if (time > 0 && velocity > 0 && distance > 0 && f.Count >= 3
                     && ImportText.TryNumber(f[0], sep, out var t) && ImportText.TryNumber(f[1], sep, out var v)
                     && ImportText.TryNumber(f[2], sep, out var d) && v > 0)
                points.Add(new(t * time, v * velocity, d * distance));
        }
        // headings in another language (Numéro de la série, Numéro du coup): the LX writes the series number, then the shot number
        if (!labelled && numbers.Count >= 2) (seriesNo, shotNo) = (numbers[0], numbers[1]);
        else if (!labelled && numbers.Count == 1) shotNo = numbers[0];
        return new(shotNo, seriesNo, points);
    }

    /// <summary>The track table's header by its units, whatever the language: "Time (s),Velocity (m/s),Distance (m)"
    /// or "Temps (s),Vélocité (m/s),Distance (m)" give (ms, m/s, m) factors; null if it isn't one.</summary>
    static (double, double, double)? TrackUnits(List<string> f)
    {
        if (f.Count < 3) return null;
        double time = Unit(f[0]) switch { "s" => 1000, "ms" => 1, _ => 0 },
            velocity = Unit(f[1]) switch { "fps" or "ft/sec" or "ft/s" => ImportText.FtToM, "m/s" => 1, _ => 0 },
            distance = Unit(f[2]) switch { "yd" or "yds" or "yards" or "yard" => Grt.Engine.Units.Yard, "ft" => ImportText.FtToM, "m" => 1, _ => 0 };
        // an English header with a unit we don't know still starts the table (no points are read from it, as before)
        return time > 0 && velocity > 0 && distance > 0 || f[0].StartsWith("Time (", StringComparison.OrdinalIgnoreCase) ? (time, velocity, distance) : null;
    }

    static char TrackSeparator(string text)
    {
        foreach (var line in ImportText.Lines(text))
            if (line.IndexOf(')') is var b and > 0 && b + 1 < line.Length && line[b + 1] is ',' or ';' or '\t'
                && (line.StartsWith("Time (", StringComparison.OrdinalIgnoreCase) || TrackUnits(ImportText.Fields(line, line[b + 1])) is not null))
                return line[b + 1];
        return ';';
    }

    // "Velocity (fps)" → "fps"
    static string Unit(string header)
    {
        int a = header.IndexOf('('), b = header.LastIndexOf(')');
        return a >= 0 && b > a ? header[(a + 1)..b].Trim().ToLowerInvariant() : "";
    }
}
