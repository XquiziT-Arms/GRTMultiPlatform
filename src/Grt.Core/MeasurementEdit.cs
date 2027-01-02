// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>Edits of a &lt;Measurement&gt; appendix tab. Each returns an edited deep copy and never changes its input;
/// only the named attribute or element changes, everything else (unknown attributes and children, tracks) stays as it
/// is. Charges and shots are addressed by position among the charge / shot children (any case), the order
/// <see cref="LoadAppendix"/> reads. An index out of range throws ArgumentOutOfRangeException.</summary>
public static class MeasurementEdit
{
    /// <summary>GRT's "Add measurement results (universal)": an empty tab, not in the report.
    /// LoadDocument.AddAppendixTab gives it its index.</summary>
    public static XElement NewTab() => new("Measurement", new XAttribute("showinreport", "false"), new XAttribute("title", "Measurement"));

    public static XElement SetTitle(XElement tab, string title) => Edit(tab, t => t.SetAttributeValue("title", Text(title)));

    public static XElement SetChargeName(XElement tab, int c, string name) => Edit(tab, t => ChargeAt(t, c).SetAttributeValue("name", Text(name)));
    public static XElement SetChargeMass(XElement tab, int c, double kg) => Edit(tab, t => ChargeAt(t, c).SetAttributeValue("value", Number(kg)));
    public static XElement SetChargeNote(XElement tab, int c, string note) => Edit(tab, t => ChargeAt(t, c).SetAttributeValue("note", Text(note)));
    public static XElement SetShotVelocity(XElement tab, int c, int s, double ms) => Edit(tab, t => ShotAt(t, c, s).SetAttributeValue("velocity", Number(ms)));
    public static XElement SetShotPressure(XElement tab, int c, int s, double bar) =>
        Edit(tab, t => ShotAt(t, c, s).SetAttributeValue("pressure", Number(bar / LoadAppendix.PressureToBar)));
    public static XElement SetShotNote(XElement tab, int c, int s, string note) => Edit(tab, t => ShotAt(t, c, s).SetAttributeValue("note", Text(note)));

    /// <summary>The LabRadar velocity column in use (GRT's column picker).</summary>
    public static XElement SetMenuValue(XElement tab, int c, string column) => Edit(tab, t => ChargeAt(t, c).SetAttributeValue("menuvalue", Text(column)));

    /// <summary>One key of a charge's sourceoptions JSON (GRT's "Show Tracking Diagram"); other keys stay as stored.
    /// Empty or unreadable options start a new object.</summary>
    /// <summary>"Show Shots" (expanded) and "Show Summary", kept in the load file. Show Summary is the "ShowSummary"
    /// key of GRT's sourceoptions, where GRT keeps it; expandedstats stays as stored.</summary>
    public static XElement SetExpanded(XElement tab, int c, bool show) => Edit(tab, t => ChargeAt(t, c).SetAttributeValue("expanded", Flag(show)));
    public static XElement SetShowStats(XElement tab, int c, bool show) => SetSourceOption(tab, c, "ShowSummary", show);

    /// <summary>The charge's fold arrow: true writes folded="true"; false removes the attribute.</summary>
    public static XElement SetFolded(XElement tab, int c, bool folded) =>
        Edit(tab, t => ChargeAt(t, c).SetAttributeValue("folded", folded ? "true" : null));

    public static XElement SetSourceOption(XElement tab, int c, string key, bool value) => Edit(tab, t =>
    {
        var charge = ChargeAt(t, c);
        var options = LoadAppendix.SourceOptions(Uri.UnescapeDataString((string?)charge.Attribute("sourceoptions") ?? "")) ?? [];
        options[key] = value;
        charge.SetAttributeValue("sourceoptions", Text(options.ToJsonString()));
    });

    /// <summary>Takes one key out of a detached charge element's sourceoptions (a pasted charge shows its summary again).</summary>
    public static void RemoveSourceOption(XElement charge, string key)
    {
        var options = LoadAppendix.SourceOptions(Uri.UnescapeDataString((string?)charge.Attribute("sourceoptions") ?? ""));
        if (options?.Remove(key) == true) charge.SetAttributeValue("sourceoptions", Text(options.ToJsonString()));
    }

    /// <summary>A shot's value in a LabRadar velocity column, in m/s, under the attribute's stored spelling (V20 or v20).
    /// V0 is the shot's velocity, so it sets velocity too.</summary>
    public static XElement SetShotColumn(XElement tab, int c, int s, string column, double ms) => Edit(tab, t =>
    {
        var shot = ShotAt(t, c, s);
        var name = shot.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(column, StringComparison.OrdinalIgnoreCase))?.Name ?? column;
        shot.SetAttributeValue(name, Number(ms));
        if (column.Equals("V0", StringComparison.OrdinalIgnoreCase)) shot.SetAttributeValue("velocity", Number(ms));
    });

    /// <summary>One value of a shot's tracking point p: <paramref name="field"/> is time (ms), velo (m/s) or dist (m).</summary>
    public static XElement SetTrack(XElement tab, int c, int s, int p, string field, double value) =>
        Edit(tab, t => At(LoadAppendix.Children(ShotAt(t, c, s), "track").ToList(), p, "track").SetAttributeValue(field, Number(value)));

    /// <summary>True writes excludefromsummary="true"; false removes the attribute.</summary>
    public static XElement SetShotExcluded(XElement tab, int c, int s, bool excluded) =>
        Edit(tab, t => ShotAt(t, c, s).SetAttributeValue("excludefromsummary", excluded ? "true" : null));

    /// <summary>GRT's "Show diagram in report": writes showtrackdiagraminreport="true" or "false". GRT only offers it on a
    /// shot with tracking points, and saves the attribute only on those.</summary>
    public static XElement SetShotDiagramInReport(XElement tab, int c, int s, bool show) =>
        Edit(tab, t => ShotAt(t, c, s).SetAttributeValue("showtrackdiagraminreport", show ? "true" : "false"));

    /// <summary>Appends "Charge N" (N = charge count + 1) after the last charge, as GRT's +Charge. GRT gives it mass 0;
    /// GMP's +Charge passes the load's charge for that position (<see cref="Import.ImportMass.ForNewCharge"/>).</summary>
    public static XElement AddCharge(XElement tab, double kg = 0) => Edit(tab, t =>
    {
        var charges = Charges(t);
        var charge = NewCharge($"Charge {charges.Count + 1}");
        charge.SetAttributeValue("value", Number(kg));
        if (charges.Count > 0) charges[^1].AddAfterSelf(charge);
        else t.Add(charge);
    });

    public static int ChargeCount(XElement tab) => Charges(tab).Count;

    /// <summary>Appends an empty shot (0 m/s, 0 bar) after the charge's last shot.</summary>
    public static XElement AddShot(XElement tab, int c) => InsertShot(tab, c, -1, NewShot("", 0, ""));

    public static XElement DeleteCharge(XElement tab, int c) => Edit(tab, t => ChargeAt(t, c).Remove());
    public static XElement DeleteShot(XElement tab, int c, int s) => Edit(tab, t => ShotAt(t, c, s).Remove());

    /// <summary>A copy of <paramref name="charge"/> right after charge <paramref name="afterC"/>; −1 puts it before the
    /// first charge, or into a tab with none (Paste).</summary>
    public static XElement InsertCharge(XElement tab, int afterC, XElement charge) => Edit(tab, t =>
    {
        var copy = new XElement(charge);
        if (afterC != -1) ChargeAt(t, afterC).AddAfterSelf(copy);
        else if (Charges(t) is [var first, ..]) first.AddBeforeSelf(copy);
        else t.Add(copy);
    });

    /// <summary>A copy of <paramref name="shot"/> right after shot <paramref name="afterS"/> of charge c; −1 puts it after
    /// the charge's last shot, or as its first when it has none (Paste, +Shot).</summary>
    public static XElement InsertShot(XElement tab, int c, int afterS, XElement shot) => Edit(tab, t =>
    {
        var charge = ChargeAt(t, c);
        var shots = Shots(charge);
        var copy = new XElement(shot);
        if (afterS != -1) At(shots, afterS, "shot").AddAfterSelf(copy);
        else if (shots.Count > 0) shots[^1].AddAfterSelf(copy);
        else charge.Add(copy);
    });

    /// <summary>Copies of <paramref name="charges"/> after the last charge, in order, or into a tab with none (Import).</summary>
    public static XElement AppendCharges(XElement tab, IEnumerable<XElement> charges) => Edit(tab, t =>
    {
        var last = Charges(t).LastOrDefault();
        foreach (var charge in charges)
        {
            var copy = new XElement(charge);
            if (last != null) last.AddAfterSelf(copy);
            else t.Add(copy);
            last = copy;
        }
    });

    /// <summary>Whether two charge masses (kg) are the same charge, so their shots can be merged. The margin (about
    /// 0.0015 gr) only covers rounding between units. A charge without a mass (0) matches none.</summary>
    public static bool SameChargeMass(double a, double b) => a > 0 && b > 0 && Math.Abs(a - b) <= 1e-7;

    /// <summary>Copies of what <paramref name="charges"/> hold (their shots, any trace file), in order, into charge c:
    /// the shots after its last one. Charge c's own attributes stay.</summary>
    public static XElement AppendShots(XElement tab, int c, IEnumerable<XElement> charges) =>
        Edit(tab, t => MoveInto(ChargeAt(t, c), charges));

    /// <summary>One charge from several: the first of <paramref name="positions"/> in table order takes the others'
    /// shots (and any trace file), in table order, and the others are removed.</summary>
    public static XElement MergeCharges(XElement tab, IEnumerable<int> positions) => Edit(tab, t =>
    {
        var charges = positions.Distinct().Order().Select(c => ChargeAt(t, c)).ToList();
        if (charges.Count < 2) return;
        MoveInto(charges[0], charges.Skip(1));
        foreach (var charge in charges.Skip(1)) charge.Remove();
    });

    static void MoveInto(XElement target, IEnumerable<XElement> charges)
    {
        var last = Shots(target).LastOrDefault();
        foreach (var child in charges.SelectMany(c => c.Elements()))
        {
            var copy = new XElement(child);
            if (!copy.Name.LocalName.Equals("shot", StringComparison.OrdinalIgnoreCase))
            {
                target.Add(copy);
                continue;
            }
            if (last != null) last.AddAfterSelf(copy);
            else target.AddFirst(copy);
            last = copy;
        }
    }

    /// <summary>A charge with GRT's attributes, mass 0 and no shots (+Charge, the importers).</summary>
    internal static XElement NewCharge(string name, string source = "", string note = "") => new("charge",
        new XAttribute("name", Text(name)),
        new XAttribute("showinreport", "true"), new XAttribute("expanded", "true"), new XAttribute("expandedstats", "true"),
        new XAttribute("note", Text(note)), new XAttribute("value", "0"),
        new XAttribute("menu", ""), new XAttribute("menuvalue", ""), new XAttribute("menuunit", ""),
        new XAttribute("source", Text(source)), new XAttribute("sourceoptions", ""));

    /// <summary>A shot at <paramref name="ms"/> m/s and 0 bar.</summary>
    internal static XElement NewShot(string name, double ms, string note) => new("shot",
        new XAttribute("name", Text(name)), new XAttribute("velocity", Number(ms)), new XAttribute("pressure", "0"), new XAttribute("note", Text(note)));

    /// <summary>Detached deep copies of a charge / shot (Copy, Cut).</summary>
    public static XElement ChargeElement(XElement tab, int c) => new(ChargeAt(tab, c));
    public static XElement ShotElement(XElement tab, int c, int s) => new(ShotAt(tab, c, s));

    /// <summary>Swaps charge c with the one <paramref name="delta"/> places away; past either end, an unchanged copy.</summary>
    public static XElement MoveCharge(XElement tab, int c, int delta) => Edit(tab, t =>
    {
        var charges = Charges(t);
        At(charges, c, "charge");
        var to = c + delta;
        if (to < 0 || to >= charges.Count) return;
        var order = Enumerable.Range(0, charges.Count).ToArray();
        (order[c], order[to]) = (order[to], order[c]);
        Reorder(charges, order);
    });

    /// <summary>Charges by mass; equal masses keep their order. A mass that is not a number sorts as 0.</summary>
    public static XElement SortCharges(XElement tab, bool ascending) => Edit(tab, t =>
    {
        var charges = Charges(t);
        Reorder(charges, SortOrder(charges.Select(Mass).ToList(), ascending));
    });

    /// <summary>The charge positions in mass order, stable for equal masses. The view model applies the same order to its
    /// per-charge view state.</summary>
    public static int[] SortOrder(IReadOnlyList<double> masses, bool ascending)
    {
        var positions = Enumerable.Range(0, masses.Count);
        return (ascending ? positions.OrderBy(i => masses[i]) : positions.OrderByDescending(i => masses[i])).ToArray();
    }

    static XElement Edit(XElement tab, Action<XElement> edit)
    {
        var copy = new XElement(tab);
        edit(copy);
        return copy;
    }

    // Charge i's slot gets a copy of charges[order[i]]: other children keep their places.
    static void Reorder(List<XElement> charges, int[] order)
    {
        var copies = order.Select(i => new XElement(charges[i])).ToList();
        for (var i = 0; i < charges.Count; i++) charges[i].ReplaceWith(copies[i]);
    }

    static List<XElement> Charges(XElement tab) => LoadAppendix.Children(tab, "charge").ToList();
    static List<XElement> Shots(XElement charge) => LoadAppendix.Children(charge, "shot").ToList();
    static XElement ChargeAt(XElement tab, int c) => At(Charges(tab), c, "charge");
    static XElement ShotAt(XElement tab, int c, int s) => At(Shots(ChargeAt(tab, c)), s, "shot");

    static XElement At(List<XElement> list, int i, string name) =>
        i >= 0 && i < list.Count ? list[i] : throw new ArgumentOutOfRangeException(name, i, $"no {name} at {i}");

    static double Mass(XElement charge) =>
        double.TryParse(Uri.UnescapeDataString((string?)charge.Attribute("value") ?? ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    internal static string Text(string s) => Uri.EscapeDataString(s);
    static string Flag(bool b) => b ? "true" : "false";
    internal static string Number(double v) => LoadDocument.Format(v);
}
