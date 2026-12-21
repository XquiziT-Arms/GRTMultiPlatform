// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>GRTrace .grtrace (GRT Import_GRTrace). The file is JSON with every value a
/// string; "Traces" holds one object per shot with PowderCharge (grain), Velocity (m/s), pmax_bar, the URL-encoded
/// Designation, BriefDescription and Name, and Record (the samples, "bar" in bar). As GRT: a new group whenever the powder
/// charge changes from the trace before, its mass that charge, named after the trace's Name, note GRTrace "file" and the
/// file's Info BriefDescription. Each trace is one shot (its Designation, velocity, peak pressure and BriefDescription), and
/// the group keeps its traces for the results overlay as GRT saves them: a &lt;PressureTraceFile&gt; after the shots with the
/// file's Config, then a &lt;PressureTraceCurve&gt; per trace with its values and &lt;point raw="0" bar&gt; per sample.</summary>
public static class GRTraceImport
{
    const string Source = "GRTrace";
    const double KgPerGrain = 0.00006479891;
    static readonly string[] Skipped = ["DeviceValues", "CalibrationValues", "Record"];

    public static ImportResult Read(string text, string fileName)
    {
        var charges = new List<XElement>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text); }
        catch (JsonException) { return new([]); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Traces", out var traces)
                || traces.ValueKind != JsonValueKind.Array) return new([]);
            var brief = root.TryGetProperty("Info", out var info) && info.ValueKind == JsonValueKind.Object ? Text(info, "BriefDescription") : "";
            XElement? charge = null, file = null;
            double last = double.NaN;
            foreach (var t in traces.EnumerateArray())
            {
                if (t.ValueKind != JsonValueKind.Object) continue;
                var grain = Number(t, "PowderCharge");
                if (charge == null || file == null || grain != last)
                {
                    charge = MeasurementEdit.NewCharge(Text(t, "Name"), Source, $"GRTrace \"{fileName}\" {brief}");
                    charge.SetAttributeValue("value", MeasurementEdit.Number(grain * KgPerGrain));
                    file = TraceFile(root, fileName);
                    charge.Add(file);
                    charges.Add(charge);
                    last = grain;
                }
                var shot = MeasurementEdit.NewShot(Text(t, "Designation"), Number(t, "Velocity"), Text(t, "BriefDescription"));
                shot.SetAttributeValue("pressure", MeasurementEdit.Number(Number(t, "pmax_bar") / LoadAppendix.PressureToBar));
                file.AddBeforeSelf(shot);
                file.Add(Curve(t));
            }
        }
        return new(charges);
    }

    // <PressureTraceFile name type="grtrace" overlayidx="-1"> with the file's Config values.
    static XElement TraceFile(JsonElement root, string fileName)
    {
        var file = new XElement("PressureTraceFile", new XAttribute("name", MeasurementEdit.Text(fileName)),
            new XAttribute("type", "grtrace"), new XAttribute("overlayidx", "-1"));
        if (root.TryGetProperty("Config", out var config) && config.ValueKind == JsonValueKind.Object)
            foreach (var p in config.EnumerateObject())
                if (Scalar(p.Value) is { } v) file.Add(Property(p.Name, "string", v));
        return file;
    }

    // One curve: TraceType, the trace's own values in file order, Muzzle Velocity and Peak Pressure, then a point per sample.
    static XElement Curve(JsonElement t)
    {
        var curve = new XElement("PressureTraceCurve", Property("TraceType", "string", "grtrace"));
        foreach (var p in t.EnumerateObject())
            if (!Skipped.Contains(p.Name, StringComparer.OrdinalIgnoreCase) && Scalar(p.Value) is { } v)
                curve.Add(Property(p.Name, "string", v));
        curve.Add(Property("Muzzle Velocity", "number", Raw(t, "Velocity")), Property("Peak Pressure", "number", Raw(t, "pmax_bar")));
        if (t.TryGetProperty("Record", out var rec) && rec.ValueKind == JsonValueKind.Array)
            foreach (var r in rec.EnumerateArray())
                if (r.ValueKind == JsonValueKind.Object)
                    curve.Add(new XElement("point", new XAttribute("raw", "0"), new XAttribute("bar", Raw(r, "bar") is { Length: > 0 } b ? b : "0")));
        return curve;
    }

    static XElement Property(string name, string type, string value) =>
        new("property", new XAttribute("name", name), new XAttribute("type", type), new XAttribute("value", value));

    // A string (URL-decoded), number or true/false value as text; objects, arrays and null are not kept.
    static string? Scalar(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => Decode(v.GetString() ?? ""),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => v.GetRawText(),
        _ => null,
    };

    static string Raw(JsonElement o, string key) => o.TryGetProperty(key, out var v) ? Scalar(v) ?? "" : "";

    // A string or number value; missing, unreadable or out of range (1e400) is 0.
    static double Number(JsonElement o, string key) =>
        !o.TryGetProperty(key, out var v) ? 0
        : v.ValueKind == JsonValueKind.Number ? (v.TryGetDouble(out var n) && double.IsFinite(n) ? n : 0)
        : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d
        : 0;

    // A URL-decoded string value; missing is "".
    static string Text(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? Decode(v.GetString() ?? "") : "";

    static string Decode(string s)
    {
        try { return Uri.UnescapeDataString(s); } catch (UriFormatException) { return s; }
    }
}
