// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;

namespace Grt.Core;

/// <summary>Some of GRT's database text carries JSON escapes left over from where the entries came from, e.g.
/// the maker "Berry's Bullets". Decode turns each \uXXXX back into its character wherever GMP reads that text
/// (DB rows, plain database files, user files, loads), so lists, choosers, reports and saved files show
/// "Berry's Bullets". A quote, a backslash and control characters stay escaped: decoding those could break a JSON
/// value some field holds, and no name needs them.</summary>
public static class JsonEscapes
{
    /// <summary>The text with every \uXXXX (4 hex digits) decoded, except " \ and control characters; the same
    /// string when there is none.</summary>
    public static string Decode(string text)
    {
        var at = text.IndexOf("\\u", StringComparison.Ordinal);
        if (at < 0) return text;
        var sb = new StringBuilder(text.Length);
        int done = 0;
        while (at >= 0)
        {
            if (at + 6 <= text.Length
                && int.TryParse(text.AsSpan(at + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)
                && code >= 0x20 && code != '"' && code != '\\' && code != 0x7F)
            {
                sb.Append(text, done, at - done).Append((char)code);
                done = at + 6;
                at = text.IndexOf("\\u", done, StringComparison.Ordinal);
            }
            else
                at = text.IndexOf("\\u", at + 2, StringComparison.Ordinal);
        }
        return done == 0 ? text : sb.Append(text, done, text.Length - done).ToString();
    }
}
