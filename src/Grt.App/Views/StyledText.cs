// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Grt.App.Views;

/// <summary>GRT's styled label marks (UniversalStyledTextLabel): **bold** and //italic//, which may nest. A mark with
/// no partner after it is plain text.</summary>
public static class StyledText
{
    public sealed record Span(string Text, bool Bold, bool Italic);

    public static IReadOnlyList<Span> Parse(string text)
    {
        var spans = new List<Span>();
        var run = new StringBuilder();
        bool bold = false, italic = false;
        void Flush()
        {
            if (run.Length > 0) spans.Add(new(run.ToString(), bold, italic));
            run.Clear();
        }
        for (int i = 0; i < text.Length;)
        {
            string? mark = text.AsSpan(i).StartsWith("**") ? "**" : text.AsSpan(i).StartsWith("//") ? "//" : null;
            bool open = mark == "**" ? bold : italic;
            if (mark != null && (open || text.IndexOf(mark, i + 2, StringComparison.Ordinal) >= 0))
            {
                Flush();
                if (mark == "**") bold = !bold;
                else italic = !italic;
                i += 2;
            }
            else run.Append(text[i++]);
        }
        Flush();
        return spans;
    }

    public static InlineCollection Inlines(string text)
    {
        var inlines = new InlineCollection();
        foreach (var s in Parse(text))
            inlines.Add(new Run(s.Text)
            {
                FontWeight = s.Bold ? FontWeight.Bold : FontWeight.Normal,
                FontStyle = s.Italic ? FontStyle.Italic : FontStyle.Normal,
            });
        return inlines;
    }
}
