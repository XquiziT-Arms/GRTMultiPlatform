// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>The user's own color presets in session.json (LastOpen.ColorPresetsUser, one GRT cfg line each) and the
/// rules every preset name and color keeps.</summary>
public static class UserColorPresets
{
    /// <summary>More are dropped on load: a hand-edited session can't flood the picker.</summary>
    public const int MaxCount = 100, MaxNameLength = 64;

    /// <summary>A name the cfg line can hold (no ':' ';' '=' or control characters, at most 64 characters) and no
    /// other preset already has (ignoring case; the two shipped names are always taken).</summary>
    public static bool IsValidName(string? name, IEnumerable<string> taken) =>
        IsWellFormedName(name)
        && !taken.Append(PresetColours.DefaultName).Append(PresetColours.DefaultDarkName)
            .Any(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase));

    static bool IsWellFormedName(string? name) =>
        name is { Length: > 0 and <= MaxNameLength } && name.Trim() == name
        && name.IndexOfAny([':', ';', '=']) < 0 && !name.Any(char.IsControl);

    static bool IsKey(string k) => k.Length is > 0 and <= 128 && k.IndexOfAny([':', ';', '=']) < 0 && !k.Any(char.IsWhiteSpace);

    /// <summary>A preset's colors as they may be kept: valid keys with "#rrggbb" values (lower case), the first of a
    /// repeated key.</summary>
    public static List<KeyValuePair<string, string>> CleanValues(IEnumerable<KeyValuePair<string, string>> values)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return values.Where(kv => IsKey(kv.Key) && PresetColours.IsHex(kv.Value) && seen.Add(kv.Key))
            .Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.ToLowerInvariant())).ToList();
    }

    /// <summary>The session's lines as presets: a line with a bad, repeated or shipped name is dropped, and so is a
    /// bad color value (the preset's standard then fills it in). A line without its standard (older builds) has it
    /// worked out from its colors here, once, so later edits can't flip it.</summary>
    public static List<ColorPreset> Load(IReadOnlyList<string?>? lines)
    {
        var presets = new List<ColorPreset>();
        foreach (var line in lines ?? [])
        {
            if (presets.Count == MaxCount) break;
            if (string.IsNullOrEmpty(line) || line.Contains('\n') || line.Contains('\r')) continue;
            var p = ColorPresets.ParseLine(0, line);
            if (!IsValidName(p.Name, presets.Select(q => q.Name))) continue;
            p = p with { Values = CleanValues(p.Values) };
            presets.Add(p with { Light = p.Light ?? PresetColours.IsLight(p) });
        }
        return presets;
    }

    /// <summary>GRT's Color-Theme File (Export.. / Import.. in the Appearance window).</summary>
    public const string ThemeExtension = ".colortheme";

    /// <summary>Larger files are no theme (GRT's run to about 15 KB).</summary>
    public const long MaxThemeBytes = 1 << 20;

    /// <summary>A preset as GRT writes a .colortheme: its cfg line with one part per line ("Name:tab:scroll:winbg",
    /// then "key:description:#rrggbb"), CRLF between them and none at the end; the descriptions are the keys' labels
    /// (ColorPresets.Description).</summary>
    public static string ThemeText(ColorPreset p) =>
        string.Join("\r\n", new[] { $"{p.Name}:{F(p.ColoredTabPanel)}:{F(p.ColoredScrollbars)}:{F(p.ColoredWindowBg)}" }
            .Concat(p.Values.Select(kv => $"{kv.Key}:{ColorPresets.Description(kv.Key)}:{kv.Value}")));

    static string F(bool b) => b ? "1" : "0";

    /// <summary>A .colortheme's preset (any line ends, blank lines skipped, bad colors dropped), its standard worked
    /// out from its colors; null when it has no valid name or no valid color. The name may be taken: the caller
    /// asks for another.</summary>
    public static ColorPreset? ParseTheme(string text)
    {
        var lines = text.TrimStart('\uFEFF').Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        if (lines.Count < 2 || lines.Any(l => l.Contains(';'))) return null;
        var p = ColorPresets.ParseLine(0, string.Join(';', lines));
        if (!IsWellFormedName(p.Name)) return null;
        p = p with { Values = CleanValues(p.Values) };
        return p.Values.Count == 0 ? null : p with { Light = PresetColours.IsLight(p) };
    }

    /// <summary>The user's presets as session lines; null when there are none.</summary>
    public static IReadOnlyList<string>? Save(ColorPresets presets) =>
        presets.All.Skip(presets.ShippedCount).Select(ColorPresets.CfgLine).ToList() is { Count: > 0 } l ? l : null;
}
