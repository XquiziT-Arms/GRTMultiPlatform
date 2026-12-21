// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.Json.Nodes;
using Grt.Core;
using Grt.Engine;
using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>GRT's ExportResults_JSON: the tree every export format is written from.
/// File name, the ticked spec sections (SI, as IPC Get_TabData), then the load's results, or with Ladder one `ladder`
/// item per charge, smallest first. Results are display text in the user's units; data points as IPC Get_TabResults.</summary>
public static partial class ResultsExport
{
    public static JsonObject Tree(LoadDocument doc, ComputeOutcome o, UnitSet u, ExportResultsConfig c, string fileName)
    {
        var tree = new JsonObject { ["File"] = fileName };
        if (o.Main.ModelLabel.Length > 0) tree["model"] = ResultView.ModelText(o.Main.ModelLabel);   // BNP1 numbers say so
        var data = TabData.Of(doc);
        foreach (var (key, on) in new[]
        {
            ("caliber", c.CaliberSpec), ("caliberspec", c.CaliberSpec), ("gun", c.GunSpec),
            ("projectile", c.ProjectileSpec), ("propellant", c.PropellantSpec),
        })
            if (on && data[key] is { } section) tree[key] = section.DeepClone();

        var load = (Kg: o.MainChargeKg, Result: o.Main, Note: o.Note);
        if (c.Ladder)
        {
            var runs = o.Steps.Select(s => (Kg: s.ChargeKg, s.Result, Note: (string?)null)).Append(load)
                .OrderBy(r => r.Kg);   // stable: the load after equal steps, as the ladder strip
            tree["ladder"] = new JsonArray(runs.Select(r => (JsonNode)Item(r.Kg, r.Result, r.Note, o, u, c)).ToArray());
        }
        else
        {
            var item = Item(load.Kg, load.Result, load.Note, o, u, c);
            foreach (var key in item.Select(kv => kv.Key).ToList())
            {
                var node = item[key];
                item.Remove(key);
                tree[key] = node;
            }
        }
        return tree;
    }

    /// <summary>GRT's JSONResult: charge, results (or error), messages and, with Curves, the data points.</summary>
    static JsonObject Item(double kg, Result r, string? note, ComputeOutcome o, UnitSet u, ExportResultsConfig c)
    {
        var item = new JsonObject { ["charge"] = ResultView.Charge(kg, u) };
        bool ok = ResultView.HasNumbers(r);
        var messages = ResultView.Messages(r, o.MaxAllowedPressure);
        if (!ok) item["error"] = messages.Count > 0 ? messages[0] : Strings.Get("Flag_invalidData");
        else
        {
            var results = new JsonObject();
            foreach (var key in ExportResultsConfig.ResultKeys)
                if (c.ResultValues.Contains(key) && Value(key, r, u) is { } v) results[key] = v;
            item["results"] = results;
        }
        item["messages"] = new JsonObject
        {
            ["errors"] = Texts(messages),
            ["warnings"] = new JsonArray(),
            ["notes"] = Texts(note is { Length: > 0 } ? [note] : []),
        };
        if (ok && c.Curves) AddPoints(item, r, c.Resolution);
        return item;
    }

    static JsonArray Texts(IEnumerable<string> texts) => new(texts.Select(t => (JsonNode)t).ToArray());

    /// <summary>One result as GRT's FormatDisplay shows it, or null when GRT leaves it out (no efficiency, no gun
    /// weight for the recoil values). BLT and OBT are "invalid" unless both are known.</summary>
    static string? Value(string key, Result r, UnitSet u)
    {
        UnitDef p = u.Result(Quantity.Pressure), e = u.Result(Quantity.Energy), v = u.Result(Quantity.Velocity),
            imp = u.Result(Quantity.Impulse), f = u.Result(Quantity.Force);
        bool times = r.BulletLeadTime10Pmax > 0 && r.OptimalBarrelTime > 0;
        static string? IfSet(double value, Func<string> text) => value > 0 ? text() : null;
        return key switch
        {
            "PeakPressure" => ResultView.Q(r.MaxPressure, p, "0"),
            "MuzzlePressure" => ResultView.Q(r.MuzzlePressure, p, "0"),
            "MuzzleEnergy" => ResultView.Q(r.MuzzleEnergy, e, "0"),
            "MuzzleVelocity" => ResultView.Q(r.MuzzleVelocity, v, "0.0"),
            "BarrelTime" => ResultView.Ms(r.MuzzleTime),
            "BulletLeadTime" => times ? ResultView.Ms(r.BulletLeadTime10Pmax) : "invalid",
            "OptimalBarrelTime" => times ? ResultView.Ms(r.OptimalBarrelTime) : "invalid",
            "OptimalBarrelTimeNode" => times ? r.OptimalBarrelTimeNode : "invalid",
            "LoadRatio" => ResultView.Pct(r.LoadRatio),
            "BurnRatio" => ResultView.Pct(r.z),
            "BurnEfficiency" => IfSet(r.Efficiency, () => ResultView.Pct(r.Efficiency)),
            "IPSCFactor" => ResultView.Whole(r.IPSCFaktor),
            "MIPFactor" => ResultView.Whole(r.MIPFaktor),
            "Impulse" => ResultView.Q(r.RecoilImpulse, imp, ResultView.Mask(imp)),
            "ImpulseProjectile" => ResultView.Q(r.RecoilImpulseProjectile, imp, ResultView.Mask(imp)),
            "ImpulsePropellant" => ResultView.Q(r.RecoilImpulsePropellant, imp, ResultView.Mask(imp)),
            "OutflowVelocity" => ResultView.Q(r.OutflowVelocity, v, "0.0"),
            "RecoilForce" => IfSet(r.RecoilForce, () => ResultView.Q(r.RecoilForce, f, ResultView.Mask(f))),
            "RecoilVelocity" => IfSet(r.RecoilVelocity, () => ResultView.Q(r.RecoilVelocity, v, ResultView.Mask(v))),
            "RecoilEnergy" => IfSet(r.RecoilEnergy, () => ResultView.Q(r.RecoilEnergy, e, "0.00")),
            _ => null,
        };
    }

    /// <summary>datapointsinfo (the points' fixed units and key indexes, renumbered) and the kept datapoints.</summary>
    static void AddPoints(JsonObject item, Result r, double resolution)
    {
        int[] keys = [r.PointIdxZ1, r.PointIdxPmax, r.PointIdxBurnout, r.PointIdxBurnedEnergy95];
        var kept = Thin(r.Points.Count, resolution, keys);
        int Renumbered(int i) => i < 0 ? i : Array.BinarySearch(kept, i);
        item["datapointsinfo"] = new JsonObject
        {
            ["x_unit"] = "mm", ["z_unit"] = "1", ["p_unit"] = "bar", ["v_unit"] = "m/s", ["e_unit"] = "J", ["t_unit"] = "ms",
            ["PointIdxZ1"] = Renumbered(keys[0]), ["PointIdxPmax"] = Renumbered(keys[1]),
            ["PointIdxBurnout"] = Renumbered(keys[2]), ["PointIdxBurnedEnergy95"] = Renumbered(keys[3]),
        };
        item["datapoints"] = new JsonArray(kept.Select(i => (JsonNode)ResultFormat.Point(r.Points[i])).ToArray());
    }

    /// <summary>GRT's resolution: point i is kept when ceil(r·i) rises; the key points and the last are always kept.
    /// r ≥ 1 keeps every point.</summary>
    public static int[] Thin(int count, double resolution, IEnumerable<int> keys)
    {
        if (resolution >= 1) return Enumerable.Range(0, count).ToArray();
        var always = keys.ToHashSet();
        var kept = new List<int>();
        double previous = -1;
        for (int i = 0; i < count; i++)
        {
            double step = Math.Ceiling(Math.Round(resolution * i, 9));   // 0.1 · 30 is 3, not 3.0000000000000004
            if (step > previous || always.Contains(i) || i == count - 1) kept.Add(i);
            previous = step;
        }
        return kept.ToArray();
    }
}
