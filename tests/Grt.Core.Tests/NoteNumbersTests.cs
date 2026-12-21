// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

/// <summary>The note's coloured numbers: whole numbers and numbers with a decimal point.</summary>
public class NoteNumbersTests
{
    static List<(string Text, bool IsDecimal)> Tokens(string text) =>
        NoteNumbers.Find(text).Select(t => (text.Substring(t.Start, t.Length), t.IsDecimal)).ToList();

    [Fact]
    public void WholeAndDecimal_AreTold_Apart() =>
        Assert.Equal([("42", false), ("2.65", true)], Tokens("seated 42 grain at 2.65 in"));

    [Fact]
    public void DigitsInsideWords_AreColoured_AsTheOldView() =>
        Assert.Equal([("550", false), ("6.5", true)], Tokens("N550, 6.5CM"));

    [Fact]
    public void APointWithoutDigitsAfterIt_IsNotDecimal() =>
        Assert.Equal([("5", false), ("5", false)], Tokens("5. and .5"));

    [Fact]
    public void ACommaIsNotADecimalPoint() =>
        Assert.Equal([("1", false), ("5", false)], Tokens("1,5"));

    [Fact]
    public void AVersion_IsOneDecimal_ThenAWholeNumber() =>
        Assert.Equal([("1.2", true), ("3", false)], Tokens("1.2.3"));

    [Fact]
    public void NoDigits_NoTokens() => Assert.Empty(Tokens("no numbers here"));

    [Fact]
    public void OtherScriptsDigits_AreNotNumbers() => Assert.Empty(Tokens("٣"));
}
