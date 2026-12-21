// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.Json;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The first translations of our texts that ship in locales/gmp.&lt;code&gt;.locale.</summary>
public sealed class ShippedTranslationsTests
{
    static readonly string Dir = Path.Combine(Samples.Root, "src", "Grt.App", "Translations");

    public static TheoryData<string> Files()
    {
        var d = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(Dir, "gmp.*.locale").Order(StringComparer.Ordinal)) d.Add(Path.GetFileName(f));
        return d;
    }

    static Dictionary<string, string> OurEnglish() =>
        Strings.English().ToDictionary(e => GmpTexts.Id(e.Key), e => e.Value, StringComparer.Ordinal);

    [Fact]
    public void TwentySixLanguagesShip()
    {
        Assert.Equal(["af", "cs", "da", "de", "el", "es", "es-419", "fi", "fr", "hr", "hu", "it", "ja",
            "ko", "nb", "nl", "pl", "pt", "pt-br", "ro", "ru", "sk", "sl", "sv", "uk", "zh"],
            Directory.GetFiles(Dir, "gmp.*.locale").Select(f => LocaleFile.Load(f).Code).Order(StringComparer.Ordinal));
    }

    /// <summary>Each text is a first translation of one of our texts, by its id, and fits its English.</summary>
    [Theory, MemberData(nameof(Files))]
    public void EachText_IsOneOfOurIds_AndFitsIt(string name)
    {
        var english = OurEnglish();
        var l = LocaleFile.Load(Path.Combine(Dir, name));
        Assert.Equal(name, $"gmp.{l.Code}.locale");
        Assert.Equal(0, l.EditedCount);
        var notOurs = l.Texts().Keys.Where(id => !english.ContainsKey(id)).Order(StringComparer.Ordinal).ToList();
        Assert.True(notOurs.Count == 0, $"{name}: not our ids: " + string.Join(", ", notOurs));
        var unfit = l.Texts().Where(e => !GuiTranslation.Fits(english[e.Key], e.Value)).Select(e => e.Key).Order(StringComparer.Ordinal).ToList();
        Assert.True(unfit.Count == 0, $"{name}: does not fit its English: " + string.Join(", ", unfit));
    }

    [Theory, MemberData(nameof(Files))]
    public void EachFile_IsWrittenTheWayTheEditorWritesIt(string name)
    {
        var path = Path.Combine(Dir, name);
        Assert.Equal(File.ReadAllText(path), LocaleFile.Load(path).ToXml());
    }

    /// <summary>translated-from.json: the English each first translation was made from, by id.</summary>
    static Dictionary<string, string> TranslatedFrom() =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Dir, "translated-from.json")))!;

    [Fact]
    public void TranslatedFrom_HasEveryOneOfOurTexts() =>
        Assert.Equal(OurEnglish().Keys.Order(StringComparer.Ordinal), TranslatedFrom().Keys.Order(StringComparer.Ordinal));

    /// <summary>Fails when one of our English texts changed: translate it again in each gmp.*.locale (or delete it
    /// there), then put the new English into translated-from.json.</summary>
    [Fact]
    public void TheEnglishTheTranslationsWereMadeFrom_IsStillOurs()
    {
        var english = OurEnglish();
        var stale = TranslatedFrom().Where(e => english.GetValueOrDefault(e.Key) != e.Value).Select(e => e.Key).ToList();
        Assert.True(stale.Count == 0, "our English changed, translate again: " + string.Join(", ", stale));
    }

    /// <summary>The menu bar's Alt letters are distinct in every language, so Alt+letter opens one menu, not
    /// the first of two.</summary>
    [Theory, MemberData(nameof(Files))]
    public void MenuMnemonics_AreDistinct(string name)
    {
        string[] menus = ["kFile", "kEdit", "kView", "kLoadData", "kExtras", "kPlugins", "kHelp"];
        var texts = LocaleFile.Load(Path.Combine(Dir, name)).Texts();
        var letters = menus.Select(m =>
        {
            var text = texts["GMP_Menu." + m];
            var at = text.IndexOf('_');
            Assert.True(at >= 0 && at < text.Length - 1, $"{name}: GMP_Menu.{m} \"{text}\" has no Alt letter");
            return char.ToUpperInvariant(text[at + 1]);
        }).ToList();
        Assert.True(letters.Distinct().Count() == menus.Length, $"{name}: the same Alt letter twice: " + string.Join(" ", letters));
    }

    [Theory, MemberData(nameof(Files))]
    public void EachFile_HasEveryTextOfTranslatedFrom(string name)
    {
        var have = LocaleFile.Load(Path.Combine(Dir, name)).Texts();
        var missing = TranslatedFrom().Keys.Where(id => have.GetValueOrDefault(id) is not { Length: > 0 }).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, $"{name}: {missing.Count} without a first translation: " + string.Join(", ", missing.Take(20)));
    }
}
