// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>A load's own BNP1 seed, kept in its .grtload and not in the powder store, so each load keeps its own powder tuning and never picks up another rifle's. Four
/// GMP-only propellant inputs, carried through Gordon's Reloading Tool by the "GMP fields" note like GMP's other own inputs (<see cref="GmpFields"/>):
/// bnp1base and bnp1ba, the seed, bnp1for, a check of what it was seeded for (the powder, every engine input of the
/// load and the seed settings, heat loss and covolume included), and bnp1seedpowder, the powder (maker|name) alone. A load whose barrel, charge, case, bullet, powder, heat
/// loss or covolume changed since does not use it; it is seeded again and the new seed takes its place.</summary>
public static class Bnp1LoadSeed
{
    public const string Section = "propellant", BaseName = "bnp1base", BaName = "bnp1ba", ForName = "bnp1for",
        PowderKeyName = "bnp1seedpowder";

    /// <summary>BNP1's burn law and pressure ratio as the app runs them, part of every check: a seed found under another
    /// law (n = 1 and the full ratio before, or another reference pressure) gives other speeds, so it is
    /// seeded again. Checks written before it never match.</summary>
    internal static readonly string Model = string.Create(CultureInfo.InvariantCulture,
        $"n={Bnp1Model.DefaultPressureExponent};ratio=british;pref={Bnp1Model.ReferencePressure}");

    /// <summary>The check stored in bnp1for: the seed key (powder and engine inputs) with the seed settings' text and
    /// the BNP1 <see cref="Model"/>.</summary>
    internal static string Check(string seedKey, string settingsText)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seedKey + "\n" + settingsText + "\n" + Model));
        return Convert.ToHexString(hash, 0, 16).ToLowerInvariant();
    }

    /// <summary>The seed the load file keeps, when it was made for <paramref name="check"/>; else null (none, another
    /// barrel or charge, other settings, or a value GMP can't read).</summary>
    internal static Bnp1Powder? Read(XDocument load, string check)
    {
        if (Getter(load) is not { } Get) return null;
        if (Get(ForName) != check) return null;
        var kind = Get(BaseName) switch { nameof(Bnp1Base.Single) => Bnp1Base.Single, nameof(Bnp1Base.Double) => Bnp1Base.Double, _ => (Bnp1Base?)null };
        if (kind is not { } b) return null;
        if (!double.TryParse(Get(BaName), NumberStyles.Float, CultureInfo.InvariantCulture, out var ba) || !double.IsFinite(ba) || !(ba > 0))
            return null;
        return new(b, ba, true);
    }

    /// <summary>True when the load file keeps a seed of this powder (maker|name, lower case), whatever barrel, charge or
    /// settings it was made for: the load ran on a seed. A seed kept by a GMP that didn't write the powder counts.</summary>
    internal static bool Has(XDocument load, string powderKey) =>
        Getter(load) is { } get && get(ForName) is { Length: > 0 } && get(BaName) is { Length: > 0 }
        && (get(PowderKeyName) is not { Length: > 0 } of || string.Equals(of, powderKey, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads a propellant input of the load by name; null when the load has no propellant section.</summary>
    static Func<string, string?>? Getter(XDocument load)
    {
        var section = load.Root?.Element("InnerBallistikInput")?.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals(Section, StringComparison.OrdinalIgnoreCase));
        if (section == null) return null;
        return name => section.Elements("input")
            .FirstOrDefault(i => string.Equals((string?)i.Attribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.Attribute("value") is { } v ? Uri.UnescapeDataString(v.Value).Trim() : null;
    }

    /// <summary>Puts the seed in the document, without an undo step and without marking it changed (the next save
    /// writes it). False when the document already had it or is locked.</summary>
    internal static bool Write(LoadDocument doc, Bnp1Powder seed, string check, string powderKey)
    {
        bool changed = doc.SetQuiet(Section, BaseName, seed.Base.ToString(), "string");
        changed |= doc.SetQuiet(Section, BaName, LoadDocument.Format(seed.Ba), "decimal");
        changed |= doc.SetQuiet(Section, ForName, check, "string");
        changed |= doc.SetQuiet(Section, PowderKeyName, powderKey, "string");
        return changed;
    }
}
