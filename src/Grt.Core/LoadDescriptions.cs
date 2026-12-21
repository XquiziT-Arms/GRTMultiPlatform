// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core;

/// <summary>GMP's own words for a load file's descr attributes, so someone reading a .grtload in a text editor can tell
/// what each short name means (a load built in GMP had descr="" on every line). Neither program reads them.
/// Only an empty descr is filled; a file's own text, such as one Gordon's Reloading Tool wrote, stays as it is.
/// Projectile "mode" has none: Gordon's Reloading Tool leaves it empty too.</summary>
internal static class LoadDescriptions
{
    const string GmpOnly = " (GMP only)";

    static readonly Dictionary<string, string> Text = new(StringComparer.OrdinalIgnoreCase)
    {
        ["config/CurveFocusIdx"] = "ladder step whose curve the chart shows (0: the load itself)",

        ["caliber/CaliberName"] = "cartridge name",
        ["caliber/oal"] = "cartridge overall length, case base to bullet tip",
        ["caliber/caselen"] = "case length, case base to case mouth",
        ["caliber/casevol"] = "case volume: inside of the empty fired case, filled to the brim",
        ["caliber/Dz"] = "groove diameter of the barrel",
        ["caliber/Aeff"] = "effective cross section: the bullet area the gas pressure pushes on",
        ["caliber/pMaxZul"] = "maximum allowed pressure for the cartridge",
        ["caliber/method"] = "how the maximum pressure is measured",
        ["caliber/sebert"] = "Sebert factor: share of the powder charge that moves with the gases (0 to 1)",
        ["caliber/ps"] = "initial pressure: the pressure it takes to start the bullet moving",
        ["caliber/shotshell"] = "true for a shotshell",

        ["gun/GunName"] = "gun name",
        ["gun/xe"] = "barrel length, chamber included",
        ["gun/twistlen"] = "twist length: distance for one full turn of the rifling",
        ["gun/mgun"] = "gun weight, for the recoil",
        ["gun/gjump"] = "primer impulse jump: how far the primer alone pushes the bullet (straight-wall cartridges)",
        ["gun/gjumpUnlock"] = "true when the primer impulse jump is unlocked for editing",
        ["gun/gjumpAnyCase"] = "true when the primer impulse jump also counts for a case that isn't straight-wall" + GmpOnly,
        ["gun/roundcount"] = "rounds the barrel had fired when this load was shot" + GmpOnly,
        ["gun/tuner"] = "barrel tuner setting used for this load" + GmpOnly,

        ["projectile/ProjectileName"] = "bullet name",
        ["projectile/mname"] = "bullet manufacturer",
        ["projectile/pname"] = "bullet product name",
        ["projectile/lotid"] = "bullet date, lot or ID",
        ["projectile/Dbul"] = "bullet diameter",
        ["projectile/mp"] = "bullet weight",
        ["projectile/gdepth"] = "seating depth: case mouth to bullet base",
        ["projectile/glen"] = "bullet length, tip to base",
        ["projectile/gpressure"] = "initial pressure: the pressure it takes to start this bullet moving",
        ["projectile/gtailh"] = "tail length (boat tail) or depth of the hollow (hollow base)",
        ["projectile/gTailDiaA"] = "biggest diameter of the tail (A)",
        ["projectile/gTailDiaB"] = "smallest diameter of the tail (B)",
        ["projectile/gTailType"] = "bullet base: 0 flat base, 1 hollow base, 2 boat tail",
        ["projectile/g1bc"] = "G1 ballistic coefficient",
        ["projectile/g7bc"] = "G7 ballistic coefficient",
        ["projectile/gUBCS"] = "bullet design as a UBCS code (Universal Bullet Classification Scheme)",
        ["projectile/gfriction"] = "bullet resistance: friction pressure of this bullet in the barrel",
        ["projectile/gfrictionUnlock"] = "true when the bullet resistance is unlocked for editing",
        ["projectile/cbto"] = "CBTO: loaded round, case base to bullet ogive, measured with a comparator" + GmpOnly,
        ["projectile/bbto"] = "BBTO: bare bullet, base to ogive, measured with the same comparator insert" + GmpOnly,

        ["propellant/mname"] = "powder manufacturer",
        ["propellant/pname"] = "powder product name",
        ["propellant/lotid"] = "powder date, lot or ID",
        ["propellant/Ba"] = "burn-up coefficient: how lively the powder burns at ignition",
        ["propellant/Qex"] = "heat of explosion: energy per mass of powder",
        ["propellant/k"] = "isentropic exponent of the powder gases (Cp/Cv)",
        ["propellant/a0"] = "burn progression factor a0: progressive or degressive burning",
        ["propellant/a1"] = "burn progression factor a1: progressive or degressive burning",
        ["propellant/z1"] = "combustion limit z1: end of the progressive burning stage",
        ["propellant/z2"] = "combustion limit z2: end of the first degressive burning stage",
        ["propellant/pn"] = "pressure exponent: burn rate goes as pressure to this power (1: standard)" + GmpOnly,
        ["propellant/eta"] = "covolume of the powder gases",
        ["propellant/pc"] = "material density of the powder grains",
        ["propellant/pcd"] = "bulk density of the poured powder",
        ["propellant/pt"] = "powder temperature",
        ["propellant/tcc"] = "cold temperature coefficient (0: standard value)",
        ["propellant/tch"] = "hot temperature coefficient (0: standard value)",
        ["propellant/mc"] = "powder charge",
        ["propellant/laddercnt"] = "loading ladder steps, this load included (1: no ladder)",
        ["propellant/laddermc"] = "powder taken off the charge from one ladder step to the next",
        ["propellant/imageUuid"] = "ID of the powder's picture",
        ["propellant/imageDetailUuid"] = "ID of the powder's close-up picture",
        ["propellant/primer"] = "primer and type used for this load" + GmpOnly,
        ["propellant/brass"] = "cases and type used for this load" + GmpOnly,
        ["propellant/bnp1base"] = "Kolbe's model: powder base (Single or Double) seeded from Gordon's Reloading Tool for this load" + GmpOnly,
        ["propellant/bnp1ba"] = "Kolbe's model: Ba seeded from Gordon's Reloading Tool for this load" + GmpOnly,
        ["propellant/bnp1for"] = "Kolbe's model: check of the barrel, load and settings the seed was made for" + GmpOnly,
        ["propellant/bnp1seedpowder"] = "Kolbe's model: powder (maker|name) the seed belongs to" + GmpOnly,
    };

    /// <summary>GMP's description of an input in <paramref name="section"/> (or a config entry: "config"), or null.
    /// A measured value's mark (<see cref="Measured"/>) is described by the input it belongs to.</summary>
    public static string? Of(string section, string name) =>
        name.EndsWith(Measured.Suffix, StringComparison.OrdinalIgnoreCase) ? $"{Measured.Owner(name)} as the user verified it{GmpOnly}"
        : name.EndsWith(Measured.EnteredSuffix, StringComparison.OrdinalIgnoreCase) ? $"{Measured.Owner(name)} as the user typed it in{GmpOnly}"
        : Text.GetValueOrDefault(section + "/" + name);

    /// <summary>Fills each empty descr of the load's inputs and config entries that has a description.</summary>
    public static void Fill(XDocument xml)
    {
        if (xml.Root?.Element("InnerBallistikInput") is not { } root) return;
        var entries = root.Elements("config").Select(e => ("config", e))
            .Concat(root.Elements().SelectMany(s => s.Elements("input").Select(e => (s.Name.LocalName, e))));
        foreach (var (section, e) in entries)
        {
            if (!string.IsNullOrEmpty((string?)e.Attribute("descr"))) continue;
            if (Of(section, (string?)e.Attribute("name") ?? "") is { } text) e.SetAttributeValue("descr", text);
        }
    }
}
