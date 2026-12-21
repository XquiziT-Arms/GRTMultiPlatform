// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.PluginHost;

namespace Grt.App.ViewModels;

/// <summary>A plugin's toolbar button: its manifest item and its icon file, resolved against the plugin's
/// folder (either slash); null when the plugin names none or the file is missing, and the plug glyph shows.</summary>
public sealed record PluginButton(PluginItem Item, string? IconPath)
{
    /// <summary>The plugin's tooltip, else its label.</summary>
    public string Tip => Item.Tooltip.Length > 0 ? Item.Tooltip : Item.Label;

    public static PluginButton For(PluginManifest plugin, PluginItem item)
    {
        if (item.Icon.Length == 0) return new(item, null);
        var path = Path.GetFullPath(Path.Combine(plugin.Dir, item.Icon.Replace('\\', '/')));
        return new(item, File.Exists(path) ? path : null);
    }
}
