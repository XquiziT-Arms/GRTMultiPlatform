// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Security;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>A target row of the configuration: pressure and velocity as the Result fields (bar, m/s), BT and BLT in ms.</summary>
public sealed record SynthConfigRow(bool Enabled = false, double Target = 0, double Min = 0, double Max = 0);

/// <summary>A powder on the shot list, as the configuration names it.</summary>
public sealed record PowderKey(string Maker, string Name, string LotId);

/// <summary>Parametric powder search's configuration file: GRT's ConfigSave writes it and ConfigLoadXml reads it back.
/// Load ratio and burnt powder are in % as typed; the tolerance is in ‰.</summary>
public sealed record PowderSearchConfig(
    PowderSource Source, PowderRange Range, PowderFactor Factor, double Tolerance,
    SynthConfigRow P, SynthConfigRow V, SynthConfigRow Bt, SynthConfigRow Blt,
    bool LvEnabled, double LvMin, double LvMax, bool ZEnabled, double ZMin,
    SynthFilters Filters, string SortBy, IReadOnlyList<PowderKey> Powders)
{
    const string Data = "FindPropellantViaData", Synth = "FindPropellantViaSynthesis";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static readonly PowderSearchConfig Default = new(PowderSource.All, PowderRange.Both, PowderFactor.Combined, 50,
        new(), new(), new(), new(), false, 0, 0, false, 0, default, "", []);

    /// <summary>The file's text, line for line as GRT writes it.</summary>
    public string ToXml()
    {
        var lines = new List<string>
        {
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>",
            "<GordonsReloadingTool>",
            "  <ParametricPropellantSearchConfig>",
        };
        void Var(string name, string value, string type) =>
            lines.Add($"    <var name=\"{Esc(name)}\" value=\"{Esc(value)}\" type=\"{type}\" />");
        void Num(string name, double value) => Var(name, Number(value), "number");
        void Bool(string name, bool value) => Var(name, value ? "true" : "false", "boolean");

        Var(Data + "FromDB", Number((int)Source), "index");
        Num(Data + "Range", (int)Range);
        Bool(Data + "Use_all", true);
        Num(Data + "Factor_all", Factor switch { PowderFactor.Progressivity => 1, PowderFactor.Brisance => 2, _ => 0 });
        Num(Data + "Value_all", Tolerance);
        Num(Synth + "Range", 0);
        foreach (var (key, row) in Rows())
        {
            Bool($"{Synth}Value_{key}_en", row.Enabled);
            Num($"{Synth}Value_{key}_tar", row.Target);
            Num($"{Synth}Value_{key}_tol", 0);
            Num($"{Synth}Value_{key}_min", row.Min);
            Num($"{Synth}Value_{key}_max", row.Max);
        }
        Bool(Synth + "Value_Lv_en", LvEnabled);
        Num(Synth + "Value_Lv_min", LvMin);
        Num(Synth + "Value_Lv_max", LvMax);
        Bool(Synth + "Value_z_en", ZEnabled);
        Num(Synth + "Value_z_min", ZMin);
        foreach (var (key, on) in FilterKeys(Filters)) Bool(Synth + "Filter_" + key, on);
        Var(Synth + "Result_sortby", SortBy, "string");
        lines.Add("    <ViaSynthesisPropellantList>");
        foreach (var p in Powders)
            lines.Add($"      <propellant mname=\"{Esc(p.Maker)}\" pname=\"{Esc(p.Name)}\" lotid=\"{Esc(p.LotId)}\" />");
        lines.Add("    </ViaSynthesisPropellantList>");
        lines.Add("  </ParametricPropellantSearchConfig>");
        lines.Add("</GordonsReloadingTool>");
        return string.Join("\n", lines) + "\n";
    }

    /// <summary>Reads a configuration over <paramref name="current"/>: settings the file lacks keep their value, the
    /// <c>type</c> attribute is ignored, and a powder list in the file replaces the current one (embedded user-file
    /// powders are skipped). Throws <see cref="FormatException"/> with GRT's message when the file is not one.</summary>
    public static PowderSearchConfig Parse(string text, PowderSearchConfig current)
    {
        XDocument doc;
        try { doc = GrtXml.Parse(text); }
        catch (XmlException e) { throw new FormatException(e.Message, e); }
        var root = doc.Descendants("GordonsReloadingTool").FirstOrDefault()
            ?? throw new FormatException("can't find node <GordonsReloadingTool>");
        var node = root.Descendants("ParametricPropellantSearchConfig").FirstOrDefault()
            ?? throw new FormatException("can't find node <ParametricPropellantSearchConfig>");

        var vars = new Dictionary<string, string>();
        foreach (var v in node.Elements("var"))
            vars[((string?)v.Attribute("name") ?? "").Trim()] = ((string?)v.Attribute("value") ?? "").Trim();
        double Num(string key, double old) => vars.TryGetValue(key, out var s) ? Val(s) : old;
        bool Bool(string key, bool old) => vars.TryGetValue(key, out var s) ? s.Equals("true", StringComparison.OrdinalIgnoreCase) : old;
        SynthConfigRow Row(string key, SynthConfigRow old) => new(Bool($"{Synth}Value_{key}_en", old.Enabled),
            Num($"{Synth}Value_{key}_tar", old.Target), Num($"{Synth}Value_{key}_min", old.Min), Num($"{Synth}Value_{key}_max", old.Max));

        var c = current;
        var range = (int)Num(Data + "Range", (int)c.Range);
        var f = FilterKeys(c.Filters).ToDictionary(k => k.Key, k => Bool(Synth + "Filter_" + k.Key, k.On));
        c = c with
        {
            Source = (PowderSource)Math.Max(0, Math.Min((int)Num(Data + "FromDB", (int)c.Source), 2)),
            Range = range is >= 1 and <= 3 ? (PowderRange)range : PowderRange.Both,
            Factor = vars.ContainsKey(Data + "Factor_all")
                ? (int)Num(Data + "Factor_all", 0) switch { 1 => PowderFactor.Progressivity, 2 => PowderFactor.Brisance, _ => PowderFactor.Combined }
                : c.Factor,
            Tolerance = Num(Data + "Value_all", c.Tolerance),
            P = Row("p", c.P), V = Row("v", c.V), Bt = Row("bt", c.Bt), Blt = Row("blt", c.Blt),
            LvEnabled = Bool(Synth + "Value_Lv_en", c.LvEnabled),
            LvMin = Num(Synth + "Value_Lv_min", c.LvMin),
            LvMax = Num(Synth + "Value_Lv_max", c.LvMax),
            ZEnabled = Bool(Synth + "Value_z_en", c.ZEnabled),
            ZMin = Num(Synth + "Value_z_min", c.ZMin),
            Filters = new(f["p_min"], f["p_max"], f["v_min"], f["v_max"], f["bt_min"], f["bt_max"],
                f["blt_min"], f["blt_max"], f["lv_min"], f["lv_max"], f["z_min"]),
            SortBy = vars.TryGetValue(Synth + "Result_sortby", out var sort) ? sort : c.SortBy,
        };
        if (node.Element("ViaSynthesisPropellantList") is { } list)
            c = c with
            {
                Powders = list.Elements("propellant").Select(p => new PowderKey(Attr(p, "mname"), Attr(p, "pname"), Attr(p, "lotid")))
                    .Where(k => k.Maker.Length + k.Name.Length + k.LotId.Length > 0).ToList(),
            };
        return c;
    }

    IEnumerable<(string Key, SynthConfigRow Row)> Rows() => [("p", P), ("v", V), ("bt", Bt), ("blt", Blt)];

    static IEnumerable<(string Key, bool On)> FilterKeys(SynthFilters f) =>
    [
        ("p_min", f.PMin), ("p_max", f.PMax), ("v_min", f.VMin), ("v_max", f.VMax), ("bt_min", f.BtMin), ("bt_max", f.BtMax),
        ("blt_min", f.BltMin), ("blt_max", f.BltMax), ("lv_min", f.LvMin), ("lv_max", f.LvMax), ("z_min", f.ZMin),
    ];

    static string Attr(XElement e, string name) => ((string?)e.Attribute(name) ?? "").Trim();
    static string Esc(string s) => SecurityElement.Escape(s);
    static string Number(double v) => v.ToString("0.###############", Inv);

    /// <summary>REALbasic's Val: the number, or 0 when the text is not one (or is not finite, e.g. "1e999").</summary>
    static double Val(string s) => double.TryParse(s, NumberStyles.Float, Inv, out var v) && double.IsFinite(v) ? v : 0;
}
