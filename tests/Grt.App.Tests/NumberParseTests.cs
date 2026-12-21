// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>"62,000" typed in an English UI was read as 62. A comma with exactly three digits
/// after one to three leading digits is a thousands separator under a UI language that writes decimals with '.', so it
/// is refused there with a hint; German "2,5" (and "2,850") still is a decimal.</summary>
public class NumberParseTests
{
    static readonly CultureInfo En = FieldViewModel.NumberCulture(null), De = FieldViewModel.NumberCulture("de");

    [Theory]
    [InlineData("62,000")]
    [InlineData("2,850")]
    [InlineData("-1,500")]
    [InlineData(" 999,000 ")]
    public void English_RefusesAThousandsComma(string text) => Assert.False(FieldViewModel.TryParse(text, En, out _));

    [Theory]
    [InlineData("2,5", 2.5)]
    [InlineData("0,217", 0.217)]        // a leading 0 is never a thousands group
    [InlineData("-0,025", -0.025)]
    [InlineData("2,85", 2.85)]
    [InlineData("1234,567", 1234.567)]  // four digits before the comma: no thousands grouping
    [InlineData("1,5e3", 1500)]
    [InlineData("62000", 62000)]
    [InlineData("2.850", 2.85)]
    public void English_KeepsTheDecimalComma(string text, double want)
    {
        Assert.True(FieldViewModel.TryParse(text, En, out var v));
        Assert.Equal(want, v);
    }

    [Theory]
    [InlineData("2,5", 2.5)]
    [InlineData("2,850", 2.85)]
    [InlineData("62,000", 62)]
    [InlineData("0,217", 0.217)]
    [InlineData("2.850", 2.85)]
    public void German_TakesTheCommaAsTheDecimalSign(string text, double want)
    {
        Assert.True(FieldViewModel.TryParse(text, De, out var v));
        Assert.Equal(want, v);
    }

    [Theory]
    [InlineData("1,000,000")]
    [InlineData("1,5.2")]
    [InlineData("abc")]
    public void Both_RefuseTheRest(string text)
    {
        Assert.False(FieldViewModel.TryParse(text, En, out _));
        Assert.False(FieldViewModel.TryParse(text, De, out _));
    }

    [Fact]
    public void NumberCulture_FollowsTheUiLanguage()
    {
        Assert.Equal(",", FieldViewModel.NumberCulture("de").NumberFormat.NumberDecimalSeparator);
        Assert.Equal(".", FieldViewModel.NumberCulture(null).NumberFormat.NumberDecimalSeparator);
        Assert.Equal(".", FieldViewModel.NumberCulture("en").NumberFormat.NumberDecimalSeparator);
        Assert.Equal(".", FieldViewModel.NumberCulture("no-such-code").NumberFormat.NumberDecimalSeparator);
    }

    [Fact]
    public void Hint_NamesWhatToType()
    {
        Assert.Equal(Strings.Format("Field_ThousandsComma", "62000", "62.000"), FieldViewModel.NotANumberHint("62,000"));
        Assert.Equal(Strings.Get("Field_NotANumber_Hint"), FieldViewModel.NotANumberHint("abc"));
    }

    /// <summary>The English UI (the tests run without a translation): the field refuses it, keeps the stored value
    /// and says what to type.</summary>
    [SampleFact]
    public void Field_RefusesAThousandsComma_InEnglish_AndKeepsTheValue()
    {
        var doc = GrtLoadFile.Open(Samples.First);
        var def = FieldCatalog.Groups.SelectMany(g => g.Fields).Single(f => f.Section == "gun" && f.Name == "xe");
        var f = new FieldViewModel(doc, def, () => UnitSet.Metric);
        double before = doc.GetNumber("gun", "xe");
        f.Text = "1,000";
        Assert.True(f.IsInvalid);
        Assert.Equal(before, doc.GetNumber("gun", "xe"));
        Assert.Equal(Strings.Get("Field_NotANumber") + "\n" + Strings.Format("Field_ThousandsComma", "1000", "1.000"), f.Problem);
        f.Text = "600,5";
        Assert.False(f.IsInvalid);
        Assert.Equal(600.5, doc.GetNumber("gun", "xe"), 9);
    }
}
