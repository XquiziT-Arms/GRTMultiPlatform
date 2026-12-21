// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;

namespace Grt.Core.Import;

/// <summary>Input rules shared by the chronograph readers (with the spec's fixes):
/// a leading BOM is dropped and NULs become spaces; CR, LF and CRLF end lines; lines are trimmed and empty ones
/// skipped; fields are quote-aware; numbers are invariant, and a ';' or tab file also takes a ',' decimal. Keyword
/// compares ignore case, as Xojo's = does.</summary>
static class ImportText
{
    public const double FtToM = Grt.Engine.Units.Foot;

    public static IEnumerable<string> Lines(string text) =>
        text.TrimStart('﻿').Replace('\0', ' ').ReplaceLineEndings("\n").Split('\n')
            .Select(l => l.Trim()).Where(l => l.Length > 0);

    /// <summary>The fields of a line split on <paramref name="sep"/> outside double quotes, quotes removed ("" inside
    /// quotes is one "), each trimmed.</summary>
    public static List<string> Fields(string line, char sep)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (ch == sep && !quoted)
            {
                fields.Add(field.ToString().Trim());
                field.Clear();
            }
            else field.Append(ch);
        }
        fields.Add(field.ToString().Trim());
        return fields;
    }

    public static bool TryNumber(string s, char sep, out double v)
    {
        if (sep is ';' or '\t') s = s.Replace(',', '.');
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    public static bool TryInt(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    public static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>m/s from a velocity in <paramref name="unit"/>: fps, ft/s and ft/sec are feet; anything else is taken as it is.</summary>
    public static double Ms(double v, string unit) => Is(unit, "fps") || Is(unit, "ft/s") || Is(unit, "ft/sec") ? v * FtToM : v;
}
