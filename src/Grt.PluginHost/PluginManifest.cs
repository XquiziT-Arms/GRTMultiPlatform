// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;

namespace Grt.PluginHost;

/// <summary>A menu or toolbar entry; FullId (plugin id + "." + id) is what MenuAction/ToolbarAction carry.</summary>
public sealed record PluginItem(string Id, string FullId, string Label, string Tooltip, string Icon,
    bool Enabled, bool Checked, bool Toolbar);

/// <summary>A plugin's com.grt.plugin.xml (doku plugin-api-manifest).</summary>
public sealed class PluginManifest
{
    public required string Path { get; init; }
    public required string Dir { get; init; }
    public required string Name { get; init; }
    public required string Id { get; init; }
    public required string Version { get; init; }
    public required string Provider { get; init; }
    public required string Description { get; init; }
    public required string LaunchWindows { get; init; }
    public required string LaunchLinux { get; init; }
    public required string LaunchMacos { get; init; }
    public required bool OnDemand { get; init; }
    public required string LaunchArgs { get; init; }
    public required double StartTimeout { get; init; }
    public required bool Enabled { get; init; }
    public required IReadOnlyList<PluginItem> MenuItems { get; init; }
    public required IReadOnlyList<PluginItem> ToolbarItems { get; init; }
    Dictionary<string, bool> Events { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public static PluginManifest Load(string path)
    {
        var plugin = XDocument.Load(path).Root?.Element("plugin")
            ?? throw new FormatException($"{path}: no <plugin> element");
        var id = A(plugin, "id");
        if (id.Length == 0) throw new FormatException($"{path}: <plugin> has no id");

        PluginItem Item(XElement e, bool toolbar) => new(A(e, "id"), id + "." + A(e, "id"), A(e, "label"),
            A(e, "tooltip"), A(e, "icon"), B(e, "enabled", true), B(e, "checked", false), toolbar);

        var events = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var ev in plugin.Element("registerevent")?.Elements("event") ?? [])
            events[A(ev, "name")] = B(ev, "enabled", false);

        return new PluginManifest
        {
            Path = System.IO.Path.GetFullPath(path),
            Dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!,
            Name = A(plugin, "name"),
            Id = id,
            Version = A(plugin, "version"),
            Provider = A(plugin, "provider"),
            Description = A(plugin, "description"),
            LaunchWindows = A(plugin, "launch-windows"),
            LaunchLinux = A(plugin, "launch-linux"),
            LaunchMacos = A(plugin, "launch-macos"),
            OnDemand = string.Equals(A(plugin, "launch-type"), "ondemand", StringComparison.OrdinalIgnoreCase),
            LaunchArgs = A(plugin, "launch-args"),
            // GRT reads "startTimeout"; the help documents "start-timeout". Either works,
            // the camelCase one first. No documented default; 5 s is lenient so a slow start is not reported as a failure.
            StartTimeout = double.TryParse(plugin.Attribute("startTimeout") != null ? A(plugin, "startTimeout") : A(plugin, "start-timeout"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var t) && t > 0 ? t : 5.0,
            Enabled = B(plugin, "enabled", true),
            // R9: only leaf menuitems fire actions; submenus are containers.
            MenuItems = (plugin.Element("menu")?.Descendants("menuitem") ?? [])
                .Where(e => !e.Elements("menuitem").Any()).Select(e => Item(e, false)).ToList(),
            ToolbarItems = (plugin.Element("toolbar")?.Elements("toolbaritem") ?? []).Select(e => Item(e, true)).ToList(),
            Events = events,
        };
    }

    static string A(XElement e, string name) => ((string?)e.Attribute(name))?.Trim() ?? "";

    static bool B(XElement e, string name, bool fallback) =>
        e.Attribute(name) is { } a ? string.Equals(a.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase) : fallback;

    /// <summary>R8: Attached unless turned off; every other event only when registered "true".</summary>
    public bool Wants(string eventName) =>
        Events.TryGetValue(eventName, out var on) ? on : string.Equals(eventName, "Attached", StringComparison.OrdinalIgnoreCase);

    public PluginItem? Item(string fullId) =>
        MenuItems.Concat(ToolbarItems).FirstOrDefault(i => i.FullId == fullId);

    /// <summary>This OS's executable as a full path, or null when unset or not on disk.</summary>
    public string? Executable()
    {
        var rel = OperatingSystem.IsWindows() ? LaunchWindows
            : OperatingSystem.IsMacOS() && LaunchMacos.Length > 0 ? LaunchMacos
            : LaunchLinux;
        if (rel.Length == 0) return null;
        var sep = System.IO.Path.DirectorySeparatorChar;
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(Dir, rel.Replace('\\', sep).Replace('/', sep)));
        return File.Exists(full) ? full : null;
    }

    /// <summary>Whether <paramref name="fullPath"/> lies inside the plugin's folder. A launch path outside it (absolute,
    /// or with "..") is allowed, as in GRT, since the manifest is a file the user installed; the host logs it.</summary>
    public bool IsInFolder(string fullPath)
    {
        var dir = System.IO.Path.GetFullPath(Dir);
        if (!dir.EndsWith(System.IO.Path.DirectorySeparatorChar)) dir += System.IO.Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return System.IO.Path.GetFullPath(fullPath).StartsWith(dir, cmp);
    }
}
