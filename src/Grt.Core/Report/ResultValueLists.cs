// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Report;

/// <summary>GRT's "Lists of the result values" (ConfigResultsValueViewWin, pref ViewResultsValueConfig): one value name a
/// line, a blank line starts the next column. Blank text = GRT's default lists.</summary>
public static class ResultValueLists
{
    public const string Default = "MaxPressure\nMuzzlePressure\nMuzzleEnergy\nMuzzleVelocity\nMuzzleTime\nBulletLeadTime\n"
        + "OptimalBarrelTime\n\nOutflowVelocity\nMuzzleRPM\nRecoilEnergy\nFactors\nLoadRatio\nBurnRatio\nEfficiency";

    /// <summary>GRT's Add menu, in its order.</summary>
    public static readonly IReadOnlyList<string> Names =
    [
        "BulletLeadTime", "BurnRatio", "Efficiency", "FactorIPSC", "FactorMIP", "Factors", "Impulse", "ImpulseProjectile",
        "ImpulsePropellant", "LoadRatio", "MaxPressure", "MuzzleEnergy", "MuzzlePressure", "MuzzleRPM", "MuzzleTime",
        "MuzzleVelocity", "OptimalBarrelTime", "OutflowVelocity", "RecoilEnergy", "RecoilForce", "RecoilVelocity",
    ];

    /// <summary>The columns of trimmed names; empty columns dropped.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Columns(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) text = Default;
        var cols = new List<IReadOnlyList<string>>();
        var col = new List<string>();
        foreach (var line in Lines(text).Select(l => l.Trim()).Append(""))
        {
            if (line.Length > 0) { col.Add(line); continue; }
            if (col.Count > 0) cols.Add(col);
            col = [];
        }
        return cols;
    }

    /// <summary>Whether the lists (blank = default) name <paramref name="name"/> on a line of its own; GRT checks it in the Add menu.</summary>
    public static bool Uses(string? text, string name) =>
        Columns(text).SelectMany(c => c).Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>GRT's Add: the name as its own line at the caret's line (after it when the caret ends a non-empty line).</summary>
    public static string Insert(string text, int caret, string name)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        int start = text.LastIndexOfAny(['\r', '\n'], Math.Max(caret - 1, 0)) is var s && s >= 0 && s < caret ? s + 1 : 0;
        int end = text.IndexOfAny(['\r', '\n'], caret) is var e && e >= 0 ? e : text.Length;
        if (start == end) return text.Insert(caret, name);
        return caret == end ? text.Insert(end, "\n" + name) : text.Insert(start, name + "\n");
    }

    static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
}
