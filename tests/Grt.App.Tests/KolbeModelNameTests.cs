// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>"BNP1 is my handle on discord ... can we call it Kolbe's model?" The model, its menu items,
/// toolbar button and messages say Kolbe, in English and in every shipped language. Code names (Bnp1…) stay.</summary>
public sealed class KolbeModelNameTests
{
    static readonly string Dir = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");

    [Fact]
    public void NoEnglishText_SaysBnp1()
    {
        var bnp1 = Strings.English().Where(e => e.Value.Replace("_", "").Contains("BNP1", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Key).ToList();
        Assert.True(bnp1.Count == 0, "still say BNP1: " + string.Join(", ", bnp1));
    }

    [Fact]
    public void TheModel_IsCalledKolbesModel()
    {
        Assert.Equal("Kolbe's model", Strings.Get("Label_Bnp1Model"));
        Assert.Equal("Kolbe's model", Strings.WithoutAccessKey(Strings.Get("Cmd_Bnp1Model")));
        Assert.Equal("Kolbe's model", ResultView.ModelText("BNP1 model"));
        Assert.Equal("Model: Kolbe's", Strings.Get("Model_ButtonKolbe"));   // The toolbar's Model button
    }

    public static TheoryData<string> Files()
    {
        var d = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(Dir, "gmp.*.locale").Order(StringComparer.Ordinal)) d.Add(Path.GetFileName(f));
        return d;
    }

    [Theory, MemberData(nameof(Files))]
    public void NoTranslation_SaysBnp1(string name)
    {
        var bnp1 = LocaleFile.Load(Path.Combine(Dir, name)).Texts()
            .Where(e => e.Value.Replace("_", "").Contains("BNP1", StringComparison.OrdinalIgnoreCase)).Select(e => e.Key).ToList();
        Assert.True(bnp1.Count == 0, $"{name} still says BNP1: " + string.Join(", ", bnp1));
    }
}
