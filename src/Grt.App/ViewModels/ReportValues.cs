// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.RegularExpressions;
using Grt.App.Fields;
using Grt.Core;
using Grt.Core.Report;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>The values behind GRT's report pragmas: <c>file.*</c>, <c>result.*</c>
/// and <c>work.*</c>, case-insensitive, for the selected ladder curve. Argument "fmt unit": fmt is a Xojo mask,
/// unit a display unit symbol; without them the user's unit and the results view's decimals. Anything unknown
/// or not computed yet → "". GMP's designed reports use <c>caliber.*</c>, <c>gun.*</c>, <c>projectile.*</c>,
/// <c>propellant.*</c> (an input) and <c>results.*</c> (a Results panel value), shown as the panels show them; their
/// argument is a number of decimals. <c>gmp.tabs</c> and <c>gmp.notes</c> print the tabs (notes) ticked Show in
/// report; <c>gmp.tabs("newpage")</c> starts each tab after the first on a new printed page.</summary>
public sealed partial class ReportValues
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    readonly LoadDocument _doc;
    readonly ComputeOutcome? _outcome;
    readonly UnitSet _units;
    readonly LadderStep? _step;

    public ReportValues(LoadDocument doc, ComputeOutcome? outcome, UnitSet units)
    {
        _doc = doc;
        _outcome = outcome;
        _units = units;
        _step = outcome?.Steps.FirstOrDefault(s => s.Index == doc.CurveFocusIdx - 1);
    }

    Result? Selected => _step?.Result ?? _outcome?.Main;

    public string? Get(string source, string property, string? argument)
    {
        string? fmt = null, unit = null;
        if (argument?.Trim() is { Length: > 0 } a)
        {
            int sp = a.IndexOf(' ');
            fmt = sp < 0 ? a : a[..sp];
            unit = sp < 0 ? null : a[(sp + 1)..].Trim();
            if (unit == "%") { fmt += "%"; unit = null; }
            if (unit?.Length == 0) unit = null;
        }
        return source.ToLowerInvariant() switch
        {
            "file" => File(property.ToLowerInvariant()),
            "result" => ResultValue(property.ToLowerInvariant(), argument, fmt, unit),
            "work" => Work(property, fmt, unit),
            "caliber" or "gun" or "projectile" or "propellant" => Field(source.ToLowerInvariant(), property, Decimals(argument)),
            "results" => Selected is { } r ? ResultView.Value(property, r, _units, Decimals(argument)) : "",
            "gmp" => property.ToLowerInvariant() switch { "tabs" => MarkedTabs(argument), "notes" => MarkedNotes(argument), "pictures" => MarkedPictures(), _ => "" },
            _ => "",
        };
    }

    /// <summary>A report page with its pragmas filled. GRT's pages carry an empty CBTO row to write in by hand;
    /// GMP fills it when CBTO is entered, and fills an empty BBTO, Primer or Brass row the same way. A page without a
    /// BBTO row of its own gets one under the CBTO row when BBTO is entered. GMP's Primer / Type and Brass / Type go
    /// under the propellant row when entered, unless the page has a row of its own (no second, empty row). The
    /// barrel round count and tuner setting go under the CBTO row (and its BBTO row) the same way.</summary>
    public string Expand(string page)
    {
        page = InfoRows(page);
        foreach (var name in new[] { "bbto", "cbto", "primer", "brass", "roundcount", "tuner" }) page = FillBlank(page, name);
        var text = PragmaExpander.Expand(BarrelRows(page), Get);
        // BNP1 numbers never pass for GRT's: the page, its print and its PDF open with the model (nothing in GRT mode)
        return Selected is { ModelLabel.Length: > 0 } r ? "//" + ResultView.ModelText(r.ModelLabel) + "//\n\n" + text : text;
    }

    /// <summary>Fills the page's first empty row for the value <paramref name="name"/> with it when entered.
    /// The CBTO row also gets a BBTO row under it when BBTO is entered and the page has none.</summary>
    string FillBlank(string page, string name)
    {
        bool addBbto = name == "cbto" && Has("bbto") && !HasOwnRow(page, "BBTO", "bbto"), done = false;
        return BlankRow().Replace(page, m =>
        {
            if (WorkName(m.Groups["label"].Value) != name || done) return m.Value;
            done = true;
            string pipes = m.Groups["pipes"].Value;
            string value = Has(name) ? "  ~~work." + name + "~~  " : m.Groups["blank"].Value;
            string bbto = addBbto ? m.Groups["nl"].Value + "|  BBTO  |  ~~work.bbto~~  " + pipes : "";
            return m.Groups["head"].Value + value + pipes + bbto;
        });
    }

    /// <summary>The value a blank row's label names: cbto, bbto, primer, brass, roundcount or tuner.</summary>
    static string WorkName(string label) => label.ToLowerInvariant() switch
    {
        var l when l.Contains("round") => "roundcount",
        var l when l.Contains("tuner") => "tuner",
        var l => l,
    };

    const string RoundCountLabel = @"(?:Barrel[ \t]+)?Round[ \t]+count", TunerLabel = @"(?:Barrel[ \t]+)?Tuner(?:[ \t]+setting)?";

    [GeneratedRegex(@"(?<=^|[\r\n])(?<head>\|[ \t]+(?<label>CBTO|BBTO|Primer|Brass|" + RoundCountLabel + "|" + TunerLabel + @")(?:[ \t]*/[ \t]*Type)?[ \t]+\|)(?<blank>[ \t]+)(?<pipes>\|+)[ \t]*(?=(?<nl>\r\n|\r|\n|$))", RegexOptions.IgnoreCase)]
    private static partial Regex BlankRow();

    /// <summary>The page has its own row for a value: a row with that label, or the value's pragma.</summary>
    static bool HasOwnRow(string page, string label, string work) =>
        page.Contains("~~work." + work + "~~", StringComparison.OrdinalIgnoreCase)
        || Regex.IsMatch(page, @"(?:^|[\r\n])\|[ \t]+" + label + @"\b", RegexOptions.IgnoreCase);

    /// <summary>Primer, then Brass, under the propellant row: each when entered and the page has no row of its own.</summary>
    string InfoRows(string page)
    {
        var names = new[] { "primer", "brass" }.Where(n => Has(n) && !HasOwnRow(page, n, n)).ToList();
        return names.Count == 0 ? page : PropellantRow().Replace(page, m => m.Value + string.Concat(names.Select(n =>
            m.Groups["nl"].Value + "|  " + Strings.Get("Field_propellant_" + n) + "  |  ~~work." + n + "~~  " + m.Groups["pipes"].Value)), 1);
    }

    /// <summary>Barrel round count, then tuner setting, under the CBTO row (and the BBTO row right under it), by the
    /// user's own names: each when entered and the page has no row of its own. A page without a CBTO row gets none (the
    /// pragmas still work).</summary>
    string BarrelRows(string page)
    {
        var names = new[] { ("roundcount", RoundCountLabel), ("tuner", TunerLabel) }
            .Where(n => Has(n.Item1) && !HasOwnRow(page, n.Item2, n.Item1)).Select(n => n.Item1).ToList();
        return names.Count == 0 ? page : CbtoRows().Replace(page, m => m.Value + string.Concat(names.Select(n =>
            m.Groups["nl"].Value + "|  " + UserFields.Label(n).Replace('|', '/').Replace("~~", "~") + "  |  ~~work." + n + "~~  " + m.Groups["pipes"].Value)), 1);
    }

    [GeneratedRegex(@"(?<=^|[\r\n])\|[ \t]+CBTO\b[^\r\n]*?(?<pipes>\|+)[ \t]*(?:(?:\r\n|\r|\n)\|[ \t]+BBTO\b[^\r\n]*)?(?=(?<nl>\r\n|\r|\n|$))", RegexOptions.IgnoreCase)]
    private static partial Regex CbtoRows();

    [GeneratedRegex(@"(?<=^|[\r\n])\|[ \t]+Propellant[ \t]+\|[^\r\n|]*~~work\.PropellantName~~[^\r\n|]*(?<pipes>\|+)[ \t]*(?=(?<nl>\r\n|\r|\n|$))")]
    private static partial Regex PropellantRow();

    /// <summary>A GMP-only value the user has entered: primer, brass, round count or tuner text, or a length (cbto, bbto) above zero.</summary>
    bool Has(string name) => name switch
    {
        "primer" or "brass" => Text("propellant", name).Length > 0,
        "roundcount" or "tuner" => Text("gun", name).Length > 0,
        _ => Entered(name),
    };

    /// <summary>A GMP-only length (cbto, bbto) the user has entered (above zero).</summary>
    bool Entered(string name) =>
        double.TryParse(_doc.Get("projectile", name), NumberStyles.Float, Inv, out var v) && v > 0;

    string File(string p) => p switch
    {
        "name" => _doc.Path is { } path ? Path.GetFileName(path) : _doc.Caption,
        "caption" => _doc.Caption,
        "path" => _doc.Path ?? "",
        _ => "",
    };

    string ResultValue(string p, string? argument, string? fmt, string? unit)
    {
        switch (p)
        {
            case "tabs": return Tabs();
            case "notes": return string.Join("\n", Notes().Select(n => n.Text.Trim()).Where(t => t.Length > 0));
            case "note":
                var title = argument?.Trim() ?? "";
                return string.Join("\n", Notes().Where(n => string.Equals(n.Title.Trim(), title, StringComparison.OrdinalIgnoreCase))
                    .Select(n => n.Text.Trim()));
        }
        if (Selected is not { } r || !ResultView.HasNumbers(r)) return "";
        return p switch
        {
            "maxpressure" or "pmax" => Num(r.MaxPressure, _units.Result(Quantity.Pressure), fmt, unit),
            "muzzlepressure" or "p0" => Num(r.MuzzlePressure, _units.Result(Quantity.Pressure), fmt, unit),
            "muzzleenergy" or "e0" => Num(r.MuzzleEnergy, _units.Result(Quantity.Energy), fmt, unit),
            "muzzlevelocity" or "v0" => Num(r.MuzzleVelocity, _units.Result(Quantity.Velocity), fmt, unit),
            "outflowvelocity" => Num(r.OutflowVelocity, _units.Result(Quantity.Velocity), fmt, unit),
            "muzzlerpm" => Plain(r.MuzzleRPM, fmt ?? "0", "rpm"),
            "barreltime" or "bt" or "muzzletime" => Plain(r.MuzzleTime, fmt ?? "0.0000", "ms"),
            "bulletleadtime" or "blt" or "muzzletime10" => Plain(r.BulletLeadTime10Pmax, fmt ?? "0.0000", "ms"),
            "obt" => Plain(r.OptimalBarrelTime, fmt ?? "0.0000", "ms"),
            "loadratio" or "lv" => Plain(r.LoadRatio, fmt ?? "0.0%", ""),
            "burnratio" or "z" => Plain(r.z, fmt ?? "0.0%", ""),
            "burnouttime" => Burnout(r) is { } bt ? Plain(bt.time, fmt ?? "0.0000", "ms") : "N/A",
            "burnoutpos" => Burnout(r) is { } bp ? Num(bp.xp, _units.Result(Quantity.Length), fmt, unit) : "N/A",
            "efficiency" => Plain(r.Efficiency, "-#.0%", ""),
            "ipscfactor" => Plain(r.IPSCFaktor, "-#", ""),
            "mipfactor" => Plain(r.MIPFaktor, "-#", ""),
            "factors" => Plain(r.IPSCFaktor, "-#", "") + " / " + Plain(r.MIPFaktor, "-#", ""),
            "recoilenergy" => HasGun ? Num(r.RecoilEnergy, _units.Result(Quantity.Energy), fmt, unit) : "",
            "recoilvelocity" => HasGun ? Num(r.RecoilVelocity, _units.Result(Quantity.Velocity), fmt, unit) : "",
            "recoilforce" => HasGun ? Num(r.RecoilForce, _units.Result(Quantity.Force), fmt, unit) : "",
            "impulse" => HasGun ? Num(r.RecoilImpulse, _units.Result(Quantity.Impulse), fmt, unit) : "",
            "impulseprojectile" => HasGun ? Num(r.RecoilImpulseProjectile, _units.Result(Quantity.Impulse), fmt, unit) : "",
            "impulsepropellant" => HasGun ? Num(r.RecoilImpulsePropellant, _units.Result(Quantity.Impulse), fmt, unit) : "",
            _ => "",
        };
    }

    static ResultPoint? Burnout(Result r) =>
        r.BurnoutInBarrel && r.PointIdxBurnout >= 0 && r.PointIdxBurnout < r.Points.Count ? r.Points[r.PointIdxBurnout] : null;

    bool HasGun => double.TryParse(_doc.Get("gun", "mgun"), NumberStyles.Float, Inv, out var m) && m > 0;

    IEnumerable<NoteTab> Notes() => LoadAppendix.Read(_doc).OfType<NoteTab>();

    /// <summary>GRT's result.Tabs: each Note and Measurement tab shown in the report, as a level-3 heading and
    /// its text. A measurement prints GRT's table per charge shown in the report (showinreport): name and charge, its
    /// note, one row per shot, excluded or not (pressure blank when not measured), each followed by the shot's tracking
    /// diagram when it is to be shown in the report, then AVG/SD/ES/Minimum/Maximum (the pressure row only when
    /// measured). GMP: the shot rows print only while the charge's Show Shots is on (expanded) and
    /// the stats only while its Show Summary is on (sourceoptions ShowSummary), as the tab shows them; GRT printed both always.
    /// The list's Show Tracking Diagram does not apply.</summary>
    string Tabs() => string.Join("\n", LoadAppendix.Read(_doc).Where(t => t.ShowInReport).Select(t => t switch
    {
        NoteTab n => "====" + n.Title + "====\n" + DokuParser.KeepLineBreaks(n.Text),
        MeasurementTab m => "====" + m.Title + "====\n"
            + string.Concat(m.Charges.Select((c, i) => c.ShowInReport ? ChargeTable(m.Id, i, c) : "")),
        _ => null,
    }).OfType<string>());

    /// <summary>GMP's gmp.tabs: every tab ticked Show in report, in tab order, under its title: a note's text, a
    /// measurement's tables as <see cref="Tabs"/>, a picture tab's pictures (by tab and place; other files skipped), a
    /// shot group tab's picture with its groups drawn on it (a picture or shot group tab without a picture prints
    /// nothing). With the argument <c>newpage</c> a page break goes between the tabs that print, none before the first.</summary>
    string MarkedTabs(string? argument) => string.Join(
        string.Equals(argument?.Trim(), Grt.App.Reports.ReportItemCatalog.NewPageArgument, StringComparison.OrdinalIgnoreCase)
            ? "\n\n~~PrinterPageBreak~~\n\n" : "\n\n",
        LoadAppendix.Read(_doc).Where(t => t.ShowInReport).Select(t => t switch
    {
        NoteTab n => Heading(n) + DokuParser.KeepLineBreaks(n.Text),
        MeasurementTab m => Heading(m) + string.Concat(m.Charges.Select((c, i) => c.ShowInReport ? ChargeTable(m.Id, i, c) : "")),
        GalleryTab g => Pictures(g),
        ShotGroupTab s => ShotGroupPicture(s),
        _ => null,
    }).OfType<string>().Select(s => s.TrimEnd('\n')).Where(s => s.Length > 0));

    /// <summary>GMP's gmp.pictures: the Picture tabs ticked Show in report, as <see cref="MarkedTabs"/> prints
    /// them, and the Shot group tabs ticked: a shot group is a picture too.</summary>
    string MarkedPictures() => string.Join("\n\n", LoadAppendix.Read(_doc).Where(t => t.ShowInReport).Select(t => t switch
    {
        GalleryTab g => Pictures(g),
        ShotGroupTab s => ShotGroupPicture(s),
        _ => null,
    }).OfType<string>().Select(s => s.TrimEnd('\n')));

    /// <summary>The image markup of a Shot group tab's picture: GMP's appendix.ShotGroup.png by the tab's hidden
    /// ID, as the tracking diagram names its tab; its own Show in report box alone decides, not the Picture tab the
    /// picture came from. Null without a picture.</summary>
    static string? ShotGroupPicture(ShotGroupTab s) =>
        s.HasPicture ? Heading(s) + "{{" + ShotGroupImage + "?appendixID=" + s.Id.ToString(Inv) + "}}\n\n" : null;

    /// <summary>GMP's report image of a Shot group tab: the picture with the groups drawn on it, as the tab shows it.</summary>
    public const string ShotGroupImage = "appendix.ShotGroup.png";

    /// <summary>A picture tab under its title: its pictures by tab and place (other files skipped). Null without a
    /// picture, so no title stands alone.</summary>
    static string? Pictures(GalleryTab g)
    {
        var pictures = string.Concat(g.Items.Select((p, i) => p.IsPicture
            ? "{{result.picture." + (Grt.App.Reports.ReportItemCatalog.Printable(p.Name) ? p.Name : "picture")
              + "?appendixID=" + g.Id.ToString(Inv) + "&group=" + i.ToString(Inv) + "}}\n\n"
            : ""));
        return pictures.Length > 0 ? Heading(g) + pictures : null;
    }

    static string Heading(AppendixTab t) => t.Title.Trim().Length == 0 ? "" : "====" + Raw(t.Title) + "====\n";

    /// <summary>GMP's gmp.notes: the notes ticked Show in report, with their line breaks. The argument is the
    /// design's label (URI-escaped), printed bold above them; no ticked note prints nothing, label too.</summary>
    string MarkedNotes(string? label)
    {
        var notes = string.Join("\n\n", Notes().Where(n => n.ShowInReport && n.Text.Trim().Length > 0)
            .Select(n => DokuParser.KeepLineBreaks(n.Text.Trim())));
        if (notes.Length == 0 || string.IsNullOrEmpty(label)) return notes;
        return "**" + Raw(Uri.UnescapeDataString(label)) + "**\n\n" + notes;
    }

    string ChargeTable(long tabId, int group, Charge c)
    {
        var vel = _units.Result(Quantity.Velocity);   // the units the measurement tab shows
        var pres = _units.Result(Quantity.Pressure);
        var mass = _units["charge", Quantity.Mass];
        var sb = new System.Text.StringBuilder();
        sb.Append("**").Append(Raw(c.Name));
        if (c.MassKg > 0) sb.Append(": ").Append(ResultView.Charge(c.MassKg, mass));
        sb.Append("**\n\n");
        if (c.Note.Trim().Length > 0) sb.Append(Raw(c.Note.Trim())).Append("\n\n");
        if (c.Expanded) ShotRows(sb, tabId, group, c, vel, pres);   // Show Shots, as the tab
        // the velocity row only when a shot has one, as the pressure row; neither, or Show Summary off, no stats
        var included = c.Shots.Where(s => !s.Excluded).ToList();
        bool velocities = included.Any(s => c.Velocity(s) > 0), pressures = included.Any(s => s.PressureBar > 0);
        if (!c.ShowStats || ChargeStats.For(c, null) is not { } st || !(velocities || pressures))
            return c.Expanded ? sb.Append('\n').ToString() : sb.ToString();
        if (c.Expanded) sb.Append('\n');
        sb.Append(Row('^', "", Strings.Get("Report_Avg"), Strings.Get("Report_Sd"), Strings.Get("Report_Es"),
            Strings.Get("Report_Min"), Strings.Get("Report_Max")));
        if (velocities) sb.Append(StatRow(Strings.Get("Report_Velocity"), st.Velocity, vel));
        if (pressures) sb.Append(StatRow(Strings.Get("Appendix_Pressure"), st.Pressure, pres));
        return sb.Append('\n').ToString();
    }

    /// <summary>A charge's shot table (its Show Shots on): one row per shot, excluded or not, each followed by the
    /// shot's tracking diagram when it is to be shown in the report.</summary>
    static void ShotRows(System.Text.StringBuilder sb, long tabId, int group, Charge c, UnitDef vel, UnitDef pres)
    {
        sb.Append(Row('^', Strings.Get("Report_Shot"), Strings.Get("Report_Velocity"), Strings.Get("Appendix_Pressure"), Strings.Get("Appendix_Note")));
        for (int i = 0; i < c.Shots.Count; i++)
        {
            var s = c.Shots[i];
            // a LabRadar series: the column in use; blank when the shot has none, or no velocity (like pressure)
            var v = c.Velocity(s) is { } ms and > 0 ? MeasurementTabViewModel.One(vel, ms) : "";
            sb.Append(Row('|', s.Name.Length > 0 ? Raw(s.Name) : (i + 1).ToString(Inv), v,
                s.PressureBar != 0 ? MeasurementTabViewModel.Whole(pres, s.PressureBar) : "", Raw(s.Note)));
            // GRT: |{{~~appendix.MeasurementTrackDiagram.png~~?100%&appendixID=..}}||||||, one cell across the table.
            // The name goes in plain: our pragmas are filled in one pass, so ~~…~~ inside a value would stay.
            if (s.ShowTrackDiagramInReport && s.Track.Count > 0)
                sb.Append("|  {{appendix.MeasurementTrackDiagram.png?100%&appendixID=").Append(tabId.ToString(Inv))
                    .Append("&group=").Append(group.ToString(Inv)).Append("&shot=").Append(i.ToString(Inv)).Append("}}  ||||\n");
        }
        // GMP: the Note column runs to the right margin, room to write in by hand
        sb.Append("~~~>\n");
    }

    static string StatRow(string label, Stat s, UnitDef unit) =>
        "^  " + label + "  " + Row('|', MeasurementTabViewModel.One(unit, s.Avg), s.Sd is { } sd ? MeasurementTabViewModel.One(unit, sd) : "-",
            MeasurementTabViewModel.One(unit, s.Es), MeasurementTabViewModel.One(unit, s.Min), MeasurementTabViewModel.One(unit, s.Max));

    /// <summary>One table row; every cell padded on both sides (centered, and never empty, which would span).</summary>
    static string Row(char sep, params string[] cells) => sep + string.Concat(cells.Select(c => "  " + c + "  " + sep)) + "\n";

    /// <summary>User text kept as written (no markup, no cell breaks).</summary>
    static string Raw(string text) => Grt.App.Reports.ReportDesignMarkup.Literal(text);

    string Work(string name, string? fmt, string? unit)
    {
        switch (name.ToLowerInvariant())
        {
            case "projectilename":
                return Text("projectile", "ProjectileName") is { Length: > 0 } pn ? pn
                    : Join(Text("projectile", "mname"), Text("projectile", "pname"));
            case "propellantname":
                return Join(Text("propellant", "mname"), Text("propellant", "pname"));
            case "ifladder":
                return _outcome is { Steps.Count: > 0 } ? Strings.Get("Result_LadderNote").Trim() : "";
            case "ladderlist":
                if (_outcome is not { Steps.Count: > 0 } o) return Work("mc", fmt, unit);
                var charges = new[] { o.MainChargeKg }.Concat(o.Steps.Select(s => s.ChargeKg)).ToList();
                int focus = _doc.CurveFocusIdx;
                return string.Join(", ", charges.Select((kg, i) =>
                {
                    var text = Charge(kg, fmt, unit);
                    return i == focus ? "__**" + text + "**__" : text;
                }));
            case "mc":
                if (_step != null) return Charge(_step.ChargeKg, fmt, unit);
                break;
            case "primer" or "brass":
                return Raw(Text("propellant", name));
            case "roundcount":
                return Text("gun", "roundcount");
            case "tuner":
                return Raw(Text("gun", "tuner"));
            case "cbto" or "bbto":
                if (!Entered(name.ToLowerInvariant())) return "";
                break;
            case "gdepthc":
                return GuidedSeatingDepth(fmt, unit);
            case "vb":
                return EffCaseVolume(fmt, unit);
        }
        var def = FieldCatalog.Groups.SelectMany(g => g.Fields)
            .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (def == null) return "";
        if (def.Kind == FieldKind.Text) return _doc.Get(def.Section, def.Name) ?? "";
        var field = new FieldViewModel(_doc, def, () => _units);
        // a tcc or tch of 0 shows empty in the grid (the standard value grayed); the report prints the file's 0, as GRT's
        if (field.UsesStandard) return fmt != null ? Plain(0, fmt, "") : "0";
        if (field.Text.Length > 0 && field.BaseValue is { } v)
        {
            // GRT: the field's own ruler unit, or the argument's; without a format the unit's report mask.
            if (field.DisplayUnit is { } du) return Num(v, du, fmt, unit, ReportMask.For);
            if (fmt != null) return Plain(v, fmt, "");
        }
        return $"{field.Text} {field.UnitLabel}".Trim();
    }

    /// <summary>GRT's work.gdepthc: a length as the others print, no percentage; blank without a
    /// seating depth.</summary>
    string GuidedSeatingDepth(string? fmt, string? unit)
    {
        double? Base(string section, string name) =>
            new FieldViewModel(_doc, FieldCatalog.Groups.Single(g => g.Section == section).Fields.Single(f => f.Name == name), () => _units).BaseValue;
        if (Base("projectile", "gdepth") is not double gdepth) return "";
        var v = Geometry.GuidedSeatingDepth(gdepth, (int)(Base("projectile", "gTailType") ?? 0), Base("projectile", "gtailh") ?? 0);
        v = GridRows.NeckCapped(v, Base("caliber", "caselen") ?? 0, _doc.CaselenL2());   // as the panel shows it
        return Num(v, _units["gdepthc", Quantity.Length], fmt, unit, ReportMask.For);
    }

    /// <summary>The eff. case volume as the panel works it out, in its ruler's unit;
    /// blank without a case volume.</summary>
    string EffCaseVolume(string? fmt, string? unit)
    {
        double? Base(string section, string name) =>
            new FieldViewModel(_doc, FieldCatalog.Groups.Single(g => g.Section == section).Fields
                .Single(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)), () => _units).BaseValue;
        if (Base("caliber", "casevol") is not double casevol) return "";
        var v = Geometry.VbSeated(casevol, Base("projectile", "Dbul") ?? 0, Base("projectile", "gdepth") ?? 0,
            Base("projectile", "gTailDiaA") ?? 0, Base("projectile", "gTailDiaB") ?? 0, Base("projectile", "gtailh") ?? 0,
            (int)(Base("projectile", "gTailType") ?? 0));
        return double.IsFinite(v) ? Num(v, GridRows.EffCaseVolumeUnit(_units), fmt, unit, ReportMask.For) : "";
    }

    static int? Decimals(string? argument) =>
        int.TryParse(argument?.Trim(), NumberStyles.None, Inv, out var d) ? d : null;

    /// <summary>An input as its panel shows it (value and unit), or with <paramref name="decimals"/> decimals: text as
    /// written, a flag yes/no, a choice by its name, CBTO/BBTO blank when not entered, the charge the focused ladder
    /// step's.</summary>
    string Field(string section, string name, int? decimals)
    {
        var def = FieldCatalog.Groups.FirstOrDefault(g => g.Section == section)?.Fields
            .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        if (def == null) return "";
        if (def.Kind == FieldKind.Text) return Raw(Text(def.Section, def.Name));
        if (section == "projectile" && def.Name is "cbto" or "bbto" && !Entered(def.Name)) return "";
        var field = new FieldViewModel(_doc, def, () => _units);
        if (field.IsFlag) return Strings.Get(field.IsChecked ? "Yes" : "No");
        if (field.Choices is { } choices && !def.ChoicesAreCounts)
            return field.ChoiceIndex is var i && i >= 0 && i < choices.Count ? choices[i] : field.Text;
        if (field.Text.Length == 0) return "";
        double? value = section == "propellant" && def.Name == "mc" && _step != null ? _step.ChargeKg : field.BaseValue;
        if (value is not { } v) return $"{field.Text} {field.UnitLabel}".Trim();
        var shown = decimals is { } d
            ? (field.DisplayUnit is { } du ? du.FromBase(v) : v).ToString(ResultView.DecimalsMask(d), Inv)
            : field.ShowBase(v);
        return $"{shown} {field.UnitLabel}".Trim();
    }

    string Charge(double kg, string? fmt, string? unit) =>
        fmt == null && unit == null ? ResultView.Charge(kg, _units) : Num(kg, _units["charge", Quantity.Mass], fmt, unit);

    string Text(string section, string name) => (_doc.Get(section, name) ?? "").Trim();
    static string Join(params string[] parts) => string.Join(" ", parts.Where(p => p.Length > 0));

    /// <summary>A base-unit value in <paramref name="unit"/> (when it is a unit of the same quantity) or
    /// <paramref name="fallback"/>, formatted with <paramref name="fmt"/>, else <paramref name="defaultMask"/>'s
    /// mask for the unit, else the unit's decimals.</summary>
    static string Num(double value, UnitDef fallback, string? fmt, string? unit, Func<UnitDef, string>? defaultMask = null)
    {
        var u = UnitCatalog.Find(unit) is { } found && found.Quantity == fallback.Quantity ? found : fallback;
        var mask = fmt ?? defaultMask?.Invoke(u) ?? (u.Decimals > 0 ? "0." + new string('0', u.Decimals) : "0");
        return Plain(u.FromBase(value), mask, FileUnits.Pretty(u.Symbol));
    }

    static string Plain(double value, string mask, string symbol) => (XojoFormat.Format(value, mask) + " " + symbol).Trim();
}
