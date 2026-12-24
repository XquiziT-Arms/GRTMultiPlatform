// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Grt.Core;
using Grt.Engine;

namespace Grt.PluginHost;

/// <summary>A document as GRT's Get_TabData data: GRT's keys and order, numbers
/// in SI as the engine reads them, text URL-encoded as the .grtload stores it.</summary>
public static class TabData
{
    /// <summary>The caliberfile values GRT reports, in its order, with the unit it appends (null: text).
    /// Empty and zero values are left out, as GRT does.</summary>
    static readonly (string Key, string? Unit)[] Spec =
    {
        ("cipname", null), ("standard", null), ("ciporigin", null), ("ciptype", null), ("cipdate", null),
        ("ciprevdate", null), ("cippdf", null),
        ("L1", "mm"), ("L2", "mm"), ("L3", "mm"), ("L6", "mm"), ("R", "mm"), ("R1", "mm"), ("E", "mm"),
        ("E1", "mm"), ("Emin", "mm"), ("delta", "°"), ("beta", "°"), ("P1", "mm"), ("P2", "mm"),
        ("alpha", "°"), ("r2", "mm"), ("H1", "mm"), ("H2", "mm"), ("G1", "mm"), ("Pmax", "bar"),
        ("PK", "bar"), ("PE", "bar"), ("EE", "J"), ("V", "grain H2O"), ("M", "mm"),
        ("c_alpha", "°"), ("c_alpha1", "°"), ("c_E", "mm"), ("c_G", "mm"), ("c_G1", "mm"), ("c_H1", "mm"),
        ("c_H2", "mm"), ("c_i_", "°"), ("c_L1", "mm"), ("c_L2", "mm"), ("c_L3", "mm"), ("c_P1", "mm"),
        ("c_P2", "mm"), ("c_R1", "mm"), ("c_r2_", "mm"), ("c_S", "mm"), ("c_s_", "mm"), ("c_F", "mm"),
        ("c_Z", "mm"), ("c_b_", "mm"), ("c_N", ""), ("c_u_", "mm"), ("c_Q", "mm²"),
        ("cdate", null), ("cby", null), ("mby", null), ("mode", null),
    };

    public static JsonObject Of(LoadDocument doc)
    {
        var root = doc.Snapshot().Root!.Element("InnerBallistikInput")!;
        var (w, p) = GrtLoad.Parse(root.Document!);
        string T(string section, string name) => Raw(root, section, name) ?? "";
        double V(string section, string name) => GrtLoad.Val(Uri.UnescapeDataString(T(section, name)));

        // XmlImport has no caselenL2; GRT takes it from the caliber file's L2 (mm).
        double caselenL2 = doc.CaselenL2();
        double xeEff = Math.Max(0, w.gdepth + w.xe - w.caselen);   // Solver's bullet travel
        double vb = Geometry.VbSeated(w.casevol, w.Dbul, w.gdepth, w.gtaildiaA, w.gtaildiaB, w.gtailh, w.gtailtype);
        double gsd = w.Dbul == 0 ? 0 : w.mp * 1000 / Math.Pow(w.Dbul * 1000, 2);

        var data = new JsonObject
        {
            ["caliber"] = new JsonObject
            {
                ["CaliberName"] = T("caliber", "CaliberName"),
                ["oal"] = N(w.oal, "m"),
                ["caselen"] = N(w.caselen, "m"),
                ["caselenL2"] = N(caselenL2, "m"),
                ["casevol"] = N(w.casevol, "m³"),
                ["Dz"] = N(w.Dz, "m"),
                ["Aeff"] = N(w.Aeff, "m²"),
                ["Vb"] = N(vb, "m³"),
                ["pMaxZul"] = N(w.pMaxZul, "bar"),
                ["sebert"] = N(w.sebert),
                ["ps"] = N(w.ps, "bar"),
                ["shotshell"] = Wire.Bool(w.isShotShell),
            },
            ["caliberspec"] = CaliberSpec(root),
            ["gun"] = new JsonObject
            {
                ["GunName"] = T("gun", "GunName"),
                ["xe"] = N(w.xe, "m"),
                ["xeEff"] = N(xeEff, "m"),
                ["mgun"] = N(w.mgun, "kg"),
                ["twistlen"] = N(w.twistlen, "mm"),
                ["gjump"] = N(w.gjump, "m"),
            },
            ["projectile"] = new JsonObject
            {
                ["BulletName"] = T("projectile", "ProjectileName"),
                ["mname"] = T("projectile", "mname"),
                ["pname"] = T("projectile", "pname"),
                ["lotid"] = T("projectile", "lotid"),
                ["descr"] = T("projectile", "descr"),
                ["Dbul"] = N(w.Dbul, "m"),
                ["mp"] = N(w.mp, "kg"),
                ["gdepth"] = N(w.gdepth, "m"),
                ["gdepthmax"] = N(V("projectile", "gdepthmax"), "mm"),
                ["glen"] = N(w.gLen, "m"),
                ["gsd"] = N(gsd, "g/mm²"),
                ["gpressure"] = N(w.ps, "bar"),   // GRT keeps the bullet's gpressure equal to ps (open, every edit)
                ["gfriction"] = N(w.gfriction, "bar"),
                ["gtailh"] = N(w.gtailh, "m"),
                ["gTailDiaA"] = N(w.gtaildiaA, "m"),
                ["gTailDiaB"] = N(w.gtaildiaB, "m"),
                ["gTailType"] = N(w.gtailtype),
                ["gUBCS"] = T("projectile", "gUBCS"),
                ["g1bc"] = N(V("projectile", "g1bc")),
                ["g7bc"] = N(V("projectile", "g7bc")),
            },
            ["propellant"] = new JsonObject
            {
                ["mname"] = T("propellant", "mname"),
                ["pname"] = T("propellant", "pname"),
                ["lotid"] = T("propellant", "lotid"),
                ["descr"] = T("propellant", "descr"),
                ["Ba"] = N(p.Ba),
                ["Qex"] = N(p.Qex, "kJ/kg"),
                ["k"] = N(p.k),
                ["a0"] = N(p.a0),
                ["a1"] = N(p.a1),
                ["z1"] = N(p.z1),
                ["z2"] = N(p.z2),
                ["eta"] = N(p.eta, "cm³/g"),
                ["pc"] = N(p.pc, "kg/m³"),
                ["pcd"] = N(p.pcd, "kg/m³"),
                ["pt"] = N(p.pt, "°C"),
                ["mc"] = N(p.mc, "kg"),
                ["laddercnt"] = N(p.laddercnt),
                ["laddermc"] = N(p.laddermc, "kg"),
            },
        };
        // GMP's own comparator lengths (mm in the file), only when entered; GRT never sends them.
        var projectile = (JsonObject)data["projectile"]!;
        foreach (var key in new[] { "cbto", "bbto" })
            if (V("projectile", key) is var mm and > 0) projectile[key] = N(mm / 1000, "m");
        return data;
    }

    /// <summary>GRT's number text: the exact value rounded to 14 decimals, trailing zeros dropped, never an
    /// exponent ("215.89999999999998"); with a unit a whole number keeps ".0".</summary>
    public static string N(double v, string unit = "")
    {
        var s = v.ToString("F14", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        if (s == "-0") s = "0";
        if (unit.Length == 0) return s;
        return (s.Contains('.') ? s : s + ".0") + " " + unit;
    }

    /// <summary>An input's value as stored (still URL-encoded), or null when missing.</summary>
    static string? Raw(XElement root, string section, string name) =>
        (string?)Section(root, section)?.Elements("input")
            .FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.Attribute("value");

    static XElement? Section(XElement root, string name) =>
        root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    static Dictionary<string, string> SpecVars(XElement root)
    {
        var vars = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var v in Section(root, "caliberfile")?.Elements("var") ?? Enumerable.Empty<XElement>())
            if ((string?)v.Attribute("name") is { } k) vars.TryAdd(k, (string?)v.Attribute("value") ?? "");
        return vars;
    }

    static JsonObject CaliberSpec(XElement root)
    {
        var vars = SpecVars(root);
        var spec = new JsonObject();
        foreach (var (key, unit) in Spec)
        {
            if (!vars.TryGetValue(key, out var raw) || raw.Length == 0) continue;
            if (unit == null) spec[key] = raw;
            else if (GrtLoad.Val(Uri.UnescapeDataString(raw)) != 0) spec[key] = unit.Length == 0 ? raw : raw + " " + unit;
        }
        return spec;
    }
}
