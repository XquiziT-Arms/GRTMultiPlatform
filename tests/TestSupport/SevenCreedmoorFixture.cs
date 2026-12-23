// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Core;
using Grt.Engine;

namespace TestSupport;

/// <summary>The outside review's 7 Creedmoor load for Auto Fit's guard: Nosler CT Ballistic Tip 120 gr,
/// Shooters World Match Rifle (D073-06) as Gordon's database has them, COAL 2.785 in, 24 in barrel, and the ten
/// strings 44.0–45.8 gr. Built on a 6.5 Creedmoor sample load (same case family) with the 7 mm bore, so no real 7 CM
/// load file is needed. On it Auto Fit traded Ba against a0 (Ba −38 %, a0 +299 %) for a "Good fit" whose peak pressures
/// fell ~9,000 psi as the speeds rose.</summary>
public static class SevenCreedmoorFixture
{
    public const double Grain = 6.479891e-5, Fps = 0.3048;

    public static readonly double[] Grains = [44.0, 44.2, 44.4, 44.6, 44.8, 45.0, 45.2, 45.4, 45.6, 45.8];
    public static readonly double[] MeanFps = [3077.0, 3110.5, 3106.5, 3122.7, 3145.7, 3178.3, 3215.0, 3208.0, 3241.7, 3259.3];

    static readonly Dictionary<string, string> Bullet = new()
    {
        ["mname"] = "Nosler", ["pname"] = "CT Ballistic Tip 28120", ["caliber"] = ".284", ["gdia"] = "7.21", ["glen"] = "28.8",
        ["gmass"] = "120", ["gpressure"] = "250", ["gfriction"] = "0", ["gtaildiaA"] = "7.2", ["gtaildiaB"] = "6", ["gtailh"] = "2.2",
        ["gtailtype"] = "2", ["gdepthmax"] = "0", ["g1bc"] = "0.417", ["g7bc"] = "0",
    };

    static readonly Dictionary<string, string> Powder = new()
    {
        ["mname"] = "Shooters World", ["pname"] = "Match Rifle (D073-06)", ["lotid"] = "2021-03-17", ["Br"] = "0.1352",
        ["Bp"] = "0.1718", ["Brp"] = "0.1546", ["Ba"] = "0.5221", ["Qex"] = "3730", ["k"] = "1.2409", ["eta"] = "1",
        ["a0"] = "2.0027", ["a1"] = "0", ["z1"] = "0.4782", ["z2"] = "0.7917", ["pc"] = "1580", ["pcd"] = "970", ["pt"] = "21",
        ["tcc"] = "0", ["tch"] = "0", ["Lp"] = "1902", ["Lr"] = "0.2", ["L01"] = "0.7357", ["L02"] = "0.6795", ["L03"] = "0.5838",
        ["L04"] = "0.4996", ["L05"] = "0.4045", ["L06"] = "0.3034", ["L07"] = "0.2125", ["L08"] = "0.1307", ["L09"] = "0.0595",
        ["Qlty"] = "0.85",
    };

    /// <summary>The load with no strings yet; <paramref name="baseLoad"/> = the "000 6.5 CM 144 H4350" sample.</summary>
    public static XDocument Bare(string baseLoad)
    {
        var doc = new LoadDocument(XDocument.Load(baseLoad));
        DbEntry.Apply("projectile", c => Bullet.GetValueOrDefault(c, ""), doc);
        DbEntry.Apply("propellant", c => Powder.GetValueOrDefault(c, ""), doc);
        doc.SetNumber("caliber", "Dz", 7.2136, "mm");
        doc.SetNumber("caliber", "Aeff", 39.9, "mm2");
        doc.SetNumber("caliber", "oal", 2.785 * 25.4, "mm");
        doc.SetNumber("caliber", "casevol", 3.41, "cm3");
        doc.SetNumber("gun", "xe", 609.6, "mm");
        return doc.Xml;
    }

    /// <summary>The load with the review's ten strings (<paramref name="fps"/> overrides the speeds).</summary>
    public static XDocument Load(string baseLoad, IReadOnlyList<double>? fps = null)
    {
        var load = Bare(baseLoad);
        var tab = new XElement("measurement", new XAttribute("index", 5), new XAttribute("title", "Measurement"));
        for (int i = 0; i < Grains.Length; i++)
            tab.Add(new XElement("charge", new XAttribute("name", (Grains[i].ToString("0.0", CultureInfo.InvariantCulture) + " gr").Replace(" ", "%20")),
                new XAttribute("value", (Grains[i] * Grain).ToString("R", CultureInfo.InvariantCulture)),
                new XElement("shot", new XAttribute("name", "Shot #1"),
                    new XAttribute("velocity", ((fps ?? MeanFps)[i] * Fps).ToString("R", CultureInfo.InvariantCulture)),
                    new XAttribute("pressure", "0"))));
        load.Descendants("appendix").Single().Add(tab);
        return load;
    }

    /// <summary>The load with strings "shot" by <paramref name="truth"/> (each charge at the speed it predicts), for a fit
    /// that only has a small way to go.</summary>
    public static XDocument ShotWith(string baseLoad, PowderModel truth, Settings settings)
    {
        var sim = truth.ApplyTo(Bare(baseLoad));
        return Load(baseLoad, Grains.Select(g => LadderDriver.RunAt(sim, settings, g * Grain).MuzzleVelocity / Fps).ToList());
    }
}
