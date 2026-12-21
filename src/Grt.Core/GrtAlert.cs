// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.RegularExpressions;

namespace Grt.Core;

/// <summary>One of GRT's alert texts in a language file: <c>[icon][title][message][info][&amp;button][][]</c>, with
/// <c>|</c> for a line break. Some translations put spaces between the brackets.</summary>
public sealed partial record GrtAlert(string Title, string Message, string Info, string Button)
{
    /// <summary>The dialog text: the message, a blank line, then the info.</summary>
    public string Text => Info.Length == 0 ? Message : Message + "\n\n" + Info;

    /// <summary>All the buttons, first (the default) to last; <see cref="Button"/> is the first.</summary>
    public IReadOnlyList<string> Buttons { get; init; } = [Button];

    /// <summary>Null when the text has fewer than the five segments up to the button.</summary>
    public static GrtAlert? Parse(string text)
    {
        var s = Segment().Matches(text).Select(m => m.Groups[1].Value.Trim()).ToList();
        if (s.Count < 5) return null;
        static string Lines(string v) => string.Join("\n", v.Split('|').Select(l => l.Trim()));
        var buttons = s.Skip(4).Select(b => b.Replace("&", "").Trim()).Where(b => b.Length > 0).ToList();
        return new GrtAlert(s[1], Lines(s[2]), Lines(s[3]), s[4].Replace("&", "").Trim()) { Buttons = buttons };
    }

    [GeneratedRegex(@"\[([^\]]*)\]")]
    private static partial Regex Segment();
}
