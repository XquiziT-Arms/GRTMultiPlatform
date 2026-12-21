// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;

namespace Grt.Core;

/// <summary>GRT's database windows' full text search ("Full text search (Leave empty for complete list, wildcards: '*'
/// and '?')"): every whitespace-separated word must appear in one of the table's search
/// columns, case-insensitive; '*' stands for any text and '?' for one character, everything else is literal. The same
/// rule runs as SQL LIKE on GRT's DB (ReloadingDb) and in memory on the user's file (UserDb).</summary>
public static class DbSearch
{
    /// <summary>GRT's search columns per table. The caliber's numeric columns (L1, L2, …) are left
    /// out: a number typed to find a name would hit hundreds of dimensions.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Columns { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["caliber"] = ["cipname", "altname", "standard", "ciporigin", "origin", "ciptype"],
        ["projectile"] = ["mname", "pname", "lotid", "caliber", "gdia", "glen", "gmass", "gUBCS", "cdate", "cby", "mdate", "mby"],
        ["propellant"] = ["mname", "pname", "lotid"],
        ["gun"] = ["name"],
    };

    public static string[] Words(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The SQL haystack: the search columns joined by spaces (a NULL column counts as empty). GRT's
    /// escaped apostrophe (Berry's) reads as ', as the lists show it, so "berry's" finds it.</summary>
    public static string SqlHaystack(string table) =>
        string.Join(" || ' ' || ", Columns[table].Select(c => $"REPLACE(IFNULL({c}, ''), '\\u0027', '''')"));

    /// <summary>A word as a LIKE pattern with ESCAPE '\': its own %, _ and \ are literal, * and ? are wildcards.</summary>
    public static string Like(string word) =>
        "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace('*', '%').Replace('?', '_') + "%";

    /// <summary>True when every word of <paramref name="text"/> is in the entry's search columns.</summary>
    public static bool Matches(string table, Func<string, string> get, string text)
    {
        var words = Words(text);
        if (words.Length == 0) return true;
        var haystack = string.Join(' ', Columns[table].Select(get));
        return words.All(w => Regex.IsMatch(haystack,
            Regex.Escape(w).Replace("\\*", ".*").Replace("\\?", "."), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }
}
