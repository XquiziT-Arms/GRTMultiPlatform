// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;

namespace Grt.Core;

/// <summary>A number in a note's text: whole, or with a decimal point.</summary>
public readonly record struct NumberToken(int Start, int Length, bool IsDecimal);

/// <summary>The numbers the note editor colors: ASCII digits with an optional ".digits" part, also
/// inside words ("N550"), as the old read-only note view.</summary>
public static partial class NoteNumbers
{
    public static IEnumerable<NumberToken> Find(string text)
    {
        foreach (Match m in Number().Matches(text))
            yield return new NumberToken(m.Index, m.Length, m.Groups[1].Success);
    }

    [GeneratedRegex(@"[0-9]+(\.[0-9]+)?")]
    private static partial Regex Number();
}
