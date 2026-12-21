// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;
using Xunit;

namespace Grt.Core.Tests.Report;

public class PragmaExpanderTests
{
    static readonly List<(string, string, string?)> Calls = [];

    static string? Lookup(string source, string property, string? arg)
    {
        Calls.Add((source, property, arg));
        return source == "result" && property == "Pmax" ? $"[{arg}]" : null;
    }

    [Fact]
    public void Expand_PassesSourcePropertyAndArgument()
    {
        Calls.Clear();
        Assert.Equal("p=[0 psi]", PragmaExpander.Expand("p=~~result.Pmax(\"0 psi\")~~", Lookup));
        Assert.Equal(("result", "Pmax", "0 psi"), Calls.Single());
    }

    [Fact]
    public void Expand_NoArgument_IsNull() => Assert.Equal("[]", PragmaExpander.Expand("~~result.Pmax~~", Lookup));

    [Fact]
    public void Expand_UnknownOrNull_IsEmpty() => Assert.Equal("ab", PragmaExpander.Expand("a~~work.Nope~~b", Lookup));

    [Fact]
    public void Expand_ThrowingSource_IsEmpty() =>
        Assert.Equal("ab", PragmaExpander.Expand("a~~x.y~~b", (_, _, _) => throw new InvalidOperationException()));

    [Theory]
    [InlineData("~~PrinterPageBreak~~", "~~PrinterPageBreak~~")]
    [InlineData("~~printerpagebreak~~", "~~printerpagebreak~~")]
    [InlineData("~~NOTOC~~", "")]
    [InlineData("{{~~result.diagramcurves.png~~?100%}}", "{{result.diagramcurves.png?100%}}")]
    [InlineData("{{~~result.picture.target 1~~}}", "{{~~result.picture.target 1~~}}")]
    [InlineData("~~result.picture.target~~", "result.picture.target")]
    [InlineData("^ a ^~~~", "^ a ^~~~")]
    [InlineData("~~  |  ~~", "~~  |  ~~")]
    public void Expand_SpecialKeys(string text, string expected) =>
        Assert.Equal(expected, PragmaExpander.Expand(text, (_, _, _) => "V"));

    [Fact]
    public void Expand_DefaultFull_NoPragmaLeft()
    {
        var text = File.ReadAllText(Path.Combine(Repo.Root, "reports", "en", "report", "default-full.txt"));
        var expanded = PragmaExpander.Expand(text, (_, _, _) => null);
        Assert.DoesNotMatch(@"~~[A-Za-z_]\w*\.\w", expanded);
        Assert.Contains("{{ caliber.drawing.png?360x360 }}", expanded);
    }
}
