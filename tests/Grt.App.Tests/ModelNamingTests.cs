// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Model panel's two models are named alike: "Gordon's model" beside "Kolbe's model" (it
/// said "Gordon's Reloading Tool"), in every language.</summary>
public sealed class ModelNamingTests
{
    [Fact]
    public void GordonsSegment_IsNamedAsKolbes() =>
        Assert.Equal(Strings.Get("Label_Bnp1Model").Replace("Kolbe", "Gordon"), Strings.Get("Model_Gordons"));

    [Theory, MemberData(nameof(ShippedTranslationsTests.Files), MemberType = typeof(ShippedTranslationsTests))]
    public void GordonsSegment_IsNamedAsKolbes_InEveryLanguage(string file)
    {
        var texts = LocaleFile.Load(Path.Combine(Samples.Root, "src", "Grt.App", "Translations", file)).Texts();
        var expected = texts[GmpTexts.Id("Label_Bnp1Model")]
            .Replace("Kolbe", "Gordon").Replace("Колбе", "Гордона").Replace("Кольбе", "Гордона");
        Assert.Equal(expected, texts[GmpTexts.Id("Model_Gordons")]);
    }
}
