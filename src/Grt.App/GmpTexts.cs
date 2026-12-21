// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App;

/// <summary>Our texts' ids in .locale files: each key's id is GMP_&lt;prefix&gt;.k&lt;rest&gt; (split at the first "_";
/// GMP.k&lt;key&gt; without one), so the translation editor shows them in groups; the shipped gmp.&lt;code&gt;.locale files
/// hold first translations, not yet checked.</summary>
public static class GmpTexts
{
    /// <summary>"Cmd_ExpertMode" → "GMP_Cmd.kExpertMode", "AppTitle" → "GMP.kAppTitle".</summary>
    public static string Id(string key)
    {
        var i = key.IndexOf('_');
        return i > 0 ? $"GMP_{key[..i]}.k{key[(i + 1)..]}" : "GMP.k" + key;
    }

    public static bool IsGmp(string id) => id.StartsWith("GMP.", StringComparison.Ordinal) || id.StartsWith("GMP_", StringComparison.Ordinal);
}
