// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;

namespace Grt.App;

/// <summary>What build this is, for the title bar and --selftest: "0.1.0 build 57 (03777d2)". The build number is the
/// git commit count and the hash comes from the SDK's informational version, both stamped at build time.</summary>
public static class BuildInfo
{
    public static string Text { get; } = Describe(
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildNumber")?.Value);

    /// <summary>The plain version ("0.1.47"), what the update check compares update.info's version to.</summary>
    public static string Version { get; } = VersionOf(
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public static string VersionOf(string? informationalVersion) =>
        informationalVersion is null ? "?" : informationalVersion.Split('+')[0];

    /// <summary>The red label at the toolbar's right end, as GRT's "PATREON NIGHTLY VERSION".</summary>
    public static string VersionLabel => Strings.Format("VersionLabel", Version);

    public static string WindowTitle => Strings.Get("AppTitle") + " " + Text;

    public static string Describe(string? informationalVersion, string? buildNumber)
    {
        if (informationalVersion is null) return "?";
        var plus = informationalVersion.IndexOf('+');
        var version = plus < 0 ? informationalVersion : informationalVersion[..plus];
        var text = string.IsNullOrEmpty(buildNumber) ? version : $"{version} build {buildNumber}";
        if (plus >= 0 && informationalVersion.Length - plus > 7) text += $" ({informationalVersion.Substring(plus + 1, 7)})";
        return text;
    }
}
