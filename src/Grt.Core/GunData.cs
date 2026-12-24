// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One gun from gun.xml: its "data", a GRT load document with caliber, caliberfile and gun sections
/// (and whatever else GRT put there).</summary>
public sealed record GunSettings(LoadDocument Data)
{
    public string Name => Data.Get("gun", "GunName") ?? "";
}

/// <summary>Between a load and a gun's data, as GRT's Gun Database does: a gun is the load's caliber (with
/// its caliberfile) and barrel. Values are copied raw (GRT ignores the unit attribute except on mp).</summary>
public static class GunData
{
    static readonly string[] Carried = ["caliber", "caliberfile", "gun"];   // gun holds the gas leakage group
    static readonly string[] GunInputs = ["GunName", "xe", "twistlen", "mgun"];
    static readonly string[] GunNumbers = ["xe", "twistlen", "mgun"];
    static readonly string[] LoadOnly = ["roundcount", "tuner"];   // GMP's barrel round count and tuner setting: the load's

    /// <summary>The gun in <paramref name="data"/>, or null when it isn't a GRT load document.</summary>
    public static GunSettings? Read(string data)
    {
        try { return new GunSettings(new LoadDocument(GrtXml.Parse(data))); }
        catch (Exception e) when (e is XmlException or FormatException) { return null; }
    }

    /// <summary>The load's caliber, caliberfile, gun and gas leakage as a gun's data, with GunName = <paramref name="name"/>
    /// (without the load's barrel round count and tuner setting).
    /// Starts from <paramref name="baseData"/> when it can be read, so sections the gun had and the load
    /// doesn't carry are kept; a carried section the load lacks is dropped.</summary>
    public static string FromLoad(LoadDocument load, string name, string? baseData = null)
    {
        var xml = (baseData == null ? null : Read(baseData)?.Data.Xml) ?? Shell();
        var root = Root(xml);
        var from = Root(load.Snapshot());
        foreach (var s in Carried)
        {
            var old = Find(root, s);
            var src = Find(from, s);
            if (old != null && src != null) old.ReplaceWith(new XElement(src));
            else if (old != null) old.Remove();
            else if (src != null) root.Add(new XElement(src));
        }
        if (Find(root, "gun") is { } gunSection)
            gunSection.Elements("input").Where(i => LoadOnly.Contains(Attr(i, "name"))).Remove();
        // the user's confirmations (Measured) are kept: a gun is the user's own data
        new LoadDocument(xml).Set("gun", "GunName", name);
        return GrtLoadFile.Declaration + xml.Root!.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Sets the gun's caliber inputs, caliberfile, GunName, barrel length, twist, gun weight and gas leakage on the load
    /// (through Set/ReplaceSection, so the load is marked changed and recomputes). Bullet jump, projectile,
    /// propellant and charge stay as they are, and so does the load's initial pressure (caliber ps): Gordon's
    /// Reloading Tool's gun pick (SetValuesFromGun) never sets it.</summary>
    public static void ApplyTo(GunSettings gun, LoadDocument load)
    {
        using var step = load.UndoStep();   // applying a gun is one undo step
        var root = Root(gun.Data.Snapshot());
        foreach (var i in Find(root, "caliber")?.Elements("input") ?? [])   // with the user's marks (Measured)
            if (!IsPs(i))   // a gun's ps 0 ran a load at 0 bar
                load.Set("caliber", Attr(i, "name"), Uri.UnescapeDataString(Attr(i, "value")), Attr(i, "unit"),
                    Attr(i, "type") is { Length: > 0 } t ? t : "string");
        if (Find(root, "caliberfile") is { } file) load.ReplaceSection(file);
        if (Leaks(root) is { } leaks) load.SetElement("gun", leaks);
        else load.RemoveElement("gun", "leakagegroup");   // GRT copies the gun's group, none included
        foreach (var n in GunInputs)
            if (gun.Data.Get("gun", n) is { } v)
                load.Set("gun", n, v, gun.Data.UnitOf("gun", n) ?? "", n == "GunName" ? "string" : "decimal");
        foreach (var n in GunInputs.Where(n => Measured.Applies("gun", n)))
            foreach (var mark in new[] { n + Measured.Suffix, n + Measured.EnteredSuffix })
                if (gun.Data.Get("gun", mark) is { } m) load.Set("gun", mark, m);
    }

    /// <summary>True when the load already has this gun: the same gun name, caliber inputs but ps (numbers compared as GRT
    /// reads them), caliberfile, barrel length, twist, gun weight and gas leakage (the gun's group, or none). Like ApplyTo, only what the gun carries is
    /// compared: a caliber input, number or caliberfile the gun lacks is not (ApplyTo left the load's).</summary>
    public static bool Matches(GunSettings gun, LoadDocument load) =>
        gun.Name == (load.Get("gun", "GunName") ?? "") && SameValues(gun, load);

    /// <summary>Matches without the gun name: the load has every value this gun carries, whatever it is named.</summary>
    public static bool SameValues(GunSettings gun, LoadDocument load)
    {
        var root = Root(gun.Data.Snapshot());
        foreach (var i in Find(root, "caliber")?.Elements("input").Where(i => !Measured.IsMark(Attr(i, "name")) && !IsPs(i)) ?? [])
        {
            var value = Uri.UnescapeDataString(Attr(i, "value"));
            if (load.Get("caliber", Attr(i, "name")) is not { } mine) return false;
            var same = Attr(i, "type") is "decimal" or "integer" ? GrtLoad.Val(value) == GrtLoad.Val(mine) : value == mine;
            if (!same) return false;
        }
        if (GunNumbers.Any(n => gun.Data.Get("gun", n) is { } v && GrtLoad.Val(v) != load.GetNumber("gun", n))) return false;
        var loadRoot = Root(load.Snapshot());
        if (Find(root, "caliberfile") is { } file && !Vars(file).SequenceEqual(Vars(Find(loadRoot, "caliberfile")))) return false;
        return (Leaks(root), Leaks(loadRoot)) switch
        {
            (null, null) => true,
            ({ } a, { } b) => Inputs(a).SequenceEqual(Inputs(b)),   // as GRT reads them: file whitespace and units don't count
            _ => false,
        };
    }

    static XDocument Shell() => new(
        new XElement("GordonsReloadingTool", new XAttribute("version", LoadDocument.GrtVersion),
            new XElement("InnerBallistikInput",
                new XElement("title"),
                new XElement("config", new XAttribute("name", "CurveFocusIdx"), new XAttribute("value", "0"),
                    new XAttribute("unit", ""), new XAttribute("type", "integer"),
                    new XAttribute("descr", "selected ladder curve for display")))));

    static XElement Root(XDocument x) => x.Root!.Element("InnerBallistikInput")!;

    static XElement? Find(XElement root, string name) =>
        root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The leakagegroup inside the gun section, where GRT keeps it.</summary>
    static XElement? Leaks(XElement root) => Find(root, "gun") is { } gun ? GrtLoad.LeakageGroupOf(gun) : null;

    static IEnumerable<(int, string, string, double, double, double)> Inputs(XElement group) =>
        GrtLoad.ReadLeakage(group).Select(l => (l.Type, l.Name, l.Descr, l.Position, l.Width, l.Height));

    static string Attr(XElement e, string name) => (string?)e.Attribute(name) ?? "";

    /// <summary>The caliber's initial pressure: a gun's data holds it (the load it was saved from), but a gun neither
    /// sets nor compares it, as in Gordon's Reloading Tool.</summary>
    static bool IsPs(XElement input) => Attr(input, "name").Equals("ps", StringComparison.OrdinalIgnoreCase);

    static IEnumerable<(string, string)> Vars(XElement? file) =>
        file?.Elements("var").Select(v => (Attr(v, "name"), Attr(v, "value"))) ?? [];
}
