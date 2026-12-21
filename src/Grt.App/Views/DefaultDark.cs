// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.PluginHost;

namespace Grt.App.Views;

/// <summary>The shipped DefaultDark color preset, the colors the dark theme draws the diagrams with.</summary>
public static class DefaultDark
{
    static readonly IReadOnlyDictionary<string, string> Preset =
        ColorPresets.Default().All.First(p => p.Name == "DefaultDark").Values.ToDictionary();

    /// <summary>The color of a preset key, as "#rrggbb".</summary>
    public static string Hex(string key) => Preset[key];
}
