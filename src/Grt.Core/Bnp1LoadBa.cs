// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A load's own Kolbe Ba, kept in its .grtload so the load gives the same results on
/// another computer, whose powder store has another Ba for that powder or none (see
/// <see cref="Bnp1LoadSeed"/>: "each load keeps its own powder tuning"). GMP-only propellant inputs carried through
/// Gordon's Reloading Tool by the "GMP fields" note (<see cref="GmpFields"/>): bnp1loadbase, bnp1loadba (1/(s·at), as the
/// store keeps it), bnp1loadsrc ("user" or "fitted"), bnp1loadname (the User line it came from, when that has a name) and
/// bnp1loadpowder (maker|name of the powder it belongs to, so a
/// load whose powder was changed does not use the old powder's Ba). Unlike a seed it does not depend on the barrel or
/// the charge. Precedence: this, then the powder's default, then the load's seed, then the powder's newest User line.</summary>
public static class Bnp1LoadBa
{
    public const string Section = "propellant", BaseName = "bnp1loadbase", BaName = "bnp1loadba", SourceName = "bnp1loadsrc",
        PowderKeyName = "bnp1loadpowder", LineName = "bnp1loadname";

    /// <summary>The sources a load keeps: the user's typed Ba and a fitted one.</summary>
    public static bool Keeps(string? source) => source is "user" or "fitted";

    /// <summary>The load's own Ba as an entry (Source "user" or "fitted"), when it has one for its current powder; else null.</summary>
    public static Bnp1Entry? Read(XDocument load)
    {
        string k;
        try { k = Bnp1PowderStore.KeyOf(PowderModel.From(load).Key); }
        catch (InvalidDataException) { return null; }
        return Read(load, k);
    }

    /// <summary>The load's own Ba, when it was kept for the powder <paramref name="powderKey"/> (maker|name, lower case).</summary>
    internal static Bnp1Entry? Read(XDocument load, string powderKey)
    {
        var section = load.Root?.Element("InnerBallistikInput")?.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals(Section, StringComparison.OrdinalIgnoreCase));
        if (section == null) return null;
        string? Get(string name) => section.Elements("input")
            .FirstOrDefault(i => string.Equals((string?)i.Attribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.Attribute("value") is { } v ? Uri.UnescapeDataString(v.Value).Trim() : null;
        if (Get(BaName) is not { Length: > 0 } baText) return null;
        if (!string.Equals(Get(PowderKeyName), powderKey, StringComparison.OrdinalIgnoreCase)) return null;
        var kind = Get(BaseName) switch { nameof(Bnp1Base.Single) => Bnp1Base.Single, nameof(Bnp1Base.Double) => Bnp1Base.Double, _ => (Bnp1Base?)null };
        if (kind is not { } b) return null;
        if (!double.TryParse(baText, NumberStyles.Float, CultureInfo.InvariantCulture, out var ba) || !double.IsFinite(ba) || !(ba > 0))
            return null;
        var source = Get(SourceName);
        return new(b, ba, Keeps(source) ? source! : "user", null, DateTime.MinValue)
            { Name = Get(LineName) is { Length: > 0 } name ? name : null };
    }

    /// <summary>A copy of <paramref name="to"/> with the load's own Kolbe Ba of <paramref name="from"/> (none when
    /// <paramref name="from"/> keeps none). Auto Fit: the OBT window's copy of the load takes the Ba the tab's load got.</summary>
    public static XDocument WithOwnBaOf(XDocument to, XDocument from)
    {
        var copy = new XDocument(to);
        static bool Is(XElement e) => e.Name.LocalName.Equals(Section, StringComparison.OrdinalIgnoreCase);
        if (copy.Root?.Element("InnerBallistikInput") is not { } input) return copy;
        foreach (var old in input.Elements().Where(Is).ToList()) old.Remove();
        if (from.Root?.Element("InnerBallistikInput")?.Elements().FirstOrDefault(Is) is { } own) input.Add(new XElement(own));
        return copy;
    }

    /// <summary>Kept from the store after a Kolbe compute: no undo step, not marked changed (the next save writes it).
    /// False when the document already had it or is locked.</summary>
    internal static bool WriteQuiet(LoadDocument doc, Bnp1Entry e, string powderKey)
    {
        bool changed = doc.SetQuiet(Section, BaseName, e.Base.ToString(), "string");
        changed |= doc.SetQuiet(Section, BaName, LoadDocument.Format(e.Ba), "decimal");
        changed |= doc.SetQuiet(Section, SourceName, Keeps(e.Source) ? e.Source : "user", "string");
        changed |= doc.SetQuiet(Section, PowderKeyName, powderKey, "string");
        if (e.Name is not null || doc.Get(Section, LineName) is not null) changed |= doc.SetQuiet(Section, LineName, e.Name ?? "", "string");
        return changed;
    }

    /// <summary>The user's edit (typed Ba, base, or a User line picked): one undo step, marks the load changed.
    /// Nothing when the document is locked or its powder can't be read.</summary>
    public static void Set(LoadDocument doc, Bnp1Entry e)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc.Locked) return;
        string k;
        try { k = Bnp1PowderStore.KeyOf(PowderModel.From(doc.Snapshot()).Key); }
        catch (InvalidDataException) { return; }
        using var step = doc.UndoStep();
        doc.Set(Section, BaseName, e.Base.ToString(), "", "string");
        doc.Set(Section, BaName, LoadDocument.Format(e.Ba), "", "decimal");
        doc.Set(Section, SourceName, Keeps(e.Source) ? e.Source : "user", "", "string");
        doc.Set(Section, PowderKeyName, k, "", "string");
        if (e.Name is { Length: > 0 } name) doc.Set(Section, LineName, name, "", "string");
        else if (doc.Get(Section, LineName) is not null) doc.RemoveInput(Section, LineName);
    }

    /// <summary>Drops the load's own Ba (emptying the Ba box): one undo step, marks the load changed. Nothing when the
    /// document is locked or keeps none.</summary>
    public static void Remove(LoadDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        string[] names = [BaseName, BaName, SourceName, PowderKeyName, LineName];
        if (doc.Locked || names.All(n => doc.Get(Section, n) is null)) return;
        using var step = doc.UndoStep();
        foreach (var name in names) doc.RemoveInput(Section, name);
    }
}
