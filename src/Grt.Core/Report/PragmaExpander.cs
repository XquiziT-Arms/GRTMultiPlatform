// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;

namespace Grt.Core.Report;

/// <summary>The value of <c>~~source.Property("fmt unit")~~</c>; null or a throw → "".</summary>
public delegate string? PragmaSource(string source, string property, string? argument);

/// <summary>Fills a report page's <c>~~pragmas~~</c> before it is parsed (GRT does the same, so a value may carry
/// markup such as the ladder list's <c>__**…**__</c>). Keys without a dot (<c>~~NOTOC~~</c>) → "".
/// <c>~~PrinterPageBreak~~</c> stays for the parser. Picture keys (<c>*.png</c> etc., <c>result.picture.*</c>) stay as the image name.
/// <c>~~~</c> and <c>~~  |  ~~</c> are not pragmas.</summary>
public static class PragmaExpander
{
    static readonly Regex Pragma = new(@"~~(?<key>[A-Za-z_]\w*(?:\.[\w\-]+)*)(?:\(\s*""(?<arg>[^""]*)""\s*\))?~~",
        RegexOptions.Compiled);

    static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".gif", ".bmp"];

    public static string Expand(string template, PragmaSource lookup) => Pragma.Replace(template, m =>
    {
        var key = m.Groups["key"].Value;
        int dot = key.IndexOf('.');
        if (dot < 0) return key.Equals(DokuParser.PageBreakKey, StringComparison.OrdinalIgnoreCase) ? m.Value : "";
        if (Pictures.Any(p => key.EndsWith(p, StringComparison.OrdinalIgnoreCase))
            || key.StartsWith("result.picture.", StringComparison.OrdinalIgnoreCase)) return key;
        try
        {
            return lookup(key[..dot], key[(dot + 1)..], m.Groups["arg"].Success ? m.Groups["arg"].Value : null) ?? "";
        }
        catch (Exception)
        {
            return "";
        }
    });
}
