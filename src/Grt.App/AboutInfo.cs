// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App;

/// <summary>Who made GRTMultiPlatform and under which terms: our copyright, the license and notice (LICENSE and NOTICE at
/// the repo root, embedded at build time). Names stay as written in every language.</summary>
public static class AboutInfo
{
    public const string Copyright = "© 2026 XquiziT Arms";
    public const string Owner = "XquiziT Arms";
    /// <summary>The line at the foot of every printed page.</summary>
    public const string PrintFooter = "GRTMultiPlatform © XquiziT Arms";

    public static string LicenseText => Resource("GRTMultiPlatform.LICENSE");
    public static string NoticeText => Resource("GRTMultiPlatform.NOTICE");

    static string Resource(string name)
    {
        using var s = typeof(AboutInfo).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"no embedded {name}");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }
}
