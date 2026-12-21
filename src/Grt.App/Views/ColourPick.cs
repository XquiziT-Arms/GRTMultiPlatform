// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A view that draws itself in the preset's colors: the GRT keys it draws in.</summary>
public interface IPresetColourKeys
{
    IReadOnlyList<string> PresetKeys { get; }
}

/// <summary>The Appearance window's pick mode: the preset colors a spot of a window shows. Walks up
/// from the visual under the spot; each brush there (text, then background) is matched by reference against the
/// brushes the application's preset keys resolve to, so a key is found even with its switch off (the theme's
/// brush). A drawn view names its own keys and ends the walk.</summary>
public static class ColourPick
{
    public static IReadOnlyList<PickedColour> At(Visual root, Point p)
    {
        var found = new List<PickedColour>();
        bool text = false, back = false;
        for (var v = root.GetVisualAt(p); v is not null; v = v.GetVisualParent())
        {
            if (v is IPresetColourKeys drawn)
            {
                found.AddRange(drawn.PresetKeys.Select(k => new PickedColour(k, ChromePart.Always)));
                break;
            }
            if (v is not StyledElement el) continue;
            foreach (var prop in AvaloniaPropertyRegistry.Instance.GetRegistered(v))
            {
                var isText = prop.Name == "Foreground";
                var isBack = prop.Name is "Background" or "Fill";
                if ((!isText || text) && (!isBack || back) || v.GetValue(prop) is not IBrush brush) continue;
                var keys = KeysOf(el, brush);
                if (keys.Count == 0) continue;
                found.AddRange(keys);
                if (isText) text = true; else back = true;
            }
            if (back) break;   // what lies under a background doesn't show
        }
        return found.Distinct().ToList();
    }

    static List<PickedColour> KeysOf(StyledElement el, IBrush brush) =>
        PresetChrome.Keys
            .Where(k => el.TryFindResource(k.Key, el.ActualThemeVariant, out var r) && ReferenceEquals(r, brush))
            .Select(k => new PickedColour(k.Preset, k.Part))
            .ToList();
}
