// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.PluginHost;

/// <summary>One color scheme as Get_ColorPreset returns it; Values keep the cfg order and raw text. Light is a user
/// preset's standard (true: Default, false: DefaultDark), kept as a fifth head field of its cfg line; null when
/// the line has none (the shipped lines, GRT's lines, older builds).</summary>
public sealed record ColorPreset(int Id, string Name, bool ColoredTabPanel, bool ColoredScrollbars, bool ColoredWindowBg,
    IReadOnlyList<KeyValuePair<string, string>> Values, bool? Light = null);

/// <summary>The color presets in GRT's cfg format ("ColorPreset" lines); ids are their 0-based order. The
/// cfg's presets are the shipped ones and stay as they are; the user's own presets follow them and can be added,
/// replaced (edited, renamed) and removed. The list is swapped whole, so the plugin host may read it from any
/// thread.</summary>
public sealed class ColorPresets
{
    readonly object _gate = new();
    ColorPreset[] _all;
    int _current;

    public ColorPresets(IEnumerable<string> cfgLines)
    {
        var all = new List<ColorPreset>();
        int active = 0;
        foreach (var line in cfgLines)
        {
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (key == "ColorPresetActive")
                active = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0;
            else if (key == "ColorPreset")
                all.Add(ParseLine(all.Count, value));
        }
        _all = all.ToArray();
        ShippedCount = _all.Length;
        _current = active >= 0 && active < _all.Length ? active : 0;
    }

    /// <summary>One cfg preset line's value ("Name:tab:scroll:winbg;key:description:value;…"); the description is
    /// dropped and the value kept raw.</summary>
    public static ColorPreset ParseLine(int id, string text)
    {
        var parts = text.Split(';');
        var head = parts[0].Split(':');
        string Flag(int i) => i < head.Length ? head[i] : "0";
        var values = parts.Skip(1)
            .Select(p => (p, first: p.IndexOf(':'), last: p.LastIndexOf(':')))
            .Where(t => t.first >= 0 && t.last > t.first)
            .Select(t => new KeyValuePair<string, string>(t.p[..t.first], t.p[(t.last + 1)..]))
            .ToList();
        bool? light = head.Length > 4 && head[4] is "0" or "1" ? head[4] == "1" : null;
        return new ColorPreset(id, head[0], Flag(1) == "1", Flag(2) == "1", Flag(3) == "1", values, light);
    }

    /// <summary>The preset as a cfg line's value, in GRT's format with empty descriptions (and its standard after the
    /// flags when it has one).</summary>
    public static string CfgLine(ColorPreset p)
    {
        static string F(bool b) => b ? "1" : "0";
        var light = p.Light is { } l ? ":" + F(l) : "";
        return string.Join(';', new[] { $"{p.Name}:{F(p.ColoredTabPanel)}:{F(p.ColoredScrollbars)}:{F(p.ColoredWindowBg)}{light}" }
            .Concat(p.Values.Select(kv => $"{kv.Key}::{kv.Value}")));
    }

    /// <summary>The shipped presets, Default (light) and DefaultDark (embedded ColorPresets.cfg, written by
    /// tools/make-color-presets.py).</summary>
    public static ColorPresets Default() => new(ShippedLines());

    static IEnumerable<string> ShippedLines()
    {
        using var s = typeof(ColorPresets).Assembly.GetManifestResourceStream("Grt.PluginHost.ColorPresets.cfg")
            ?? throw new InvalidOperationException("ColorPresets.cfg resource missing");
        using var r = new StreamReader(s);
        return r.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
    }

    // the color keys' labels (embedded ColorPresetLabels.txt, "key=label" lines, written by tools/make-color-presets.py)
    static readonly Lazy<Dictionary<string, string>> Labels = new(() =>
    {
        using var s = typeof(ColorPresets).Assembly.GetManifestResourceStream("Grt.PluginHost.ColorPresetLabels.txt")
            ?? throw new InvalidOperationException("ColorPresetLabels.txt resource missing");
        using var r = new StreamReader(s);
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in r.ReadToEnd().Split('\n'))
            if (line.TrimEnd('\r') is var l && l.IndexOf('=') is var eq and > 0)
                all.TryAdd(l[..eq], l[(eq + 1)..]);
        return all;
    });

    /// <summary>A color key's short label ("list background alternate"); "" for a key without one.</summary>
    public static string Description(string key) => Labels.Value.GetValueOrDefault(key, "");

    /// <summary>How many presets came from the cfg (the shipped ones); the user's follow them.</summary>
    public int ShippedCount { get; }

    public bool IsShipped(int id) => id >= 0 && id < ShippedCount;

    public IReadOnlyList<ColorPreset> All => Volatile.Read(ref _all);
    public int CurrentId => Volatile.Read(ref _current);

    public ColorPreset Current
    {
        get
        {
            var all = All;
            return all[Math.Clamp(CurrentId, 0, all.Count - 1)];
        }
    }

    public ColorPreset? Find(int id) => All is var all && id >= 0 && id < all.Count ? all[id] : null;

    /// <summary>Raised (on the caller's thread) after the current preset changes: picked, edited, replaced or moved to
    /// another id.</summary>
    public event Action<ColorPreset>? Changed;

    /// <summary>Raised (on the caller's thread) after the list changes: a preset added, replaced or removed, or the
    /// user's swapped. The open color editors rebuild their pickers from All.</summary>
    public event Action? ListChanged;

    public void Select(int id)
    {
        ColorPreset preset;
        bool moved;
        lock (_gate)
        {
            if (Find(id) is not { } p) throw new ArgumentOutOfRangeException(nameof(id), id, "unknown color preset");
            preset = p;
            moved = Interlocked.Exchange(ref _current, id) != id;
        }
        if (moved) Changed?.Invoke(preset);
    }

    /// <summary>A new user preset at the end.</summary>
    public ColorPreset Add(string name, bool coloredTabPanel, bool coloredScrollbars, bool coloredWindowBg,
        IReadOnlyList<KeyValuePair<string, string>> values, bool? light = null)
    {
        ColorPreset p;
        lock (_gate)
        {
            p = new ColorPreset(_all.Length, name, coloredTabPanel, coloredScrollbars, coloredWindowBg, values.ToList(), light);
            Volatile.Write(ref _all, [.. _all, p]);
        }
        ListChanged?.Invoke();
        return p;
    }

    /// <summary>A user preset's new name, flags or colors (its Id says which).</summary>
    public void Replace(ColorPreset p)
    {
        lock (_gate)
        {
            if (p.Id < ShippedCount || p.Id >= _all.Length) throw new InvalidOperationException("not a user color preset");
            var all = (ColorPreset[])_all.Clone();
            all[p.Id] = p with { Values = p.Values.ToList() };
            Volatile.Write(ref _all, all);
        }
        ListChanged?.Invoke();
        if (p.Id == CurrentId) Changed?.Invoke(Current);
    }

    /// <summary>Removes a user preset that is not the current one; the later ids close up (a current one above it
    /// moves down, and Changed tells its new id).</summary>
    public void Remove(int id)
    {
        bool moved;
        lock (_gate)
        {
            if (id < ShippedCount || id >= _all.Length) throw new InvalidOperationException("not a user color preset");
            if (id == _current) throw new InvalidOperationException("the current color preset");
            Volatile.Write(ref _all, Renumber(_all.Where((_, i) => i != id)));
            moved = _current > id;
            if (moved) Interlocked.Decrement(ref _current);
        }
        ListChanged?.Invoke();
        if (moved) Changed?.Invoke(Current);
    }

    /// <summary>The user's presets from the session, in place of the ones held; when the current one is gone, the
    /// standard (DefaultDark, id 1) is current again.</summary>
    public void SetUser(IEnumerable<ColorPreset> user)
    {
        bool fellBack;
        lock (_gate)
        {
            Volatile.Write(ref _all, Renumber(_all.Take(ShippedCount).Concat(user)));
            fellBack = _current >= _all.Length;
            if (fellBack) Volatile.Write(ref _current, Math.Min(1, _all.Length - 1));
        }
        ListChanged?.Invoke();
        if (fellBack) Changed?.Invoke(Current);
    }

    static ColorPreset[] Renumber(IEnumerable<ColorPreset> presets) =>
        presets.Select((p, i) => p with { Id = i, Values = p.Values.ToList() }).ToArray();
}
