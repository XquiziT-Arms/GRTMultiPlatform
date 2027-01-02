// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.Fields;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>The user's own names for the load's two free fields, Barrel round count and Tuner setting, and the Results
/// line each can show, worked out from the field and a Cartridge length ("field − CBTO"), as a gun weight gives the
/// recoil. App-wide and kept in the session, so the names hold for every load and across updates. Only the names and
/// formulas are kept here: the values stay in each load, and a new load starts them empty. The load file keeps its own
/// labels, so Gordon's Reloading Tool still opens it.</summary>
public static class UserFields
{
    const string Section = "gun";

    /// <summary>The two fields that can be renamed, by their name in the load (section gun).</summary>
    public static IReadOnlyList<string> Keys { get; } = ["roundcount", "tuner"];

    /// <summary>The Cartridge lengths a formula can use, as "section/name"; CBTO first, the default.</summary>
    public static IReadOnlyList<string> Lengths { get; } =
        ["projectile/cbto", "projectile/bbto", "caliber/oal", "caliber/caselen", "projectile/glen", "projectile/gdepth"];

    /// <summary>The formula's signs: minus (the default) and plus.</summary>
    public const string Minus = "-", Plus = "+";

    static readonly Dictionary<string, UserFieldSetting> Settings = new();

    /// <summary>After any rename, formula change or reset (and a session load): the tabs show the new names and lines,
    /// the main window saves the session.</summary>
    public static event Action? Changed;

    public static bool IsRenamable(FieldDef def) => def.Section == Section && Keys.Contains(def.Name);

    /// <summary>The round count is a whole number until the user makes the field their own (a rename or a formula):
    /// then it takes decimals, e.g. a touch CBTO.</summary>
    public static bool TakesDecimals(FieldDef def) => IsRenamable(def) && Settings.ContainsKey(def.Name);

    /// <summary>The field's name as the app shows it by default (the pane's row name).</summary>
    public static string DefaultLabel(string name) => Strings.Get($"Field_{Section}_{name}");

    /// <summary>The user's name for the field, or its default.</summary>
    public static string Label(string name) => Settings.GetValueOrDefault(name)?.Name ?? DefaultLabel(name);

    /// <summary>The field's setup (empty for the defaults).</summary>
    public static UserFieldSetting Get(string name) => Settings.GetValueOrDefault(name) ?? new();

    /// <summary>The name of a Cartridge length, as its row shows it.</summary>
    public static string LengthLabel(string key) => Strings.Get("Field_" + key.Replace('/', '_'));

    /// <summary>"−" or "+" as shown.</summary>
    public static string Sign(string? op) => op == Plus ? "+" : "−";

    /// <summary>The Results line's name for a formula: the user's, else "field − CBTO".</summary>
    public static string ResultLabel(string name, UserFieldSetting s) =>
        s.ResultName ?? $"{s.Name ?? DefaultLabel(name)} {Sign(s.Op)} {LengthLabel(s.Other ?? Lengths[0])}";

    /// <summary>Keeps the field's setup. An empty name or the default one is the default; a formula with an unknown
    /// sign or length is dropped; a setup with nothing left is removed.</summary>
    public static void Set(string name, UserFieldSetting setting)
    {
        if (!Keys.Contains(name)) return;
        var clean = Clean(name, setting);
        var had = Settings.GetValueOrDefault(name);
        if (clean == null) Settings.Remove(name);
        else Settings[name] = clean;
        if (had != clean) Changed?.Invoke();
    }

    /// <summary>Back to the default name, without a Results line.</summary>
    public static void Reset(string name) => Set(name, new());

    static UserFieldSetting? Clean(string name, UserFieldSetting s)
    {
        static string? Trimmed(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        var label = Trimmed(s.Name);
        if (label == DefaultLabel(name)) label = null;
        var formula = s.Op is Minus or Plus && s.Other is { } other && Lengths.Contains(other);
        var clean = formula
            ? new UserFieldSetting(label, Trimmed(s.ResultName), s.Op, s.Other)
            : new UserFieldSetting(label);
        return clean == new UserFieldSetting() ? null : clean;
    }

    /// <summary>The session's setups replace the current ones (none → the defaults).</summary>
    public static void Load(IReadOnlyDictionary<string, UserFieldSetting>? saved)
    {
        var before = new Dictionary<string, UserFieldSetting>(Settings);
        Settings.Clear();
        foreach (var (name, s) in saved ?? new Dictionary<string, UserFieldSetting>())
            if (s != null && Keys.Contains(name) && Clean(name, s) is { } clean) Settings[name] = clean;
        if (before.Count != Settings.Count || before.Any(b => Settings.GetValueOrDefault(b.Key) != b.Value)) Changed?.Invoke();
    }

    /// <summary>For the session; null when both fields are at their defaults.</summary>
    public static IReadOnlyDictionary<string, UserFieldSetting>? All =>
        Settings.Count == 0 ? null : new Dictionary<string, UserFieldSetting>(Settings);

    /// <summary>Tests: both fields back to their defaults, without telling anyone.</summary>
    public static void Clear() => Settings.Clear();

    /// <summary>The Results lines of the load's formulas: "name: value unit" in the length's display unit, as the
    /// Recoil and Spin lines show theirs. <paramref name="field"/> finds the tab's input by "section/name". A line is left
    /// out while either value is not a number (an empty field, a tuner "+2 clicks") or the length is 0 (not entered).</summary>
    public static IReadOnlyList<SummaryRow> Rows(LoadDocument doc, Func<string, FieldViewModel?> field)
    {
        var rows = new List<SummaryRow>();
        foreach (var name in Keys)
            if (Settings.GetValueOrDefault(name) is { Op: { } op, Other: { } other } s
                && field(other) is { BaseValue: { } length, DisplayUnit: { } unit }
                && Value(doc.Get(Section, name), op, length, unit) is { } v)
                rows.Add(new SummaryRow(ResultLabel(name, s), v));
        return rows;
    }

    /// <summary>"own op length" with the length (base unit) in <paramref name="unit"/>, or null when either is not a
    /// number or the length is not entered.</summary>
    internal static string? Value(string? own, string op, double length, UnitDef unit)
    {
        if (!double.IsFinite(length) || length <= 0) return null;
        own = (own ?? "").Trim();
        if (!double.TryParse(own, NumberStyles.Float, CultureInfo.InvariantCulture, out var mine)
            && !FieldViewModel.TryParse(own, out mine)) return null;
        if (!double.IsFinite(mine)) return null;
        var shown = unit.FromBase(length);
        var result = op == Plus ? mine + shown : mine - shown;
        var text = result.ToString("0." + new string('0', Math.Max(1, CaliberRowViewModel.Decimals(unit))), CultureInfo.InvariantCulture);
        if (text.StartsWith('-') && text.Trim('-', '0', '.').Length == 0) text = text[1..];   // no "-0.000"
        return text + " " + unit.Label;
    }
}
