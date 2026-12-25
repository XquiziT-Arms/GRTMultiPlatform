// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>The load's lines at the top of the results list, each already with its unit.</summary>
public sealed record SynthReportHeader(string FileName, string Caliber, string Projectile, string Gdepth,
    string CaseVol, string CaseLen, string Oal, string Ps);

/// <summary>One tolerance-window row as typed: a number above 0 or "-"; the target only shows with a bound.</summary>
public sealed record SynthTolRow(string Target, string Min, string Max, string Unit)
{
    public static SynthTolRow From(string target, string min, string max, string unit)
    {
        static string Shown(string s) =>
            FieldViewModel.TryParse(s, out var v) && v > 0
                ? s.Trim() : "-";
        string lo = Shown(min), hi = Shown(max);
        return new(lo != "-" || hi != "-" ? Shown(target) : "-", lo, hi, unit);
    }
}

/// <summary>Parametric powder search's results list as plain text or HTML (from the header/table/foot
/// templates in Assets/PowderSearch). Ps and PMax are bar; Targets are the run's.</summary>
public sealed record PowderSearchReport(SynthReportHeader Header, IReadOnlyList<SynthTolRow> Tolerances,
    IReadOnlyList<SynthResultItem> Results, SynthTargets Targets, double Ps, double PMax, UnitSet Units, string Version)
{
    /// <summary>A result's diagram as PNG at the given pixel size, for the HTML's diagram cells; none without it.</summary>
    public Func<SynthResultItem, int, int, byte[]>? Picture { get; init; }

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_]+)\}");

    public string Title => Path.GetFileNameWithoutExtension(Header.FileName) + " - " + Strings.Get("Synth_Title");

    /// <summary>A result's 13 cells (diagram, propellant, mass, fill, p, v, E, burnt, efficiency, BT, BLT, recoil,
    /// notes) with their CSS class: "ok" for a targeted value in tolerance (✔), "warning" for one out of it (▲/▼).</summary>
    public IReadOnlyList<(string Text, string Class)> Cells(SynthResultItem item)
    {
        var r = item.Result;
        var m = item.Marks;
        var s = PowderSynthesis.Rounded(r, 0);
        bool arrow = false;

        (string, string) Marked(string text, SynthMark mark, double x, SynthBand band, bool floor = false)
        {
            if (mark.Out)
            {
                arrow = true;
                return ((floor || x < band.Min ? "▼" : "▲") + text, "warning");
            }
            return mark.Targeted ? (text + "✔", "ok") : (text, "");
        }
        string U(double v, Quantity q, string fmt) => Units.Result(q).FromBase(v).ToString(fmt, Inv);
        string Pct(double v) => (v * 100).ToString("0.0", Inv);
        string Ms(double v) => r.MuzzleTime > 0 ? v.ToString("0.0000", Inv) : "-";

        bool bltInvalid = m.Blt is { Targeted: false, Out: true };
        var cells = new List<(string, string)>
        {
            ("", ""), (item.Name, ""),
            (ResultView.ChargeNumber(item.ChargeKg, Units["charge", Quantity.Mass]), ""),
            Marked(Pct(r.LoadRatio), m.Lv, s.Lv, default, floor: true),
            Marked(U(r.MaxPressure, Quantity.Pressure, "0"), m.P, s.P, Targets.P),
            Marked(U(r.MuzzleVelocity, Quantity.Velocity, "0"), m.V, s.V, Targets.V),
            (U(r.MuzzleEnergy, Quantity.Energy, "0"), ""),
            Marked(Pct(r.z), m.Z, s.Z, default, floor: true),
            (Pct(r.Efficiency), ""),
            Marked(Ms(r.MuzzleTime), m.Bt, s.Bt, Targets.Bt),
            bltInvalid ? (Strings.Get("Synth_Invalid"), "warning") : Marked(Ms(r.BulletLeadTime10Pmax), m.Blt, s.Blt, Targets.Blt),
            (r.RecoilEnergy == 0 ? "-" : U(r.RecoilEnergy, Quantity.Energy, "0.00"), ""),
        };

        var notes = new List<string>();
        bool danger = false;
        if (r.MuzzleTime == 0) { notes.Add(Strings.Get("SynthRep_Useless")); danger = true; }
        else
        {
            switch (ResultView.Level(r, PMax))
            {
                case PressureLevel.OverMax: notes.Add(Strings.Get("SynthRep_OverMax")); danger = true; break;
                case PressureLevel.NearMax: notes.Add(Strings.Get("SynthRep_NearMax")); break;
            }
            if (r.LoadRatio > 1.03) notes.Add(Strings.Get("SynthRep_Press"));
            if (bltInvalid) notes.Add(Strings.Get("Synth_BltInvalid"));
            if (arrow) notes.Add(Strings.Get("SynthRep_OutOfSpec"));
        }
        cells.Add((string.Join(", ", notes), danger ? "warning" : ""));
        return cells;
    }

    public string ToText()
    {
        var sb = new StringBuilder(Fill(Template("header.txt"), Labels(pad: true), text: true));
        sb.Append('\n');
        var unitsRow = new[]
        {
            "", Units["charge", Quantity.Mass].Label, "%", Unit(Quantity.Pressure), Unit(Quantity.Velocity),
            Unit(Quantity.Energy), "%", "%", "ms", "ms", Unit(Quantity.Energy),
        };
        var rows = new List<IReadOnlyList<string>> { Strings.Get("SynthRep_TextTitles").Split(';'), unitsRow };
        rows.AddRange(Results.Select(i => Cells(i).Skip(1).Select(c => c.Text).ToList()));
        foreach (var line in Columns(rows)) sb.Append(line).Append('\n');
        return sb.ToString();
    }

    public string ToHtml()
    {
        var sb = new StringBuilder(Fill(Template("header.html"), Labels(pad: true), text: false));
        sb.Append('\n');

        var titles = Strings.Get("SynthRep_HtmlTitles").Split(';');
        string?[] units =
        [
            null, null, Units["charge", Quantity.Mass].Label, "%", Unit(Quantity.Pressure), Unit(Quantity.Velocity),
            Unit(Quantity.Energy), "%", "%", "ms", "ms", Unit(Quantity.Energy), null,
        ];
        var heads = titles.Select((t, i) => (i.ToString(Inv), Esc(t) + (units[i] is { } u ? "<span class=\"unit\">" + Esc(u) + "</span>" : "")))
            .ToDictionary(p => p.Item1, p => p.Item2);
        sb.Append(Placeholder.Replace(Template("table.html"), x => heads[x.Groups[1].Value])).Append('\n');

        foreach (var item in Results)
        {
            sb.Append("<tr>");
            var cells = Cells(item);
            for (int i = 0; i < cells.Count; i++)
            {
                string kind = i == 0 ? "pic" : i is 1 or 12 ? "txt" : "num";
                string body = i == 0 && Picture != null ? Diagram(item) : Esc(cells[i].Text);
                sb.Append($"<td class=\"{(kind + " " + cells[i].Class).Trim()}\">{body}</td>");
            }
            sb.Append("</tr>\n");
        }
        sb.Append(Template("foot.html").TrimEnd('\n')).Append('\n');
        return sb.ToString();
    }

    /// <summary>The diagram cell: a 140×100 thumbnail that the page's script enlarges to 700×500 on click, with the
    /// powder's name under the large picture.</summary>
    string Diagram(SynthResultItem item) =>
        "<figure class=\"thumb\" tabindex=\"0\">" +
        Img(Picture!(item, 140, 100), 140, 100, Strings.Get("Synth_ShowDiagramAlt"), "small") +
        "<figcaption>" + Img(Picture(item, 700, 500), 700, 500, "", null) + "<br>" + Esc(item.Name) + "</figcaption></figure>";

    static string Img(byte[] png, int w, int h, string alt, string? cls) =>
        "<img" + (cls != null ? $" class=\"{cls}\"" : "") + $" width=\"{w}\" height=\"{h}\" src=\"data:image/png;base64," +
        Convert.ToBase64String(png) + "\" alt=\"" + Esc(alt) + "\">";

    /// <summary>Text columns: the first left-aligned, the middle ones centered, the last as is; two spaces apart.</summary>
    public static IReadOnlyList<string> Columns(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        int n = rows.Max(r => r.Count);
        var widths = Enumerable.Range(0, n).Select(c => rows.Max(r => c < r.Count ? r[c].Length : 0)).ToArray();
        return rows.Select(r => string.Join("  ", Enumerable.Range(0, n).Select(c =>
        {
            string s = c < r.Count ? r[c] : "";
            return c == 0 ? s.PadRight(widths[c]) : c == n - 1 ? s : Centre(s, widths[c]);
        })).TrimEnd()).ToList();
    }

    /// <summary>Centered in width; an odd space goes to the right.</summary>
    public static string Centre(string s, int width)
    {
        int pad = Math.Max(0, width - s.Length);
        return new string(' ', pad / 2) + s + new string(' ', pad - pad / 2);
    }

    string Unit(Quantity q) => Units.Result(q).Label;

    Dictionary<string, string> Labels(bool pad)
    {
        string[] group1 = ["lblFile", "lblCaliber", "lblProjectile", "lblSeating", "lblCase", "lblOal", "lblPs"];
        string[] keys1 = ["SynthRep_File", "SynthRep_Caliber", "SynthRep_Projectile", "SynthRep_Seating", "SynthRep_Case",
            "SynthRep_Oal", "SynthRep_Ps"];
        string[] group2 = ["lblTolWindow", "lblP", "lblV", "lblBt", "lblBlt", "lblLv", "lblZ"];
        string[] keys2 = ["SynthRep_TolWindow", "SynthRep_P", "SynthRep_V", "SynthRep_Bt", "SynthRep_Blt", "SynthRep_Lv",
            "SynthRep_Z"];

        var d = new Dictionary<string, string>
        {
            ["title"] = Title, ["version"] = Version, ["heading"] = Strings.Get("SynthRep_Heading"),
            ["colTarget"] = Strings.Get("SynthRep_Target"), ["colMin"] = Strings.Get("SynthRep_Min"),
            ["colMax"] = Strings.Get("SynthRep_Max"), ["colUnit"] = Strings.Get("SynthRep_Unit"),
            ["warnTitle"] = Strings.Get("SynthRep_WarnTitle"), ["warnText"] = Strings.Get("SynthRep_WarnText"),
            ["filename"] = Header.FileName, ["calibername"] = Header.Caliber, ["projectilename"] = Header.Projectile,
            ["gdepth"] = Header.Gdepth, ["casevol"] = Header.CaseVol, ["caselen"] = Header.CaseLen, ["oal"] = Header.Oal,
            ["ps"] = Header.Ps,
        };
        void Group(string[] names, string[] keys)
        {
            var texts = keys.Select(Strings.Get).ToArray();
            int w = pad ? texts.Max(t => t.Length) : 0;
            for (int i = 0; i < names.Length; i++) d[names[i]] = texts[i].PadRight(w);
        }
        Group(group1, keys1);
        Group(group2, keys2);

        string Cols(params string[] v) => string.Join(" ", v.Take(3).Select(x => Centre(x, 8))) + " " + v[3];
        d["tolTitle"] = Cols(d["colTarget"], d["colMin"], d["colMax"], d["colUnit"]);
        for (int i = 0; i < Tolerances.Count; i++)
        {
            var t = Tolerances[i];
            d[$"tol{i}"] = Cols(t.Target, t.Min, t.Max, t.Unit);
            d[$"t{i}target"] = t.Target;
            d[$"t{i}min"] = t.Min;
            d[$"t{i}max"] = t.Max;
            d[$"t{i}unit"] = t.Unit;
        }
        return d;
    }

    static string Fill(string template, Dictionary<string, string> values, bool text)
    {
        var css = text ? "" : Template("style.css");
        var filled = Placeholder.Replace(template, m => m.Groups[1].Value == "css" && !text
            ? css
            : text ? values[m.Groups[1].Value] : Esc(values[m.Groups[1].Value]));
        return text ? string.Join("\n", filled.Split('\n').Select(l => l.TrimEnd())) : filled;
    }

    static string Esc(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

    static string Template(string name)
    {
        using var s = typeof(PowderSearchReport).Assembly.GetManifestResourceStream("GRTMultiPlatform.PowderSearch." + name)
            ?? throw new InvalidOperationException("missing template " + name);
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd().Replace("\r\n", "\n");
    }
}
