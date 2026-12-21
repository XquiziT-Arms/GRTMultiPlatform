// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's styled label marks: **bold**, //italic//, nestable; a mark with no partner is plain text.</summary>
public class StyledTextTests
{
    static StyledText.Span S(string t, bool b = false, bool i = false) => new(t, b, i);

    [Fact]
    public void Plain() => Assert.Equal([S("just text")], StyledText.Parse("just text"));

    [Fact]
    public void Bold() => Assert.Equal([S("a "), S("b", b: true), S(" c")], StyledText.Parse("a **b** c"));

    [Fact]
    public void Italic_InsideBold() =>
        Assert.Equal([S("x ", b: true), S("y", b: true, i: true), S(" z", b: true)], StyledText.Parse("**x //y// z**"));

    [Fact]
    public void UnclosedMark_IsPlain() =>
        Assert.Equal([S("a "), S("b", b: true), S(" **c")], StyledText.Parse("a **b** **c"));

    [Fact]
    public void LeakNotes_HaveBoldAndItalic_AndNoMarksLeft()
    {
        var spans = StyledText.Parse(Strings.Get("Leak_Notes"));
        Assert.Contains(spans, s => s.Bold);
        Assert.Contains(spans, s => s.Italic);
        Assert.DoesNotContain(spans, s => s.Text.Contains("**") || s.Text.Contains("//"));
    }

    [AvaloniaFact]
    public void Inlines_AreRunsInTheirStyle()
    {
        var runs = StyledText.Inlines("a **b** //c//").OfType<Run>().ToList();
        Assert.Equal(["a ", "b", " ", "c"], runs.Select(r => r.Text));
        Assert.Equal(FontWeight.Bold, runs[1].FontWeight);
        Assert.Equal(FontStyle.Normal, runs[1].FontStyle);
        Assert.Equal(FontStyle.Italic, runs[3].FontStyle);
        Assert.Equal(FontWeight.Normal, runs[3].FontWeight);
    }
}
