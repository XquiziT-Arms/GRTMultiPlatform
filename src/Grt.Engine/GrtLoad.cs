// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Engine;

/// <summary>
/// Reads a .grtload into solver inputs the way GRT's InnerBallistikData.XmlImport does: fixed inline unit conversions,
/// no clamping, missing keys stay 0.
/// </summary>
public static class GrtLoad
{
    /// <summary>GRT writes no DTD, so one is refused (XmlException) and nothing is resolved or fetched: the
    /// settings of Grt.Core's GrtXml / GrtLoadFile, built here because Engine doesn't reference Core.</summary>
    static readonly XmlReaderSettings XmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true,   // IgnoreWhitespace as XDocument.Parse / Load
    };

    public static (Work W, Propellant P) Read(string path)
    {
        using var reader = XmlReader.Create(path, XmlSettings);
        return Parse(XDocument.Load(reader));
    }

    public static (Work W, Propellant P) Parse(XDocument doc)
    {
        var w = new Work();
        var p = new Propellant();
        var root = doc.Root?.Element("InnerBallistikInput") ?? throw new FormatException("no InnerBallistikInput");
        foreach (var section in root.Elements())
        {
            var name = section.Name.LocalName.ToLowerInvariant();
            if (name is "gun" or "barrel" && LeakageGroupOf(section) is { } group) w.Leakage = ReadLeakage(group);
            foreach (var input in section.Elements("input"))
            {
                var key = ((string?)input.Attribute("name") ?? "").ToLowerInvariant();
                var raw = Uri.UnescapeDataString((string?)input.Attribute("value") ?? "");
                var unit = (string?)input.Attribute("unit") ?? "";
                switch (name)
                {
                    case "caliber": Caliber(w, key, raw); break;
                    case "gun" or "barrel": Gun(w, key, raw); break;
                    case "projectile": Projectile(w, key, raw, unit); break;
                    case "propellant": PropellantKey(p, key, raw); break;
                }
            }
        }
        // The Primer Impulse Jump works for straight-wall cases only; another case keeps its value in the file,
        // unless the user turned that off for this load (shallow shoulders such as 7.62 x 39 jump too)
        if (!CaseShape.IsStraightWall(CaliberFileVar(root)) && !JumpAnyCase(root)) w.gjump = 0;
        return (w, p);
    }

    /// <summary>The load's gun input gjumpAnyCase is true: the Primer Impulse Jump counts for any case, not only a
    /// straight-wall one (GMP only).</summary>
    static bool JumpAnyCase(XElement root) => root.Elements()
        .Where(e => e.Name.LocalName.ToLowerInvariant() is "gun" or "barrel").SelectMany(e => e.Elements("input"))
        .Any(i => string.Equals(((string?)i.Attribute("name"))?.Trim(), "gjumpAnyCase", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Uri.UnescapeDataString((string?)i.Attribute("value") ?? "").Trim(), "true", StringComparison.OrdinalIgnoreCase));

    /// <summary>A caliberfile &lt;var&gt;'s decoded value by name (any case), null when the load has no such var.</summary>
    static Func<string, string?> CaliberFileVar(XElement root)
    {
        var file = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("caliberfile", StringComparison.OrdinalIgnoreCase));
        return name => file?.Elements("var").FirstOrDefault(v => string.Equals(((string?)v.Attribute("name"))?.Trim(), name,
            StringComparison.OrdinalIgnoreCase)) is { } v && (string?)v.Attribute("value") is { } s ? Uri.UnescapeDataString(s) : null;
    }

    /// <summary>The &lt;leakagegroup&gt; element (any case) inside a gun section, where GRT reads and writes it; null
    /// when it has none.</summary>
    public static XElement? LeakageGroupOf(XElement gun) =>
        gun.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("leakagegroup", StringComparison.OrdinalIgnoreCase));

    /// <summary>A &lt;leakagegroup&gt;'s leaks as GRT's XmlImportNode reads them: each
    /// &lt;var&gt; by trimmed name, lengths in mm whatever the unit says, unknown names ignored, junk = 0.</summary>
    public static List<Leak> ReadLeakage(XElement group)
    {
        var leaks = new List<Leak>();
        foreach (var e in group.Elements().Where(e => e.Name.LocalName.Equals("leakage", StringComparison.OrdinalIgnoreCase)))
        {
            var l = new Leak();
            foreach (var v in e.Elements("var"))
            {
                var s = ((string?)v.Attribute("value") ?? "").Trim();
                switch (((string?)v.Attribute("name") ?? "").Trim().ToLowerInvariant())
                {
                    case "type": l.Type = (int)Val(s); break;   // CInt truncates
                    case "name": l.Name = s; break;
                    case "descr": l.Descr = s; break;
                    case "position": l.Position = Val(s) / 1000; break;
                    case "width": l.Width = Val(s) / 1000; break;
                    case "height": l.Height = Val(s) / 1000; break;
                }
            }
            leaks.Add(l);
        }
        return leaks;
    }

    /// <summary>Custom ladder gaps in kg, in step order: the
    /// <c>mcstep</c> vars of a <c>&lt;laddersteps&gt;</c> element saved inside the load, or of the URL-encoded
    /// ladder file in an <c>&lt;input name="laddersteps"&gt;</c>. Empty when there are none; null when the
    /// encoded file can't be read.</summary>
    public static IReadOnlyList<double>? LadderSteps(XDocument doc)
    {
        var element = doc.Descendants().FirstOrDefault(e => IsLadderSteps(e.Name.LocalName));
        if (element is null)
        {
            var input = doc.Descendants("input").FirstOrDefault(e => IsLadderSteps((string?)e.Attribute("name") ?? ""));
            var value = (string?)input?.Attribute("value");
            if (string.IsNullOrWhiteSpace(value)) return [];
            try { element = ParseInner(Uri.UnescapeDataString(value)).Descendants().FirstOrDefault(e => IsLadderSteps(e.Name.LocalName)); }
            catch (XmlException) { return null; }
            if (element is null) return null;
        }
        return element.Elements("var")
            .Where(v => string.Equals((string?)v.Attribute("name"), "mcstep", StringComparison.OrdinalIgnoreCase))
            .Select(v => MassToKg(Val((string?)v.Attribute("value") ?? ""), (string?)v.Attribute("unit") ?? ""))
            .ToList();
    }

    /// <summary>The encoded ladder file comes from a shared load: a DOCTYPE (entity expansion) is refused, not expanded
    /// on every compute.</summary>
    static XDocument ParseInner(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), XmlSettings);
        return XDocument.Load(reader);
    }

    static bool IsLadderSteps(string name) => name.Equals("laddersteps", StringComparison.OrdinalIgnoreCase);

    /// <summary>REALbasic Val(): longest numeric prefix ("1.2.3" is 1.2), '.' decimal, &amp;h/&amp;o/&amp;b
    /// radix prefixes, 0 if none.</summary>
    public static double Val(string s)
    {
        s = s.Trim();
        if (s.Length > 1 && s[0] == '&' && "hHoObB".Contains(s[1])) return RadixVal(s);
        int n = 0;
        if (n < s.Length && (s[n] == '+' || s[n] == '-')) n++;
        bool dot = false;
        while (n < s.Length && (char.IsDigit(s[n]) || (s[n] == '.' && !dot)))
        {
            dot |= s[n] == '.';
            n++;
        }
        if (n < s.Length && (s[n] == 'e' || s[n] == 'E'))
        {
            int m = n + 1;
            if (m < s.Length && (s[m] == '+' || s[m] == '-')) m++;
            if (m < s.Length && char.IsDigit(s[m]))
            {
                while (m < s.Length && char.IsDigit(s[m])) m++;
                n = m;
            }
        }
        return double.TryParse(s.AsSpan(0, n), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    /// <summary>"&amp;hFF" etc.: digits of the radix after the prefix, 0 if none.</summary>
    static double RadixVal(string s)
    {
        int radix = char.ToLowerInvariant(s[1]) switch { 'h' => 16, 'o' => 8, _ => 2 };
        double v = 0;
        for (int i = 2; i < s.Length; i++)
        {
            int d = s[i] >= '0' && s[i] <= '9' ? s[i] - '0'
                  : s[i] >= 'a' && s[i] <= 'f' ? s[i] - 'a' + 10
                  : s[i] >= 'A' && s[i] <= 'F' ? s[i] - 'A' + 10 : 99;
            if (d >= radix) break;
            v = v * radix + d;
        }
        return v;
    }

    static bool Bool(string s) => s.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

    static void Caliber(Work w, string key, string v)
    {
        switch (key)
        {
            case "calibername": w.CaliberName = v; break;
            case "oal": w.oal = Val(v) / 1000; break;
            case "caselen": w.caselen = Val(v) / 1000; break;
            case "caselenl2": w.caselenL2 = Val(v) / 1000; break;
            case "casevol": w.casevol = Val(v) / 1e6; break;
            case "dz": w.Dz = Val(v) / 1000; break;
            case "aeff": w.Aeff = Val(v) / 1e6; break;
            case "pmaxzul": w.pMaxZul = Val(v); break;
            case "sebert": w.sebert = Val(v); break;
            case "ps": w.ps = Val(v); break;
            case "shotshell": w.isShotShell = Bool(v); break;
        }
    }

    static void Gun(Work w, string key, string v)
    {
        switch (key)
        {
            case "xe": w.xe = Val(v) / 1000; break;
            case "twistlen": w.twistlen = Val(v); break;
            case "mgun": w.mgun = Val(v); break;
            case "gjump": w.gjump = Val(v) / 1000; break;
        }
    }

    static void Projectile(Work w, string key, string v, string unit)
    {
        switch (key)
        {
            case "projectilename": w.BulletName = v; break;
            case "mp": w.mp = MassToKg(Val(v), unit); break;
            case "gdepth": w.gdepth = Val(v) / 1000; break;
            case "glen": w.gLen = Val(v) / 1000; break;
            case "gtailh": w.gtailh = Val(v) / 1000; break;
            case "gtaildiaa": w.gtaildiaA = Val(v) / 1000; break;
            case "gtaildiab": w.gtaildiaB = Val(v) / 1000; break;
            case "gtailtype": w.gtailtype = (int)Val(v); break;
            case "dbul": w.Dbul = Val(v) / 1000; break;
            case "gfriction": w.gfriction = Val(v); break;
        }
    }

    static void PropellantKey(Propellant p, string key, string v)
    {
        switch (key)
        {
            case "ba": p.Ba = Val(v); break;
            case "qex": p.Qex = Val(v); break;
            case "k": p.k = Val(v); break;
            case "eta": p.eta = Val(v); break;
            case "a0": p.a0 = Val(v); break;
            case "a1": p.a1 = Val(v); break;
            case "pn": p.pn = Val(v) > 0 ? Val(v) : 1; break;
            case "z1": p.z1 = Val(v); break;
            case "z2": p.z2 = Val(v); break;
            case "pc": p.pc = Val(v); break;
            case "pcd": p.pcd = Val(v); break;
            case "pt": p.pt = Val(v); break;
            case "tcc": p.tcc = Val(v); break;
            case "tch": p.tch = Val(v); break;
            case "mc": p.mc = Val(v) / 1000; break;
            case "laddercnt": p.laddercnt = (int)Val(v); break;
            case "laddermc": p.laddermc = Val(v) / 1000; break;
        }
    }

    /// <summary>True for the one input whose unit attribute XmlImport reads (projectile mp; the ladder steps' vars
    /// also carry theirs). Every other input is in GRT's fixed unit whatever its attribute says.</summary>
    public static bool ReadsUnit(string section, string name) =>
        section.Equals("projectile", StringComparison.OrdinalIgnoreCase) && name.Equals("mp", StringComparison.OrdinalIgnoreCase);

    /// <summary>Projectile mass and ladder steps: XmlImport honours the unit attribute (default g).</summary>
    static double MassToKg(double v, string unit) => unit.Trim().ToLowerInvariant() switch
    {
        "kg" => v,
        "mg" => v / 1e6,
        "gr" or "grain" => v * Units.Grain,
        "oz" => v * 0.028349523125,
        "lb" => v * 0.45359237,
        _ => v / 1000,
    };
}
