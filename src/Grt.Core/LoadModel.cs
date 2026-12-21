// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>The interior-ballistics model a load runs with and Kolbe's options from the Model
/// panel (Compare with Gordon's Reloading Tool, heat loss, covolume). One for every tab, or, with the Model panel's
/// "Model applies to: This tab only", one per load (<see cref="Workspace.SetModel"/>).</summary>
public sealed record ModelChoice(InteriorModel Model, bool CompareGrt = false, double Bnp1HeatLoss = 1, bool Bnp1Covolume = true)
{
    /// <summary>The engine settings <paramref name="s"/> with this model and these options.</summary>
    public Settings Apply(Settings s) => s with { Model = Model, CompareGrt = CompareGrt, Bnp1HeatLoss = Bnp1HeatLoss, Bnp1Covolume = Bnp1Covolume };

    /// <summary>The model and options of <paramref name="s"/>.</summary>
    public static ModelChoice Of(Settings s) => new(s.Model, s.CompareGrt, s.Bnp1HeatLoss, s.Bnp1Covolume);
}

/// <summary>A load's own model, kept in its .grtload while "Model applies to: This tab only" is on, so it reopens in
/// that model. GMP-only propellant inputs carried through Gordon's Reloading Tool by the "GMP fields" note
/// (<see cref="GmpFields"/>): gmpmodel ("grt" or "kolbe"), gmpcompare, gmpheatloss (0 to 1) and gmpcovolume ("on"/"off").
/// No engine input: the engine never reads them.</summary>
public static class LoadModel
{
    public const string Section = "propellant", ModelName = "gmpmodel", CompareName = "gmpcompare", HeatLossName = "gmpheatloss",
        CovolumeName = "gmpcovolume";

    /// <summary>The load's own model, or null when it keeps none (or one this build can't read).</summary>
    public static ModelChoice? Read(XDocument load)
    {
        var section = load.Root?.Element("InnerBallistikInput")?.Elements()
            .FirstOrDefault(e => e.Name.LocalName.Equals(Section, StringComparison.OrdinalIgnoreCase));
        if (section == null) return null;
        string? Get(string name) => section.Elements("input")
            .FirstOrDefault(i => string.Equals((string?)i.Attribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.Attribute("value") is { } v ? Uri.UnescapeDataString(v.Value).Trim() : null;
        InteriorModel model;
        switch (Get(ModelName)?.ToLowerInvariant())
        {
            case "grt": model = InteriorModel.Grt; break;
            case "kolbe": model = InteriorModel.Bnp1; break;
            default: return null;
        }
        var heat = double.TryParse(Get(HeatLossName), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h >= 0 && h <= 1 ? h : 1;
        return new(model, Get(CompareName) == "on", heat, Get(CovolumeName) != "off");
    }

    /// <summary>Keeps <paramref name="m"/> in the load: no undo step, not marked changed, no compute (the next save writes
    /// it). False when the load already had it or is locked.</summary>
    public static bool WriteQuiet(LoadDocument doc, ModelChoice m)
    {
        ArgumentNullException.ThrowIfNull(doc);
        bool changed = doc.SetQuiet(Section, ModelName, m.Model == InteriorModel.Bnp1 ? "kolbe" : "grt", "string");
        changed |= doc.SetQuiet(Section, CompareName, m.CompareGrt ? "on" : "off", "string");
        changed |= doc.SetQuiet(Section, HeatLossName, LoadDocument.Format(m.Bnp1HeatLoss), "decimal");
        changed |= doc.SetQuiet(Section, CovolumeName, m.Bnp1Covolume ? "on" : "off", "string");
        return changed;
    }
}
