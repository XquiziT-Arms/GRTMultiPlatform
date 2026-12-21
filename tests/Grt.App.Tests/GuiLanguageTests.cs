// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>View ▸ Change GUI language..: our texts by GMP id in gmp.&lt;code&gt;.locale and the
/// user's .locale files, a restart to apply.</summary>
public sealed class GuiLanguageTests : IDisposable
{
    const string Restart = "GMP_Alert.kLanguageChanged";
    const string Failed = "GMP_Alert.kChangeLanguageFailed";

    /// <summary>Our English, by key.</summary>
    static readonly Dictionary<string, string> Ours = new()
    {
        ["Lbl_Caliber"] = "Caliber",
        ["Cmd_Expert"] = "Expert mode {0}",
        ["Cmd_RestartNow"] = "Restart now",
        ["Cmd_Later"] = "Later",
        ["Alert_LanguageChanged"] = Strings.English()["Alert_LanguageChanged"],
        ["Alert_ChangeLanguageFailed"] = Strings.English()["Alert_ChangeLanguageFailed"],
    };

    const string RestartDe = "[1][Neustart notwendig][Sprache erfolgreich geändert auf:|{lang}][GRT muss neugestartet werden.][  &OK  ][][]";
    const string FailedDe = "[2][Sprachwechsel fehlgeschlagen][Die Sprache konnte nicht geändert werden.][Dateifehler.][  Abbrechen  ][][]";

    readonly string _dir = Directory.CreateTempSubdirectory("grtlang-").FullName;
    readonly string _user = Directory.CreateTempSubdirectory("grtlang-user-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    readonly FakeDialogs _dialogs = new();

    public GuiLanguageTests() =>
        WriteLocale(_dir, "gmp.de.locale", "de", ("GMP_Lbl.kCaliber", "Kaliber", false), (Restart, RestartDe, false));

    public void Dispose()
    {
        _ws.Dispose();
        _noDb.Dispose();
        Directory.Delete(_dir, recursive: true);
        Directory.Delete(_user, recursive: true);
    }

    static int _minutes;

    /// <summary>A .locale file; each one written is newer than the one before.</summary>
    static void WriteLocale(string folder, string file, string code, params (string Id, string Value, bool Edited)[] entries)
    {
        var path = Path.Combine(folder, file);
        File.WriteAllText(path, "<GordonsReloadingTool><localization isocode=\"" + code + "\">" + string.Concat(entries.Select(e =>
            $"<constant name=\"{e.Id}\" value=\"{System.Security.SecurityElement.Escape(e.Value)}\" edited=\"{(e.Edited ? "true" : "false")}\" />")) + "</localization></GordonsReloadingTool>");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(++_minutes));
    }

    void Break(string file = "gmp.de.locale") => File.WriteAllText(Path.Combine(_dir, file), "not a language file");

    GuiLanguages Langs(string? chosen) => new(_dir, chosen, _user, Ours);

    MainWindowViewModel Vm(string? chosen) =>
        new(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a()) { Languages = new GuiLanguages(_dir, chosen, null, Ours) };

    static string Caliber(GuiTranslation t) => t.Translate("Lbl_Caliber", "Caliber");

    [Fact]
    public void Items_AreTheLanguagesWithAFile_ThenReset()
    {
        var langs = Langs(null);
        Assert.Equal(["de: Deutsch", "en: English", "Reset to default"], langs.Items.Select(i => i.Header));
        Assert.Equal(["en: English"], langs.Items.Where(i => i.IsChecked).Select(i => i.Header));
    }

    [Fact]
    public void Items_TickTheChosenLanguage() =>
        Assert.Equal(["de: Deutsch"], Langs("de").Items.Where(i => i.IsChecked).Select(i => i.Header));

    [Fact]
    public void Start_GivesTheChosenTranslation()
    {
        var langs = Langs("de");
        Assert.Equal("Kaliber", Caliber(langs.Start()!));
        Assert.Equal("de", langs.Running);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("en")]
    [InlineData("fr")]   // no fr file: English
    public void Start_EnglishOrMissing_IsNoTranslation(string? chosen)
    {
        var langs = Langs(chosen);
        Assert.Null(langs.Start());
        Assert.Equal("en", langs.Running);
    }

    [Fact]
    public void Start_BrokenFile_IsNoTranslation()
    {
        Break();
        Assert.Null(Langs("de").Start());
    }

    [AvaloniaFact]
    public async Task Choose_SavesTheLanguage_AndAsksForARestartInIt()
    {
        using var vm = Vm(null);
        await vm.ChooseLanguageCommand.ExecuteAsync(vm.Languages.Items[0]);
        var (title, message, yes, no) = Assert.Single(_dialogs.AlertAsks);
        Assert.Equal("Neustart notwendig", title);
        Assert.Equal("Sprache erfolgreich geändert auf:\nde: Deutsch\n\nGRTMultiPlatform muss neugestartet werden.", message);
        Assert.Equal(("Restart now", "Later"), (yes, no));   // this de file has no buttons of ours
        Assert.Empty(_dialogs.Alerts);
        Assert.Equal("de", vm.LastOpen().GuiLanguage);
        Assert.Equal(["de: Deutsch"], vm.Languages.Items.Where(i => i.IsChecked).Select(i => i.Header));
    }

    [AvaloniaFact]
    public async Task Reset_GoesBackToEnglish()
    {
        using var vm = Vm("de");
        await vm.ChooseLanguageCommand.ExecuteAsync(vm.Languages.Items[^1]);
        Assert.Null(vm.LastOpen().GuiLanguage);
        var ask = Assert.Single(_dialogs.AlertAsks);
        Assert.Equal(("Restart needed", "Restart now", "Later"), (ask.Title, ask.Yes, ask.No));
        Assert.Equal("The language is now:\nen: English\n\nRestart GRTMultiPlatform to use the new language.",
            ask.Message);
        Assert.Equal(["en: English"], vm.Languages.Items.Where(i => i.IsChecked).Select(i => i.Header));
    }

    [AvaloniaFact]
    public async Task Choose_UnreadableFile_SaysSo_AndKeepsTheLanguage()
    {
        using var vm = Vm(null);
        Break();
        await vm.ChooseLanguageCommand.ExecuteAsync(vm.Languages.Items[0]);
        var (title, message, button) = Assert.Single(_dialogs.Alerts);
        Assert.Equal("Change language failed", title);
        Assert.StartsWith("Unfortunately, the display language could not be changed.\n\nFile error.", message);
        Assert.Equal("Cancel", button);
        Assert.Null(vm.LastOpen().GuiLanguage);
    }

    [AvaloniaFact]
    public async Task Choose_AsksWithTheNewLanguagesButtons()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", (Restart, RestartDe, false),
            ("GMP_Cmd.kRestartNow", "Jetzt neu starten", false), ("GMP_Cmd.kLater", "Später", false));
        using var vm = Vm(null);
        await vm.ChooseLanguageCommand.ExecuteAsync(vm.Languages.Items[0]);
        var ask = Assert.Single(_dialogs.AlertAsks);
        Assert.Equal(("Jetzt neu starten", "Später"), (ask.Yes, ask.No));
    }

    MainWindowViewModel InGroup(MainWindows group) =>
        new(_ws, _noDb, TestUserDb.Unused(), _dialogs, a => a(), group: group) { Languages = new GuiLanguages(_dir, null, null, Ours) };

    [AvaloniaFact]
    public async Task Choose_KeepsTheChoiceAtOnce_AndLaterKeepsGmpOpen()
    {
        var group = new MainWindows();
        var closed = 0;
        group.Close = _ => { closed++; return true; };
        using var vm = InGroup(group);
        var saved = 0;
        group.SessionChanged = () => saved++;
        await vm.ChooseLanguageCommand.ExecuteAsync(vm.Languages.Items[0]);   // Later (the fake's default answer)
        Assert.Equal(1, saved);
        Assert.False(group.Restarting);
        Assert.False(group.Quitting);
        Assert.Equal(0, closed);
    }

    [AvaloniaFact]
    public async Task RestartNow_ClosesEveryWindow_ToStartAgain()
    {
        var group = new MainWindows();
        var closed = 0;
        group.Close = _ => { closed++; return true; };
        using var vm = InGroup(group);
        _dialogs.AlertAnswers.Enqueue(true);
        await vm.ChooseLanguageCommand.ExecuteAsync(vm.Languages.Items[0]);
        Assert.True(group.Restarting);
        Assert.True(group.Quitting);
        Assert.Equal(1, closed);
    }

    [AvaloniaFact]
    public async Task RestartNow_ThatAWindowRefuses_IsNoRestart()
    {
        var group = new MainWindows { Close = _ => false };
        using var vm = InGroup(group);
        Assert.False(await group.RestartAsync());
        Assert.False(group.Restarting);
        Assert.False(group.Quitting);
    }

    [Theory]
    [InlineData("xx")]          // not one of the languages
    [InlineData("../en")]       // outside locales/
    [InlineData("d\0e")]        // not a file name
    public void AnUnknownSavedLanguage_IsEnglish(string chosen)
    {
        var langs = Langs(chosen);
        Assert.Null(langs.Chosen);
        Assert.Null(langs.Start());
        Assert.Equal(["en: English"], langs.Items.Where(i => i.IsChecked).Select(i => i.Header));
    }

    /// <summary>A check menu item ticks or unticks itself when clicked; the menu shows the saved choice again
    /// after every click, also when it didn't change (Reset to default, a file that can't be read).</summary>
    [SampleAvaloniaTheory]
    [InlineData(-1, null)]      // Reset to default, already English
    [InlineData(0, "de")]       // the chosen language again
    [InlineData(0, null)]       // a file that can't be read
    public async Task AfterAClick_TheMenuShowsTheSavedChoice(int index, string? chosen)
    {
        using var vm = Vm(chosen);
        if (index == 0 && chosen == null) Break();
        var item = index < 0 ? vm.Languages.Items[^1] : vm.Languages.Items[index];
        var menu = new MenuItem
        {
            Header = "x", DataContext = item, ToggleType = MenuItemToggleType.CheckBox,
            Command = vm.ChooseLanguageCommand, CommandParameter = item,
            [!MenuItem.IsCheckedProperty] = new Avalonia.Data.Binding(nameof(GuiLanguageItem.IsChecked)) { Mode = Avalonia.Data.BindingMode.OneWay },
        };
        var w = new Window { Content = new Menu { Items = { menu } } };
        w.Show();
        var shown = item.IsChecked;
        var at = ((Visual)menu).TranslatePoint(new Point(5, 5), w)!.Value;
        w.MouseDown(at, MouseButton.Left);
        w.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        await Task.Yield();
        Assert.Equal(1, _dialogs.Alerts.Count + _dialogs.AlertAsks.Count);   // the failure, or the restart question
        Assert.Equal(shown, item.IsChecked);
        Assert.Equal(shown, menu.IsChecked);
        w.Close();
    }

    [AvaloniaFact]
    public void NewWindow_SharesTheLanguages()
    {
        using var vm = Vm("de");
        using var sibling = vm.Sibling();
        Assert.Same(vm.Languages, sibling.Languages);
    }

    // the files the app ships (src/Grt.App/Translations, copied next to the exe)

    [Fact]
    public void TheShippedGermanFile_TranslatesOurTexts()
    {
        var de = new GuiLanguages(GuiLanguages.DefaultFolder(), "de").Start()!;
        Assert.Equal("Jetzt neu starten", de.Translate("Cmd_RestartNow", Strings.English()["Cmd_RestartNow"]));
    }

    static readonly string[] MainMenus = ["Menu_File", "Menu_Edit", "Menu_View", "Menu_LoadData", "Menu_Extras", "Menu_Plugins", "Menu_Help"];

    /// <summary>Alt+letter opens each main menu ('_' before the letter): one letter per menu in English, and a letter in
    /// every shipped language.</summary>
    [Fact]
    public void MainMenus_HaveAccessKeys_InEnglish_AndInEveryShippedLanguage()
    {
        static char Letter(string header) => char.ToLowerInvariant(header[header.IndexOf('_') + 1]);
        var en = MainMenus.Select(k => Strings.English()[k]).ToList();
        Assert.All(en, h => Assert.Contains('_', h));
        Assert.Equal(en.Count, en.Select(Letter).Distinct().Count());
        var langs = new GuiLanguages(GuiLanguages.DefaultFolder(), null);
        Assert.Contains("de", langs.Codes);
        foreach (var code in langs.Codes.Where(c => c != "en"))
        {
            var t = langs.TryLoad(code)!;
            Assert.All(MainMenus, k => Assert.True(t.Translate(k, Strings.English()[k]).Contains('_'), $"{code} {k}"));
        }
    }

    /// <summary>Alt+O and Alt+S are Open project and Save project (MainWindow), so no main menu's access
    /// key is O or S in any language, and no two main menus share one.</summary>
    [Fact]
    public void MainMenus_AccessKeys_LeaveAltOAndAltSToTheProject_AndDiffer()
    {
        static char Letter(string header) => char.ToLowerInvariant(header[header.IndexOf('_') + 1]);
        var langs = new GuiLanguages(GuiLanguages.DefaultFolder(), null);
        foreach (var code in langs.Codes)
        {
            var t = code == "en" ? null : langs.TryLoad(code)!;
            var letters = MainMenus.Select(k => Letter(t == null ? Strings.English()[k] : t.Translate(k, Strings.English()[k]))).ToList();
            Assert.False(letters.Contains('o') || letters.Contains('s'), $"{code}: {string.Join(" ", letters)}");
            Assert.True(letters.Distinct().Count() == letters.Count, $"{code}: {string.Join(" ", letters)}");
        }
    }

    // .locale files (GUI language)

    [Fact]
    public void ALocale_LaysItsEditedTextsOverTheShippedOnes()
    {
        WriteLocale(_user, "de.locale", "de", ("GMP_Lbl.kCaliber", "Mein Kaliber", true));
        Assert.Equal("Mein Kaliber", Caliber(Langs("de").Start()!));
    }

    [Fact]
    public void ALocale_UneditedTextsAreNotLaidOver()
    {
        WriteLocale(_user, "de.locale", "de", ("GMP_Lbl.kCaliber", "Caliber", false));
        Assert.Equal("Kaliber", Caliber(Langs("de").Start()!));
        Assert.Equal("Kaliber", Langs(null).LoadLocale("de")!.Find("GMP_Lbl.kCaliber")!.Value);
    }

    [Fact]
    public void Locales_ShippedThenUser_EachOldestFirst()
    {
        WriteLocale(_user, "b.locale", "de", ("GMP_Lbl.kCaliber", "user old", true));
        WriteLocale(_user, "a.locale", "de", ("GMP_Lbl.kCaliber", "user new", true));
        WriteLocale(_dir, "extra.locale", "de", ("GMP_Lbl.kCaliber", "shipped newest", true));
        Assert.Equal("user new", Caliber(Langs("de").Start()!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("en")]
    public void EnglishEdits_ApplyWhenEnglishRuns(string? chosen)
    {
        WriteLocale(_user, "en.locale", "en", ("GMP_Cmd.kExpert", "Pro mode {0}", true));
        var langs = Langs(chosen);
        Assert.Equal("Pro mode {0}", langs.Start()!.Translate("Cmd_Expert", "Expert mode {0}"));
        Assert.Equal("en", langs.Running);
    }

    [Fact]
    public void EnglishUnedited_IsNoTranslation()
    {
        WriteLocale(_user, "en.locale", "en", ("GMP_Lbl.kCaliber", "Calibre", false));
        Assert.Null(Langs(null).Start());
    }

    [Fact]
    public void EnglishEdits_DontChangeOtherLanguages()
    {
        WriteLocale(_user, "en.locale", "en", ("GMP_Lbl.kCaliber", "Calibre", true));
        Assert.Equal("Kaliber", Caliber(Langs("de").Start()!));
    }

    [Fact]
    public void WithoutLanguageFiles_OnlyEnglish()
    {
        File.Delete(Path.Combine(_dir, "gmp.de.locale"));
        Assert.Equal(["en"], Langs("de").Codes);
        Assert.Null(Langs("de").Start());
    }

    [Fact]
    public void Locales_AreKeyedByIsoCode_NotFileName()
    {
        WriteLocale(_user, "1234.de.locale", "de", ("GMP_Lbl.kCaliber", "Mein Kaliber", true));
        Assert.Equal("Mein Kaliber", Caliber(Langs("de").Start()!));
    }

    [Fact]
    public void ALanguageWithOnlyAUserLocale_IsListed_AndCanBeChosen()
    {
        WriteLocale(_user, "es.locale", "es", ("GMP_Lbl.kCaliber", "Calibre", true));
        var langs = Langs("es");
        Assert.Equal(["de: Deutsch", "en: English", "es: Español (España)", "Reset to default"], langs.Items.Select(i => i.Header));
        Assert.Equal("es", langs.Chosen);
        Assert.Equal("Calibre", Caliber(langs.Start()!));
        Assert.Equal("es", langs.Running);
        Assert.Equal(["de", "en", "es"], langs.Codes);
    }

    [Fact]
    public void AShippedLanguage_WithARegionCode()
    {
        WriteLocale(_dir, "gmp.es-419.locale", "es-419", ("GMP_Lbl.kCaliber", "Calibre", false));
        var langs = Langs("es-419");
        Assert.Contains("es-419: Español (Latinoamérica)", langs.Items.Select(i => i.Header));
        Assert.Equal("Calibre", Caliber(langs.Start()!));
        Assert.Equal("es-419", langs.Running);
    }

    [Fact]
    public void BrokenOrOddLocales_AreLeftOut()
    {
        File.WriteAllText(Path.Combine(_user, "bad.locale"), "<GordonsReloadingTool><localization");
        WriteLocale(_user, "odd.locale", "../x", ("GMP_Lbl.kCaliber", "x", true));
        WriteLocale(_user, "none.locale", "", ("GMP_Lbl.kCaliber", "x", true));
        Assert.Equal(["de", "en"], Langs(null).Codes);
        Assert.Null(Langs("../x").Chosen);
    }

    /// <summary>Old files may hold GRT's ids: they are left out, also from the editor.</summary>
    [Fact]
    public void IdsThatArentOurs_AreIgnored()
    {
        WriteLocale(_user, "de.locale", "de", ("App.kTextCaliber", "Kal.", true), ("GMP_Cmd.kExpert", "Experte {0}", true));
        var langs = Langs("de");
        Assert.Equal("Kaliber", Caliber(langs.Start()!));
        var de = langs.LoadLocale("de")!;
        Assert.Null(de.Find("App.kTextCaliber"));
        Assert.Equal("Experte {0}", de.Find("GMP_Cmd.kExpert")!.Value);
    }

    [Fact]
    public void WithoutAUserFolder_OnlyTheShippedFolderIsRead()
    {
        WriteLocale(_dir, "es.locale", "es", ("GMP_Lbl.kCaliber", "Calibre", true));
        var langs = new GuiLanguages(_dir, null, null, Ours);
        Assert.Null(langs.UserFolder);
        Assert.Equal(_dir, langs.Folder);
        Assert.Equal(["de", "en", "es"], langs.Codes);
    }

    [Fact]
    public void Refresh_UpdatesTheSameItems_KeepingTheTick()
    {
        var langs = Langs("de");
        var items = langs.Items;
        WriteLocale(_user, "es.locale", "es", ("GMP_Lbl.kCaliber", "Calibre", true));
        langs.Refresh();
        Assert.Same(items, langs.Items);
        Assert.Equal(["de: Deutsch", "en: English", "es: Español (España)", "Reset to default"], items.Select(i => i.Header));
        Assert.Equal(["de: Deutsch"], items.Where(i => i.IsChecked).Select(i => i.Header));
    }

    [AvaloniaFact]
    public void Refresh_ShowsInTheLanguageMenu()
    {
        using var vm = Vm(null);
        var menu = new MenuItem { Header = "x", ItemsSource = vm.Languages.Items };
        var w = new Window { Content = new Menu { Items = { menu } } };
        w.Show();
        Assert.Equal(3, menu.ItemCount);
        WriteLocale(_dir, "es.locale", "es", ("GMP_Lbl.kCaliber", "Calibre", true));
        vm.Languages.Refresh();
        Assert.Equal(4, menu.ItemCount);
        w.Close();
    }

    [Fact]
    public void LoadLocale_IsTheShippedFileWithTheLocalesOver_PathTheNewestUserFile()
    {
        WriteLocale(_dir, "de.locale", "de", ("GMP_Cmd.kExpert", "Experte {0}", true));
        WriteLocale(_user, "old.locale", "de", ("GMP_Lbl.kCaliber", "alt", true));
        WriteLocale(_user, "de.locale", "de", ("GMP_Lbl.kCaliber", "Mein Kaliber", true));
        var de = Langs(null).LoadLocale("de")!;
        Assert.Equal("de", de.Code);
        Assert.Equal("Mein Kaliber", de.Find("GMP_Lbl.kCaliber")!.Value);
        Assert.Equal("Experte {0}", de.Find("GMP_Cmd.kExpert")!.Value);
        Assert.Equal(Path.Combine(_user, "de.locale"), de.Path);
        Assert.False(de.HasChanges);
    }

    [Fact]
    public void LoadLocale_ShippedOnly_HasNoPath_UnknownIsNull()
    {
        var langs = Langs(null);
        var de = langs.LoadLocale("de")!;
        Assert.Null(de.Path);
        var caliber = de.Find("GMP_Lbl.kCaliber")!;
        Assert.Equal(("Kaliber", false, true), (caliber.Value, caliber.Edited, caliber.FirstTranslation));
        Assert.Null(langs.LoadLocale("fr"));
    }

    [Fact]
    public void LoadLocale_ABrokenShippedFile_NamesThatFile()
    {
        var file = Path.Combine(_dir, "gmp.de.locale");
        File.WriteAllBytes(file, [1, 2, 3]);
        var e = Assert.Throws<LocaleLoadException>(() => Langs(null).LoadLocale("de"));
        Assert.Equal(file, e.Path);
        Assert.IsType<InvalidDataException>(e.InnerException);
    }

    /// <summary>The editor's whole round: load de, set a text, save into the user folder, start again in German. What
    /// the user didn't touch is saved as English, unedited, and stays English.</summary>
    [Fact]
    public void EditSaveRestart_ShowsTheEdit()
    {
        var langs = Langs(null);
        var de = langs.LoadLocale("de")!;
        de.MergeDefaults(langs.LoadLocale("en")!);
        de.Set("GMP_Lbl", "kCaliber", "Kal.");
        var xml = File.ReadAllText(de.Save(Path.Combine(_user, "de.locale")));
        Assert.Contains("""<constant name="GMP_Cmd.kExpert" value="Expert mode {0}" edited="false" />""", xml);

        var tr = Langs("de").Start()!;
        Assert.Equal("Kal.", Caliber(tr));
        Assert.Equal("Expert mode {0}", tr.Translate("Cmd_Expert", "Expert mode {0}"));
    }

    [Fact]
    public void AnUpperCaseIsoCode_IsTheLanguage()
    {
        WriteLocale(_user, "x.locale", "DE", ("GMP_Lbl.kCaliber", "Mein Kaliber", true));
        Assert.Equal("Mein Kaliber", Caliber(Langs("de").Start()!));
    }

    /// <summary>A user folder that is the shipped folder (any spelling of it) is not read twice, and its files are the
    /// shipped ones: no Path, so Save asks where.</summary>
    [Fact]
    public void AUserFolderThatIsTheShippedFolder_IsSkipped()
    {
        WriteLocale(_dir, "de.locale", "de", ("GMP_Cmd.kExpert", "Experte {0}", true));
        var spellings = new List<string> { _dir, _dir + Path.DirectorySeparatorChar, Path.Combine(_dir, ".") };
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()) spellings.Add(_dir.ToUpperInvariant());
        foreach (var user in spellings)
        {
            var de = new GuiLanguages(_dir, null, user, Ours).LoadLocale("de")!;
            Assert.Equal("Experte {0}", de.Find("GMP_Cmd.kExpert")!.Value);
            Assert.Null(de.Path);
        }
    }

    [Fact]
    public void LoadLocale_UserFolderSpelledDifferently_StillGivesThePath()
    {
        WriteLocale(_user, "de.locale", "de", ("GMP_Cmd.kExpert", "Experte {0}", true));
        var de = new GuiLanguages(_dir, null, _user + Path.DirectorySeparatorChar, Ours).LoadLocale("de")!;
        Assert.Equal(Path.Combine(_user, "de.locale"), de.Path);
    }

    [Fact]
    public void DefaultUserFolder_IsLocalesInTheUserFolder() =>
        Assert.Equal(Path.Combine(UserDb.DefaultFolder(), "locales"), GuiLanguages.DefaultUserFolder());

    // our ids (GmpTexts); first translations ship in gmp.<code>.locale

    [Theory]
    [InlineData("Cmd_ExpertMode", "GMP_Cmd.kExpertMode")]
    [InlineData("Tr_Next_Item", "GMP_Tr.kNext_Item")]
    [InlineData("AppTitle", "GMP.kAppTitle")]
    public void OurIds_AreGmpGroups(string key, string id)
    {
        Assert.Equal(id, GmpTexts.Id(key));
        Assert.True(GmpTexts.IsGmp(id));
        Assert.False(GmpTexts.IsGmp("App.kTextCaliber"));
    }

    [Fact]
    public void TheUsersEdit_WinsOverTheFirstTranslation_AnUneditedCopyDoesNot()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", ("GMP_Cmd.kExpert", "Expertenmodus {0}", false));
        WriteLocale(_user, "old.locale", "de", ("GMP_Cmd.kExpert", "Alter Entwurf {0}", false));
        Assert.Equal("Expertenmodus {0}", Langs("de").Start()!.Translate("Cmd_Expert", "Expert mode {0}"));
        WriteLocale(_user, "de.locale", "de", ("GMP_Cmd.kExpert", "Profimodus {0}", true));
        Assert.Equal("Profimodus {0}", Langs("de").Start()!.Translate("Cmd_Expert", "Expert mode {0}"));
    }

    [Fact]
    public void AFirstTranslationOfAnOlderEnglish_StaysEnglish()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", ("GMP_Cmd.kExpert", "Expertenmodus", false));   // no {0}
        Assert.Equal("Expert mode {0}", Langs("de").Start()!.Translate("Cmd_Expert", "Expert mode {0}"));
    }

    [Fact]
    public void TheEditorsEnglish_IsOurEnglish()
    {
        var en = Langs(null).LoadLocale("en")!;
        Assert.Equal(Ours.Count, en.Count);
        Assert.Equal("Expert mode {0}", en.Find("GMP_Cmd.kExpert")!.Value);
        Assert.Equal("Caliber", en.Find("GMP_Lbl.kCaliber")!.Value);
        Assert.Equal(0, en.EditedCount);
    }

    [Fact]
    public void TheEditorsLanguage_HasTheFirstTranslationUnedited_TheUsersEditEdited()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", ("GMP_Cmd.kExpert", "Expertenmodus {0}", false), ("GMP_Cmd.kOther", "Andere", false));
        WriteLocale(_user, "de.locale", "de", ("GMP_Cmd.kOther", "Mein Anderes", true), ("GMP_Cmd.kStale", "Alt", false));
        var de = Langs(null).LoadLocale("de")!;
        Assert.Equal(("Expertenmodus {0}", false), (de.Find("GMP_Cmd.kExpert")!.Value, de.Find("GMP_Cmd.kExpert")!.Edited));
        Assert.Equal(("Mein Anderes", true), (de.Find("GMP_Cmd.kOther")!.Value, de.Find("GMP_Cmd.kOther")!.Edited));
        Assert.Null(de.Find("GMP_Cmd.kStale"));   // the user's unedited copies are not first translations
        Assert.Equal(Path.Combine(_user, "de.locale"), de.Path);
    }

    /// <summary>A "translation" that is just our English (confirmed by mistake) doesn't hide a shipped one.</summary>
    [Fact]
    public void AnEditedCopyOfOurEnglish_DoesNotHideTheFirstTranslation()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", ("GMP_Cmd.kExpert", "Expertenmodus {0}", false));
        WriteLocale(_user, "de.locale", "de", ("GMP_Cmd.kExpert", "Expert mode {0}", true));
        Assert.Equal("Expertenmodus {0}", Langs("de").Start()!.Translate("Cmd_Expert", "Expert mode {0}"));
    }

    /// <summary>First translations come from the shipped gmp.&lt;code&gt;.locale files only: another .locale in the app's
    /// folder (one GMP saved holds every text unedited, some of them English) is not one.</summary>
    [Fact]
    public void FirstTranslations_ComeOnlyFromTheShippedGmpFiles()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", ("GMP_Cmd.kExpert", "Expertenmodus {0}", false));
        WriteLocale(_dir, "de.locale", "de", ("GMP_Cmd.kExpert", "Expert mode {0}", false), ("GMP_Lbl.kCaliber", "Kal.", true));
        var langs = Langs("de");
        Assert.Equal("Expertenmodus {0}", langs.Start()!.Translate("Cmd_Expert", "Expert mode {0}"));
        var de = langs.LoadLocale("de")!;
        Assert.Equal(("Expertenmodus {0}", false), (de.Find("GMP_Cmd.kExpert")!.Value, de.Find("GMP_Cmd.kExpert")!.Edited));
        Assert.Equal("Kal.", de.Find("GMP_Lbl.kCaliber")!.Value);   // its edits still count
    }

    // alerts: our Alert_* texts in the language

    [Fact]
    public void Alert_IsTheFirstTranslation()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", (Failed, FailedDe, false));
        var a = Langs("de").Alert("de", "Alert_ChangeLanguageFailed");
        Assert.Equal(("Sprachwechsel fehlgeschlagen", "Abbrechen"), (a.Title, a.Button));
    }

    [Fact]
    public void Alert_TheUsersEditWins()
    {
        WriteLocale(_user, "de.locale", "de", (Failed, "[2][Mein Titel][Nein.][][  Abbrechen  ][][]", true));
        WriteLocale(_dir, "gmp.de.locale", "de", (Failed, FailedDe, false));
        Assert.Equal("Mein Titel", Langs("de").Alert("de", "Alert_ChangeLanguageFailed").Title);
        var de = Langs(null).LoadLocale("de")!.Find(Failed)!;
        Assert.Equal(("[2][Mein Titel][Nein.][][  Abbrechen  ][][]", true), (de.Value, de.Edited));
    }

    [Theory]
    [InlineData("[2][Fehler][Nein.][][][][]")]        // no buttons
    [InlineData("[2][Fehler][Nein.][  Abbrechen  ]")]  // doesn't fit our English
    public void Alert_ThatCantStandIn_IsOurEnglish(string text)
    {
        WriteLocale(_dir, "gmp.de.locale", "de", (Failed, text, false));
        Assert.Equal("Change language failed", Langs("de").Alert("de", "Alert_ChangeLanguageFailed").Title);
    }

    [Fact]
    public void TheEditor_ShowsAFirstTranslation_AsOneToCheck()
    {
        WriteLocale(_dir, "gmp.de.locale", "de", (Failed, FailedDe, false));
        var failed = Langs(null).LoadLocale("de")!.Find(Failed)!;
        Assert.Equal((FailedDe, false, true), (failed.Value, failed.Edited, failed.FirstTranslation));
    }
}
