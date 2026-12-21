// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace Grt.Core.Import;

public enum TraceKind { Ptc, GRTrace }

/// <summary>One measured pressure curve: the samples in bar, GRT's peak index and peak pressure (the sample there),
/// the muzzle velocity in m/s (NaN if the file has none) and the file's color ("#rrggbb", GRTrace only).</summary>
public sealed record TraceCurve(string Name, IReadOnlyList<double> Bar, int PeakIdx, double PeakPressure, double MuzzleVelocity,
    string? Color = null);

/// <summary>A pressure-trace file for the results diagram overlay (GRT
/// InnerBallistikPressureTraceFile): a PressureTrace II .ptc or a GRTrace .grtrace, its curves and their average.
/// A bad file throws <see cref="InvalidDataException"/> with GRT's message.</summary>
public sealed class TraceFile
{
    const double BarPerPsi = Grt.Engine.Units.BarPerPsi;

    /// <summary>The most curves read from one file; the rest are dropped (a file of millions would hang the strip and chart).</summary>
    public const int MaxCurves = 1000;

    public string Name { get; }
    public TraceKind Kind { get; }
    public IReadOnlyList<TraceCurve> Curves { get; }
    public TraceCurve Average { get; }

    TraceFile(string name, TraceKind kind, List<TraceCurve> curves)
    {
        (Name, Kind, Curves) = (name, kind, curves);
        Average = AverageOf(curves);
    }

    public static TraceFile Load(string path)
    {
        if (!File.Exists(path)) throw new InvalidDataException("unknown or invalid trace file");
        return Read(BoundedFile.Decode(BoundedFile.ReadAllBytes(path)), Path.GetFileName(path));
    }

    /// <summary>A trace GRT keeps inside a measurement group (&lt;PressureTraceFile name type&gt; with one
    /// &lt;PressureTraceCurve&gt; per shot: its properties, then &lt;point raw bar&gt; per sample, bar in bar). The average is
    /// built again, as GRT does after a load. Null when no curve has samples.</summary>
    public static TraceFile? FromXml(XElement e)
    {
        static string Decode(string? v) { try { return Uri.UnescapeDataString(v ?? ""); } catch (UriFormatException) { return v ?? ""; } }
        var curves = new List<TraceCurve>();
        foreach (var c in e.Elements("PressureTraceCurve"))
        {
            var props = c.Elements("property").GroupBy(p => Decode((string?)p.Attribute("name")), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => Decode((string?)g.First().Attribute("value")), StringComparer.OrdinalIgnoreCase);
            var bar = c.Elements("point").Select(p => double.TryParse((string?)p.Attribute("bar"), NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && double.IsFinite(b) ? b : 0).ToList();
            if (bar.Count == 0) continue;
            if (curves.Count == MaxCurves) break;
            string? Prop(string k) => props.TryGetValue(k, out var v) && v.Length > 0 ? v : null;
            var v = double.TryParse(Prop("Muzzle Velocity"), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms) && double.IsFinite(ms) ? ms : double.NaN;
            curves.Add(Curve(Prop("Shot Number") ?? (curves.Count + 1).ToString(CultureInfo.InvariantCulture), bar, v, Prop("Color")));
        }
        if (curves.Count == 0) return null;
        var kind = ((string?)e.Attribute("type"))?.Equals("grtrace", StringComparison.OrdinalIgnoreCase) == true ? TraceKind.GRTrace : TraceKind.Ptc;
        return new(Decode((string?)e.Attribute("name")), kind, curves);
    }

    /// <summary>The extension picks the reader, as GRT: .grtrace is JSON, anything else is read as .ptc.</summary>
    public static TraceFile Read(string text, string fileName) =>
        Path.GetExtension(fileName).Equals(".grtrace", StringComparison.OrdinalIgnoreCase)
            ? new(fileName, TraceKind.GRTrace, GRTrace(text))
            : new(fileName, TraceKind.Ptc, Ptc(text));

    // "key = value" lines; "Shot Number" starts a curve; a line "a b" without '=' is a sample, b in psi.
    static List<TraceCurve> Ptc(string text)
    {
        var shots = new List<(string Name, List<double> Bar, double Fps)>();
        foreach (var line in ImportText.Lines(text.Replace('\t', ' ')))
        {
            if (line.StartsWith("[End Data]", StringComparison.OrdinalIgnoreCase)) break;
            var eq = line.IndexOf('=');
            if (eq >= 0)
            {
                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim();
                if (ImportText.Is(key, "Shot Number")) shots.Add((value, [], double.NaN));
                else if (shots.Count > 0 && ImportText.Is(key, "Muzzle Velocity") && ImportText.TryNumber(value, ' ', out var v))
                    shots[^1] = shots[^1] with { Fps = v };
                continue;
            }
            if (shots.Count == 0) continue;
            var sp = line.IndexOf(' ');
            if (sp > 0 && ImportText.TryNumber(line[..sp], ' ', out _) && ImportText.TryNumber(line[(sp + 1)..].Trim(), ' ', out var psi))
                shots[^1].Bar.Add(psi * BarPerPsi);
        }
        var curves = shots.Where(s => s.Bar.Count > 0).Take(MaxCurves).Select(s => Curve(s.Name, s.Bar, s.Fps * ImportText.FtToM, null)).ToList();
        return curves.Count > 0 ? curves : throw new InvalidDataException("invalid ptc file, no data found");
    }

    // Each Traces item's Record holds the samples, "bar" in bar; Velocity is m/s.
    static List<TraceCurve> GRTrace(string text)
    {
        var curves = new List<TraceCurve>();
        try
        {
            using var doc = JsonDocument.Parse(text.TrimStart('\uFEFF'));
            if (doc.RootElement.ValueKind == JsonValueKind.Object && Prop(doc.RootElement, "Traces") is { ValueKind: JsonValueKind.Array } traces)
                foreach (var t in traces.EnumerateArray())
                {
                    if (t.ValueKind != JsonValueKind.Object) continue;
                    var bar = new List<double>();
                    if (Prop(t, "Record") is { ValueKind: JsonValueKind.Array } rec)
                        foreach (var r in rec.EnumerateArray())
                            if (r.ValueKind == JsonValueKind.Object) bar.Add(Number(Prop(r, "bar")) ?? 0);
                    var color = Prop(t, "Color") is { ValueKind: JsonValueKind.String } c ? c.GetString() : null;
                    curves.Add(Curve((curves.Count + 1).ToString(CultureInfo.InvariantCulture), bar, Number(Prop(t, "Velocity")) ?? double.NaN, color));
                }
        }
        catch (JsonException) { }
        curves.RemoveAll(c => c.Bar.Count == 0);
        if (curves.Count > MaxCurves) curves.RemoveRange(MaxCurves, curves.Count - MaxCurves);
        return curves.Count > 0 ? curves : throw new InvalidDataException("invalid grtrace file, no traces found");
    }

    static TraceCurve Curve(string name, List<double> bar, double velocity, string? color)
    {
        var peak = PeakIndex(bar);
        // A color that is not "#rrggbb" is dropped, so the curve takes the diagram's own color (not transparent).
        var ok = color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);
        return new(name, bar, peak, bar[peak], velocity, ok ? color : null);
    }

    /// <summary>GRT updatePeakPressureIdx: the running maximum, which a sample 51 or more past it no longer
    /// moves; then if the samples ≥ 98 % of it reach out on both sides, the middle of that plateau.</summary>
    public static int PeakIndex(IReadOnlyList<double> p)
    {
        if (p.Count == 0) return 0;
        var peak = 0;
        for (var i = 1; i < p.Count && i - peak < 51; i++)
            if (p[i] > p[peak]) peak = i;
        var thr = 0.98 * p[peak];
        int l = peak, r = peak;
        while (l > 0 && p[l - 1] >= thr) l--;
        while (r < p.Count - 1 && p[r + 1] >= thr) r++;
        return l < peak && peak < r ? l + (r - l) / 2 : peak;
    }

    /// <summary>GRT updateAvgCurve: the curves lined up at their peaks and averaged sample by sample over the
    /// curves that reach it; peak pressure and velocity are the curves' means.</summary>
    static TraceCurve AverageOf(List<TraceCurve> curves)
    {
        var maxPeak = curves.Max(c => c.PeakIdx);
        var length = curves.Max(c => maxPeak - c.PeakIdx + c.Bar.Count);
        var sum = new double[length];
        var count = new int[length];
        foreach (var c in curves)
            for (var i = 0; i < c.Bar.Count; i++)
            {
                var j = i + maxPeak - c.PeakIdx;
                sum[j] += c.Bar[i];
                count[j]++;
            }
        var avg = sum.Select((s, j) => count[j] > 0 ? s / count[j] : 0).ToArray();
        var v = curves.Where(c => double.IsFinite(c.MuzzleVelocity)).Select(c => c.MuzzleVelocity).DefaultIfEmpty(double.NaN).Average();
        return new("Avg", avg, PeakIndex(avg), curves.Average(c => c.PeakPressure), v);
    }

    // JSON keys looked up ignoring case ("Record" in the files, "record" in GRT's code).
    static JsonElement? Prop(JsonElement o, string key)
    {
        foreach (var p in o.EnumerateObject())
            if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    static double? Number(JsonElement? v) => v switch
    {
        { ValueKind: JsonValueKind.Number } n when n.TryGetDouble(out var d) && double.IsFinite(d) => d,
        { ValueKind: JsonValueKind.String } s when double.TryParse(s.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var e) && double.IsFinite(e) => e,
        _ => null,
    };
}
