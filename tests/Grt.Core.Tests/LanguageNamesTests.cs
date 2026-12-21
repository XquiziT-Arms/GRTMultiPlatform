// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.Core.Tests;

public class LanguageNamesTests
{
    [Fact]
    public void HasGrtsLanguages_WithTheirOwnNames()
    {
        Assert.Equal("Deutsch", LanguageNames.NameOf("de"));
        Assert.Equal("Čeština", LanguageNames.NameOf("cs"));
        Assert.Equal("Українська", LanguageNames.NameOf("uk"));
        Assert.Equal("Afrikaans", LanguageNames.NameOf("af"));
        Assert.Equal("Español (España)", LanguageNames.NameOf("es"));
        Assert.Equal("es-419: Español (Latinoamérica)", LanguageNames.Label("es-419"));
        Assert.Equal("Português (Portugal)", LanguageNames.NameOf("pt"));
        Assert.Equal("pt-br: Português (Brasil)", LanguageNames.Label("pt-br"));
    }

    [Fact]
    public void AboutSeventyLanguages_SortedByCode_NoDuplicates()
    {
        var codes = LanguageNames.All.Select(l => l.Code).ToList();
        Assert.InRange(codes.Count, 60, 90);
        Assert.Equal(codes.OrderBy(c => c, StringComparer.Ordinal), codes);
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[a-z]{2}(-419|-br)?$", c));
    }

    [Fact]
    public void Label_IsCodeColonName_OrTheCode()
    {
        Assert.Equal("de: Deutsch", LanguageNames.Label("de"));
        Assert.Equal("xx: xx", LanguageNames.Label("xx"));
        Assert.Null(LanguageNames.NameOf("xx"));
    }
}
