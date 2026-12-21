// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core.Import;

/// <summary>PressureTrace II .ptc (GRT Import_PressureTrace2). The file is
/// "Key = Value" lines: a header (Barrel, Gage Factor, …), then per shot "Shot Number", "Peak Pressure" (psi),
/// "Muzzle Velocity" (fps), "Bullet Weight" (grain) and the trace points, up to [End Data]. One group per file, as GRT:
/// named "&lt;Bullet Weight&gt; grain" (else the file without its extension), note PressureTrace II "file" barrel.
/// Each shot takes its velocity and its Peak Pressure, converted to bar. The trace points (GRT's overlay) are not kept.</summary>
public static class PressureTraceImport
{
    const string Source = "PressureTrace";
    const double BarPerPsi = Grt.Engine.Units.BarPerPsi;

    public static ImportResult Read(string text, string fileName)
    {
        string barrel = "";
        double? weight = null;
        var shots = new List<(double Fps, double Psi)>();
        foreach (var line in ImportText.Lines(text))
        {
            if (line.StartsWith("[End Data]", StringComparison.OrdinalIgnoreCase)) break;
            var eq = line.IndexOf('=');   // "Key = Value" or "Key=Value", as the overlay reader (GRT's one reader)
            if (eq < 0) continue;   // a trace point or the version/date lines
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            double Num() => ImportText.TryNumber(value, ' ', out var v) ? v : 0;

            if (ImportText.Is(key, "Shot Number")) shots.Add((0, 0));
            else if (shots.Count == 0) { if (ImportText.Is(key, "Barrel")) barrel = value; }
            else if (ImportText.Is(key, "Muzzle Velocity")) shots[^1] = (Num(), shots[^1].Psi);
            else if (ImportText.Is(key, "Peak Pressure")) shots[^1] = (shots[^1].Fps, Num());
            else if (ImportText.Is(key, "Bullet Weight") && weight is null && ImportText.TryNumber(value, ' ', out var w)) weight = w;
        }
        if (shots.Count == 0) return new([]);

        var name = weight is { } g ? g.ToString("0.00", CultureInfo.InvariantCulture) + " grain" : Path.GetFileNameWithoutExtension(fileName);
        var charge = MeasurementEdit.NewCharge(name, Source, $"PressureTrace II \"{fileName}\" {barrel}".TrimEnd());
        foreach (var (fps, psi) in shots)
        {
            var shot = MeasurementEdit.NewShot("", fps * ImportText.FtToM, "");
            shot.SetAttributeValue("pressure", MeasurementEdit.Number(psi * BarPerPsi / LoadAppendix.PressureToBar));
            charge.Add(shot);
        }
        return new([charge]);
    }
}
