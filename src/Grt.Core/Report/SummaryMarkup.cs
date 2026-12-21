// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.RegularExpressions;

namespace Grt.Core.Report;

/// <summary>A run of the results heading with its look: Size 0 is the body text, 2–6 the number of '=' around it
/// (6 the largest).</summary>
public sealed record SummarySpan(string Text, int Size, bool Bold, bool Italic, bool Underline, bool Highlight);

/// <summary>One line of the results heading; Rule 1–3 is a separator line from thin (----) to thick (------).</summary>
public sealed record SummaryLine(IReadOnlyList<SummarySpan> Spans, int Rule = 0);

/// <summary>GRT's results heading markup ("Title &amp; Summary"): <c>==text==</c> up to
/// <c>======text======</c> sizes, <c>!!highlighted!!</c>, <c>**bold**</c>, <c>//slanted//</c>, <c>__underlined__</c>, a line of
/// 4–6 dashes a separator. The marks toggle and may run over line ends (GRT's default sets lines 2 and 3 in one
/// <c>==…==</c>). A mark with no partner after it is text. Placeholders are filled by <c>fill</c> in each run after the marks are
/// read, so an empty value or one with marks in it (a path's) leaves the layout alone.</summary>
public static class SummaryMarkup
{
    /// <summary>GRT's default "Title &amp; Summary"; the {kText…} words are filled by the app.</summary>
    public const string Default = "!!===~~work.CaliberName~~===!!\n"
        + "==!!{kTextGeschoss}:!! //~~work.ProjectileName~~//, !!{kTextTreibladung}:!! //~~work.PropellantName~~, ~~work.mc~~// ~~work.ifladder~~\n"
        + "!!L3/CL:!! //~~work.caselen~~//, !!L6/OAL:!! //~~work.oal~~//, !!{kTextSetztiefe}:!! //~~work.gdepth~~//, "
        + "!!{kTextGeschosslaenge}:!! //~~work.glen~~//, !!{kTextHuelsenvolumen}:!! //~~work.casevol~~//==\n"
        + "----";

    /// <summary>GRT's Add menu: three groups, each name inserted as <c>~~source.name~~</c>.</summary>
    public static readonly IReadOnlyList<(string Source, IReadOnlyList<string> Names)> AddMenu =
    [
        ("file", ["name", "path"]),
        ("result", ["BarrelTime", "BulletLeadTime", "BurnOutPos", "BurnOutTime", "BurnRatio", "Efficiency", "Factors", "Impulse",
            "ImpulseProjectile", "ImpulsePropellant", "IPSCFactor", "LoadRatio", "MaxPressure", "MIPFactor", "MuzzleEnergy",
            "MuzzlePressure", "MuzzleRPM", "MuzzleVelocity", "OBT", "OutflowVelocity", "RecoilEnergy", "RecoilForce",
            "RecoilVelocity"]),
        ("work", ["a0", "Aeff", "b", "Ba", "caliber", "CaliberName", "caselen", "casevol", "Dbul", "Dz", "g1bc", "g7bc", "g7ff",
            "gdepth", "gdepthc", "gdepthmax", "glen", "gsd", "gtaildiaA", "gtaildiaB", "gtailh", "gtailtype", "gUBCS", "ifladder",
            "k", "laddercnt", "ladderlist", "laddermc", "mc", "mp", "oal", "pc", "pcd", "pmaxZul", "pmethod", "ProjectileName",
            "PropellantName", "ps", "pt", "Qex", "sebert", "Vb", "xe", "xeEff", "z1", "z2"]),
    ];

    static string Token(string source, string name) => $"~~{source}.{name}~~";

    /// <summary>Whether the text has the placeholder; GRT checks it in the Add menu.</summary>
    public static bool Uses(string text, string source, string name) =>
        text.Contains(Token(source, name), StringComparison.OrdinalIgnoreCase);

    /// <summary>GRT's Add: the placeholder at the caret.</summary>
    public static string Insert(string text, int caret, string source, string name) =>
        text.Insert(Math.Clamp(caret, 0, text.Length), Token(source, name));

    static readonly Regex RuleLine = new(@"^-{4,6}$", RegexOptions.Compiled);
    static readonly string[] Marks = ["!!", "**", "//", "__"];

    public static IReadOnlyList<SummaryLine> Parse(string text, Func<string, string>? fill = null)
    {
        var raw = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        while (raw.Count > 0 && raw[0].Trim().Length == 0) raw.RemoveAt(0);
        while (raw.Count > 0 && raw[^1].Trim().Length == 0) raw.RemoveAt(raw.Count - 1);
        var body = string.Join("\n", raw.Select(l => l.Trim()));

        var lines = new List<SummaryLine>();
        var spans = new List<SummarySpan>();
        var run = new StringBuilder();
        int size = 0;
        bool bold = false, italic = false, underline = false, highlight = false;
        void Flush()
        {
            var t = fill == null ? run.ToString() : fill(run.ToString());
            if (t.Length > 0) spans.Add(new(t, size, bold, italic, underline, highlight));
            run.Clear();
        }
        for (int i = 0; i < body.Length;)
        {
            char c = body[i];
            if (c == '\n')
            {
                Flush();
                lines.Add(new(spans));
                spans = [];
                i++;
                continue;
            }
            if (spans.Count == 0 && run.Length == 0 && RuleLine.IsMatch(Line(body, i)))
            {
                var rule = Line(body, i);
                lines.Add(new([], rule.Length - 3));
                i += rule.Length + 1;
                if (i > body.Length) return lines;   // the last line was the rule
                continue;
            }
            if (c == '=')
            {
                int n = Run(body, i, '=');
                if (n >= 2 && (size > 0 || HasEqualsRun(body, i + n)))
                {
                    Flush();
                    size = size > 0 ? 0 : Math.Min(n, 6);
                    i += n;
                    continue;
                }
                run.Append(body, i, n);
                i += n;
                continue;
            }
            var mark = Marks.FirstOrDefault(m => body.AsSpan(i).StartsWith(m));
            if (mark != null)
            {
                bool open = mark switch { "!!" => highlight, "**" => bold, "//" => italic, _ => underline };
                if (open || body.IndexOf(mark, i + 2, StringComparison.Ordinal) >= 0)
                {
                    Flush();
                    switch (mark)
                    {
                        case "!!": highlight = !highlight; break;
                        case "**": bold = !bold; break;
                        case "//": italic = !italic; break;
                        default: underline = !underline; break;
                    }
                    i += 2;
                    continue;
                }
            }
            run.Append(c);
            i++;
        }
        Flush();
        if (body.Length > 0) lines.Add(new(spans));
        return lines;
    }

    static string Line(string s, int i)
    {
        int end = s.IndexOf('\n', i);
        return end < 0 ? s[i..] : s[i..end];
    }

    static int Run(string s, int i, char c)
    {
        int n = 0;
        while (i + n < s.Length && s[i + n] == c) n++;
        return n;
    }

    static bool HasEqualsRun(string s, int from) => s.IndexOf("==", from, StringComparison.Ordinal) >= 0;
}
