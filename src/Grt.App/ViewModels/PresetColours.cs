// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>Which of GRT's switches a color follows: always, or only with Colored Window Background, Colored
/// Tabpanel or Colored Scrollbars on.</summary>
public enum ChromePart { Always, Window, Tabs, Scrollbars }

/// <summary>One color preset's colors as the charts read them: its own valid
/// "#rrggbb" values, and for a key it lacks (or holds a bad value for) its standard preset's, Default for a light
/// preset and DefaultDark for a dark one.</summary>
public sealed class PresetColours
{
    public const string DefaultName = "Default", DefaultDarkName = "DefaultDark";

    static readonly ColorPresets Shipped = ColorPresets.Default();

    public static PresetColours Default { get; } = new(Shipped.All.First(p => p.Name == DefaultName), light: true);
    public static PresetColours DefaultDark { get; } = new(Shipped.All.First(p => p.Name == DefaultDarkName), light: false);

    /// <summary>GRT's drawing export with Colors off: Default with
    /// every color turned black or white by <see cref="BlackOrWhite"/>.</summary>
    public static PresetColours DefaultBlackAndWhite { get; } = new(Default, BlackOrWhite);

    readonly Dictionary<string, string> _own;

    PresetColours(ColorPreset p, bool light)
    {
        Name = p.Name;
        Light = light;
        ColoredTabPanel = p.ColoredTabPanel;
        ColoredScrollbars = p.ColoredScrollbars;
        ColoredWindowBg = p.ColoredWindowBg;
        _own = new(StringComparer.Ordinal);
        foreach (var (key, value) in p.Values)
            if (IsHex(value)) _own[key] = value.ToLowerInvariant();
    }

    PresetColours(PresetColours from, Func<string, string> map)
    {
        (Name, Light, ColoredTabPanel, ColoredScrollbars, ColoredWindowBg) =
            (from.Name, from.Light, from.ColoredTabPanel, from.ColoredScrollbars, from.ColoredWindowBg);
        _own = from._own.ToDictionary(kv => kv.Key, kv => map(kv.Value), StringComparer.Ordinal);
    }

    public string Name { get; }

    /// <summary>Drawn on white like Default (the Light theme), or dark like DefaultDark.</summary>
    public bool Light { get; }

    /// <summary>GRT's three switches for the window itself: the tabs, the scroll bars and the window
    /// (panels, text, edit boxes, buttons) in the preset's colors; off, they keep the system look. Default is
    /// 0:0:0, DefaultDark 1:1:1.</summary>
    public bool ColoredTabPanel { get; }
    public bool ColoredScrollbars { get; }
    public bool ColoredWindowBg { get; }

    /// <summary>The preset's switch for the part is on.</summary>
    public bool Shows(ChromePart part) => part switch
    {
        ChromePart.Window => ColoredWindowBg,
        ChromePart.Tabs => ColoredTabPanel,
        ChromePart.Scrollbars => ColoredScrollbars,
        _ => true,
    };

    /// <summary>The shipped preset that fills in what this one lacks.</summary>
    public PresetColours Standard => Light ? Default : DefaultDark;

    public static PresetColours Of(ColorPreset p) => p.Name switch
    {
        DefaultName when SameValues(p, Default) => Default,
        DefaultDarkName when SameValues(p, DefaultDark) => DefaultDark,
        _ => new PresetColours(p, IsLight(p)),
    };

    static bool SameValues(ColorPreset p, PresetColours c) =>
        (p.ColoredTabPanel, p.ColoredScrollbars, p.ColoredWindowBg) == (c.ColoredTabPanel, c.ColoredScrollbars, c.ColoredWindowBg)
        && p.Values.Where(kv => IsHex(kv.Value)).All(kv => c._own.TryGetValue(kv.Key, out var v) && Same(v, kv.Value));

    /// <summary>The two shipped presets by name; a user preset by the standard it keeps, and one without (older
    /// builds) is light when its diagram background (else its window background) is bright (likely: GRT keeps no such
    /// flag).</summary>
    public static bool IsLight(ColorPreset p)
    {
        if (p.Name == DefaultName) return true;
        if (p.Name == DefaultDarkName) return false;
        if (p.Light is { } light) return light;
        string? Value(string key) => p.Values.FirstOrDefault(kv => kv.Key == key && IsHex(kv.Value)).Value;
        return (Value("color_diagram_bg") ?? Value("color_window_bg")) is { } hex && Luminance(hex) > 0.5;
    }

    /// <summary>The key's color, "#rrggbb" (lower case); gray when neither this preset nor its standard has it.</summary>
    public string Hex(string key) =>
        _own.TryGetValue(key, out var v) ? v
        : !ReferenceEquals(Standard, this) && Standard._own.TryGetValue(key, out var s) ? s
        : "#808080";

    /// <summary>This preset or its standard has a color for the key.</summary>
    public bool Has(string key) => _own.ContainsKey(key) || Standard._own.ContainsKey(key);

    /// <summary>The preset holds its own color for the key, different from its standard's.</summary>
    public bool IsEdited(string key) =>
        !ReferenceEquals(Standard, this) && _own.TryGetValue(key, out var v)
        && !(Standard._own.TryGetValue(key, out var s) && Same(v, s));

    /// <summary>GRT's color format: "#RRGGBB".</summary>
    public static bool IsHex(string? s) =>
        s is { Length: 7 } && s[0] == '#' && s.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0;

    /// <summary>GRT's brightness int((11·R + 16·G + 5·B) / 32): below 240 black, else white.</summary>
    public static string BlackOrWhite(string hex)
    {
        int C(int i) => int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (11 * C(1) + 16 * C(3) + 5 * C(5)) / 32 < 240 ? "#000000" : "#ffffff";
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static double Luminance(string hex)
    {
        double C(int i) => int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        return 0.299 * C(1) + 0.587 * C(3) + 0.114 * C(5);
    }
}
