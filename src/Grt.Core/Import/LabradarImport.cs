// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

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
    sealed record Track(int ShotNo, IReadOnlyList<Point> Points);

    public static ImportResult Read(string text, string fileName, IReadOnlyList<string> trackFiles)
    {
        var tracks = trackFiles.Select(ReadTrack).ToList();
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
        && Path.GetFileNameWithoutExtension(path).Split(' ') is [_, var second, ..] && ImportText.Is(second, "Report");

    static char? SepLine(string line) =>
        line.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && line.Length > 4 ? line[4] : null;

    static Track ReadTrack(string text)
    {
        var sep = ';';
        var shotNo = 0;
        double time = 0, velocity = 0, distance = 0;   // unit factors; 0 = no header yet, or a unit not known
        var points = new List<Point>();
        foreach (var line in ImportText.Lines(text))
        {
            if (SepLine(line) is { } s)
            {
                sep = s;
                continue;
            }
            var f = ImportText.Fields(line, sep);
            if (ImportText.Is(f[0], "Shot No")) shotNo = f.Count > 1 && ImportText.TryInt(f[1], out var n) ? n : 0;
            else if (f[0].StartsWith("Time (", StringComparison.OrdinalIgnoreCase) && f.Count >= 3)
            {
                time = Unit(f[0]) switch { "s" => 1000, "ms" => 1, _ => 0 };
                velocity = Unit(f[1]) switch { "fps" or "ft/sec" or "ft/s" => ImportText.FtToM, "m/s" => 1, _ => 0 };
                distance = Unit(f[2]) switch { "yd" or "yds" or "yards" or "yard" => Grt.Engine.Units.Yard, "ft" => ImportText.FtToM, "m" => 1, _ => 0 };
            }
            else if (time > 0 && velocity > 0 && distance > 0 && f.Count >= 3
                     && ImportText.TryNumber(f[0], sep, out var t) && ImportText.TryNumber(f[1], sep, out var v)
                     && ImportText.TryNumber(f[2], sep, out var d) && v > 0)
                points.Add(new(t * time, v * velocity, d * distance));
        }
        return new(shotNo, points);
    }

    // "Velocity (fps)" → "fps"
    static string Unit(string header)
    {
        int a = header.IndexOf('('), b = header.LastIndexOf(')');
        return a >= 0 && b > a ? header[(a + 1)..b].Trim().ToLowerInvariant() : "";
    }
}
