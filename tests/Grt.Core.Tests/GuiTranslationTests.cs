// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class GuiTranslationTests
{
    static readonly Dictionary<string, string> En = new()
    {
        ["Lbl_Caliber"] = "Caliber",
        ["Cmd_Expert"] = "Expert mode {0}",
        ["Tip_Moved"] = "Placeholder moved",
        ["Tip_Blank"] = "Blank",
        ["Menu_File"] = "_File",
    };

    static readonly Dictionary<string, string> De = new()
    {
        ["Lbl_Caliber"] = "Kaliber",
        ["Cmd_Expert"] = "Expertenmodus {0}",
        ["Tip_Moved"] = "{0} verschoben",
        ["Tip_Blank"] = "  ",
        ["Menu_File"] = "_Datei",
        ["Not_Ours"] = "Fremd",
    };

    static readonly GuiTranslation Tr = GuiTranslation.Build(En, De);

    [Fact]
    public void TranslatesByKey_AsWritten()
    {
        Assert.Equal("Kaliber", Tr.Translate("Lbl_Caliber", "Caliber"));
        Assert.Equal("Expertenmodus {0}", Tr.Translate("Cmd_Expert", "Expert mode {0}"));
        Assert.Equal("_Datei", Tr.Translate("Menu_File", "_File"));
        Assert.Equal(3, Tr.Count);
    }

    [Theory]
    [InlineData("Tip_Moved", "Placeholder moved")]   // another placeholder
    [InlineData("Tip_Blank", "Blank")]               // blank
    [InlineData("Other_Key", "Gun")]                 // no translation
    [InlineData("Not_Ours", "Fremd")]                // a key without our English is left out
    public void WhatCantStandIn_StaysEnglish(string key, string en) =>
        Assert.Equal(en, Tr.Translate(key, en));

    /// <summary>Our English changed since: the translation is used while it still fits the new English.</summary>
    [Fact]
    public void ATranslationOfAnOlderEnglish_IsUsedOnlyWhenItFits()
    {
        Assert.Equal("Kaliber", Tr.Translate("Lbl_Caliber", "Calibre"));
        Assert.Equal("Expert mode {0} of {1}", Tr.Translate("Cmd_Expert", "Expert mode {0} of {1}"));
    }

    /// <summary>Some of our texts are filled in or split by the code ({0}, ; | and lines): a translation that
    /// has another number of them is not used.</summary>
    [Theory]
    [InlineData("Step {0}", "Schritt")]
    [InlineData("Step", "Schritt {0}")]
    [InlineData("mm;in;g", "mm;Zoll")]
    [InlineData("a|b", "a")]
    [InlineData("one\ntwo", "eins zwei")]
    public void ATranslationWithOtherPlaceholdersOrSeparators_IsNotUsed(string en, string text)
    {
        var tr = GuiTranslation.Build(new Dictionary<string, string> { ["a"] = en }, new Dictionary<string, string> { ["a"] = text });
        Assert.Equal(en, tr.Translate("a", en));
    }

    [Fact]
    public void ATranslationWithTheSamePlaceholders_IsUsed()
    {
        var tr = GuiTranslation.Build(new Dictionary<string, string> { ["a"] = "Step {0} of {1}" },
            new Dictionary<string, string> { ["a"] = "Schritt {0} von {1}" });
        Assert.Equal("Schritt {0} von {1}", tr.Translate("a", "Step {0} of {1}"));
    }

    [Theory]
    [InlineData("Step {0} of {1}", "{1}: Schritt {0}", true)]   // order may change
    [InlineData("Step {0} of {1}", "Schritt {0}", false)]
    [InlineData("Step {0:F1}", "Schritt {0}", false)]          // format kept
    [InlineData("a;b|c", "a;b|c", true)]
    [InlineData("a;b", "a b", false)]
    [InlineData("one\ntwo", "eins zwei", false)]
    [InlineData("[node {0}]", "[Knoten {0}]", true)]
    [InlineData("[node {0}]", "Knoten {0}", false)]
    public void Fits_KeepsPlaceholdersSplitsAndGroups(string en, string text, bool fits) =>
        Assert.Equal(fits, GuiTranslation.Fits(en, text));
}
