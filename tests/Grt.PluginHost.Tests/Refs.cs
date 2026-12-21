// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json.Nodes;

namespace Grt.PluginHost.Tests;

/// <summary>The GRT captures in validation/ref and the string comparison the IPC tests share.</summary>
public static class Refs
{
    public static string Root
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Grt.sln"))) d = d.Parent;
            return d?.FullName ?? throw new DirectoryNotFoundException("Grt.sln");
        }
    }

    public static IEnumerable<object[]> Names() =>
        Directory.GetFiles(Path.Combine(Root, "validation", "ref"), "*.json")
            .Order(StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    public static JsonObject Load(string name) =>
        (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "validation", "ref", name + ".json")))!;

    public static string LoadPath(string name) => Path.Combine(Root, "validation", "loads", name + ".grtload");

    /// <summary>Numeric strings ("3902.45 bar") are equal when the units match and the numbers agree
    /// to 1e-9 relative or half a unit in the last digit either side shows; other strings exactly.</summary>
    public static bool Same(string want, string got)
    {
        if (want == got) return true;
        var (wn, wu) = Split(want);
        var (gn, gu) = Split(got);
        if (wu != gu
            || !double.TryParse(wn, NumberStyles.Float, CultureInfo.InvariantCulture, out double w)
            || !double.TryParse(gn, NumberStyles.Float, CultureInfo.InvariantCulture, out double g))
            return false;
        return Math.Abs(g - w) <= Math.Max(1e-9 * Math.Abs(w), HalfUnit(wn) + HalfUnit(gn));
    }

    static (string Num, string Unit) Split(string s)
    {
        int i = s.IndexOf(' ');
        return i < 0 ? (s, "") : (s[..i], s[(i + 1)..]);
    }

    static double HalfUnit(string num)
    {
        if (num.Contains('e', StringComparison.OrdinalIgnoreCase)) return 0;
        int dot = num.IndexOf('.');
        return dot < 0 ? 0.5 : 0.5 * Math.Pow(10, -(num.Length - dot - 1));
    }

    /// <summary>Differences between GRT's summary and ours: key order, then each value.</summary>
    public static List<string> CompareSummary(JsonObject want, JsonObject got)
    {
        var fails = new List<string>();
        var wk = want.Select(p => p.Key).ToList();
        var gk = got.Select(p => p.Key).ToList();
        if (!wk.SequenceEqual(gk)) fails.Add($"keys: GRT [{string.Join(",", wk)}] ours [{string.Join(",", gk)}]");
        foreach (var (key, node) in want)
        {
            if (node is JsonArray)   // Leakage: the leaks' texts, compared as they are
            {
                if (!JsonNode.DeepEquals(node, got[key])) fails.Add($"{key}: GRT {node.ToJsonString()} ours {got[key]?.ToJsonString()}");
                continue;
            }
            var w = node!.GetValue<string>();
            var g = got[key]?.GetValue<string>();
            if (g == null || !Same(w, g)) fails.Add($"{key}: GRT '{w}' ours '{g}'");
        }
        return fails;
    }

    /// <summary>Differences between GRT's points and ours, channel by channel (first 20 reported).</summary>
    public static List<string> ComparePoints(JsonArray want, IReadOnlyList<JsonObject> got)
    {
        var fails = new List<string>();
        if (want.Count != got.Count) fails.Add($"points: GRT {want.Count} ours {got.Count}");
        for (int i = 0; i < Math.Min(want.Count, got.Count) && fails.Count < 20; i++)
            foreach (var k in new[] { "x", "z", "p", "v", "e", "t" })
            {
                var w = want[i]![k]!.GetValue<string>();
                var g = got[i][k]?.GetValue<string>();
                if (g == null || !Same(w, g)) fails.Add($"point {i} {k}: GRT '{w}' ours '{g}'");
            }
        return fails;
    }
}
