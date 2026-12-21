// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Help ▸ Translate Application..: pickers, tree, editing, navigation, the
/// Test button, files, the close question and the session.</summary>
public sealed class TranslateViewModelTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grttr-").FullName;
    readonly string _user = Path.Combine(Directory.CreateTempSubdirectory("grttr-user-").FullName, "locales");
    readonly FakeDialogs _dialogs = new();
    readonly TranslatePrefs _prefs = new();

    public TranslateViewModelTests()
    {
        Write("de", ("GMP_App.kAlertTest", "[2][Titel][Nachricht][Mehr][  &OK  ][][]"), ("GMP_App.kTextCaliber", "Kaliber"),
            ("GMP_MainWin.kCancel", "Abbrechen"));
        Write("fr", ("GMP_App.kTextCaliber", "Calibre"));
    }

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        Directory.Delete(Path.GetDirectoryName(_user)!, recursive: true);
    }

    void Write(string code, params (string, string)[] entries) =>
        LocaleFixture.Language(_dir, code, entries);

    /// <summary>Our English (by key), with <paramref name="more"/>.</summary>
    static Dictionary<string, string> Own(params (string Key, string Text)[] more)
    {
        var own = LocaleFixture.Own([("GMP_App.kAlertTest", "[2][Title][Message][Info][&OK][][]"), ("GMP_App.kTextCaliber", "Caliber"),
            ("GMP_App.kTextGun", "Gun"), ("GMP_MainWin.kCancel", "Cancel"), ("GMP_MainWin.kTitle", "Main")]);
        foreach (var (k, t) in more) own[k] = t;
        return own;
    }

    GuiLanguages Langs(string? chosen = null) => new(_dir, chosen, _user, Own());

    TranslateViewModel Vm(GuiLanguages? langs = null) => new(_dialogs, langs ?? Langs(), _prefs);

    static TranslateViewModel WithDe(TranslateViewModel vm)
    {
        vm.ChooseDestinationCommand.Execute("de");
        return vm;
    }

    static string Id(TranslateViewModel vm) => vm.Selected!.Id;

    [Fact]
    public void Opens_EnglishSource_NoDestination_NothingEditable()
    {
        var vm = Vm();
        Assert.Equal("en", vm.Source.Code);
        Assert.Null(vm.Destination);
        Assert.Equal(Strings.Get("Tr_PleaseSelect"), vm.DestinationLabel);
        Assert.Equal("en: English", vm.SourceLabel);
        Assert.Equal("-", vm.FileText);
        Assert.Equal(["de: Deutsch", "en: English", "fr: Français"], vm.SourceItems.Select(i => i.Header));
        Assert.Equal(["en"], vm.SourceItems.Where(i => !i.IsEnabled).Select(i => i.Code));
        Assert.Equal(["de: Deutsch", "en: English", "fr: Français"], vm.DestinationItems.Select(i => i.Header));
        Assert.All(vm.DestinationItems, i => Assert.True(i.IsEnabled));
        Assert.Equal(["GMP_App", "GMP_MainWin"], vm.Groups.Select(g => g.Header));
        Assert.All(vm.Groups, g => Assert.False(g.Pencil));
        Assert.True(vm.Select("GMP_App", "kTextCaliber"));
        Assert.False(vm.CanEdit);
        Assert.Equal(0, vm.Progress);
    }

    [Fact]
    public void ChoosingLanguages_DisablesTheCurrentOne_AndKeepsTheChoice()
    {
        var vm = WithDe(Vm());
        Assert.Equal("de", vm.Destination!.Code);
        Assert.Equal("de: Deutsch", vm.DestinationLabel);
        Assert.Equal(["de"], vm.DestinationItems.Where(i => !i.IsEnabled).Select(i => i.Code));
        vm.ChooseSourceCommand.Execute("fr");
        Assert.Equal("fr", vm.Source.Code);
        Assert.Equal(["fr"], vm.SourceItems.Where(i => !i.IsEnabled).Select(i => i.Code));
        Assert.Equal(("fr", "de"), (_prefs.Source, _prefs.Destination));
        vm.ChooseDestinationCommand.Execute("xx");   // not loaded
        Assert.Equal("de", vm.Destination.Code);
    }

    [Fact]
    public async Task EnglishToEnglish_EditsAndSavesTheUsersEnglish()
    {
        var vm = Vm();
        vm.ChooseDestinationCommand.Execute("en");
        Assert.Equal(("en", "en"), (vm.Source.Code, vm.Destination!.Code));
        Assert.True(vm.Select("GMP_App", "kTextCaliber"));
        Assert.True(vm.CanEdit);
        Assert.Equal("Caliber", vm.Translation);
        vm.Translation = "Calibre";
        Assert.Equal("Calibre", vm.SourceText);   // one English: both panes show it, as in GRT
        var path = Path.Combine(_user, "en.locale");
        _dialogs.LocaleSaves.Enqueue(path);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("en.locale", _user, false), _dialogs.LocaleSaveAsked.Single());
        Assert.Equal("Calibre", Langs().Start()!.Translate("App_TextCaliber", "Caliber"));
        Assert.Equal("Kaliber", Langs("de").Start()!.Translate("App_TextCaliber", "Caliber"));
        Assert.False(File.Exists(Path.Combine(_dir, "en.locale")));
    }

    [Fact]
    public void EnglishDestination_IsKeptForNextTime()
    {
        Vm().ChooseDestinationCommand.Execute("en");
        Assert.Equal("en", Vm().Destination!.Code);
    }

    [Fact]
    public void AddLanguage_NeverOffersEnglish() =>
        Assert.DoesNotContain(Vm().AddItems, i => i.Code == "en");

    [Fact]
    public void Tree_CountsTheUneditedEntries_AndMarksThem()
    {
        var vm = WithDe(Vm());
        Assert.Equal(["GMP_App (1)", "GMP_MainWin (1)"], vm.Groups.Select(g => g.Header));
        Assert.All(vm.Groups, g => Assert.True(g.Pencil));
        Assert.Equal(["kAlertTest", "kTextCaliber", "✎ kTextGun"], vm.Groups[0].Entries.Select(e => e.Text));
        Assert.Equal(["kCancel", "✎ kTitle"], vm.Groups[1].Entries.Select(e => e.Text));
        Assert.Equal(3.0 / 5, vm.Progress, 6);
    }

    [Fact]
    public void AddNewLanguage_IsACopyOfEnglish_AndTheDestination()
    {
        var vm = Vm();
        Assert.DoesNotContain(vm.AddItems, i => i.Code is "de" or "en" or "fr");
        vm.AddLanguageCommand.Execute("es");
        Assert.Equal("es", vm.Destination!.Code);
        Assert.Equal(["GMP_App (3)", "GMP_MainWin (2)"], vm.Groups.Select(g => g.Header));
        Assert.Equal(0, vm.Progress);
        Assert.Contains(vm.DestinationItems, i => i.Code == "es");
        Assert.DoesNotContain(vm.AddItems, i => i.Code == "es");
        Assert.True(vm.Select("GMP_App", "kTextGun"));
        Assert.Equal("Gun", vm.Translation);
    }

    [Fact]
    public void Selecting_FillsTheBoxes_WithoutAnEdit()
    {
        var vm = WithDe(Vm());
        Assert.True(vm.Select("GMP_App", "kTextCaliber"));
        Assert.Equal("GMP_App.kTextCaliber", vm.KeyName);
        Assert.Equal("Caliber", vm.SourceText);
        Assert.Equal("Kaliber", vm.Translation);
        Assert.True(vm.CanEdit);
        Assert.False(vm.Destination!.HasChanges);
        Assert.False(vm.Selected!.Changed);
        Assert.Equal(("GMP_App", "kTextCaliber"), (vm.Destination.LastEditGroup, vm.Destination.LastEditName));
        Assert.Equal("GMP_App.kTextCaliber", _prefs.Item);
        Assert.True(vm.Groups[0].IsExpanded);
        Assert.False(vm.Select("GMP_App", "kNoSuch"));
    }

    [Fact]
    public void Typing_SetsTheValue_AndTheFlags()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        var row = vm.Selected!;
        vm.Translation = "Waffe";
        var e = vm.Destination!.Find("GMP_App.kTextGun")!;
        Assert.Equal(("Waffe", true, true), (e.Value, e.Edited, e.Changed));
        Assert.True(vm.Destination.HasChanges);
        Assert.Equal(("kTextGun", false, true), (row.Text, row.Unedited, row.Changed));
        Assert.Equal("GMP_App (0)", vm.Groups[0].Header);
        Assert.False(vm.Groups[0].Pencil);
        Assert.Equal(4.0 / 5, vm.Progress, 6);
    }

    [Fact]
    public void PreviousAndNext_GoOverEntries_AcrossFolders()
    {
        var vm = WithDe(Vm());
        vm.NextCommand.Execute(null);   // nothing selected: the first entry
        Assert.Equal("GMP_App.kAlertTest", Id(vm));
        vm.PreviousCommand.Execute(null);
        Assert.Equal("GMP_App.kAlertTest", Id(vm));
        vm.Select("GMP_App", "kTextGun");
        vm.NextCommand.Execute(null);
        Assert.Equal("GMP_MainWin.kCancel", Id(vm));
        Assert.True(vm.Groups[1].IsExpanded);
        Assert.Same(vm.Selected, vm.SelectedRow);
        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null);   // the last entry stays
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
        vm.PreviousCommand.Execute(null);
        vm.PreviousCommand.Execute(null);
        Assert.Equal("GMP_App.kTextGun", Id(vm));
    }

    [Fact]
    public void NextUnprocessed_FindsTheNextUnedited_AndStopsAtTheEnd()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kAlertTest");
        vm.NextUnprocessedCommand.Execute(null);
        Assert.Equal("GMP_App.kTextGun", Id(vm));
        vm.NextUnprocessedCommand.Execute(null);
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
        vm.NextUnprocessedCommand.Execute(null);   // none after it: no wrap
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
        vm.Select("GMP_MainWin", "kCancel");
        vm.NextUnprocessedCommand.Execute(null);
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
    }

    [Fact]
    public async Task TestButton_OnlyForAlerts_ShowsTheTranslatedAlert()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextCaliber");
        Assert.False(vm.IsAlert);
        vm.Select("GMP_App", "kAlertTest");
        Assert.True(vm.IsAlert);
        await vm.TestCommand.ExecuteAsync(null);
        Assert.Equal(("Titel", "Nachricht\n\nMehr", "OK"), _dialogs.Alerts.Last());
        vm.Translation = "no brackets";
        await vm.TestCommand.ExecuteAsync(null);
        Assert.Equal((Strings.Get("AppTitle"), "no brackets", Strings.Get("Ok")), _dialogs.Alerts.Last());
    }

    [Fact]
    public async Task Save_AsksWhereTheFirstTime_InTheUserFolder()
    {
        var langs = Langs();
        var vm = WithDe(Vm(langs));
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        var path = Path.Combine(_user, "de.locale");
        _dialogs.LocaleSaves.Enqueue(path);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("de.locale", _user, false), _dialogs.LocaleSaveAsked.Single());
        Assert.True(Directory.Exists(_user));
        Assert.Equal("Waffe", LocaleFile.Load(path).Find("GMP_App.kTextGun")!.Value);
        Assert.False(vm.Destination!.HasChanges);
        Assert.False(vm.Selected!.Changed);
        Assert.Equal(path, vm.FileText);
        Assert.Equal(path, langs.LoadLocale("de")!.Path);   // the language menu sees the new file

        vm.Translation = "Gewehr";
        await vm.SaveCommand.ExecuteAsync(null);   // it has a file now
        Assert.Single(_dialogs.LocaleSaveAsked);
        Assert.Equal("Gewehr", LocaleFile.Load(path).Find("GMP_App.kTextGun")!.Value);

        var mine = Path.GetDirectoryName(_user)!;
        var other = Path.Combine(mine, "mine.locale");
        _dialogs.LocaleSaves.Enqueue(other);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(_user, _dialogs.LocaleSaveAsked[1].Folder);   // the last file's folder
        Assert.Equal(other, vm.Destination.Path);
        _dialogs.LocaleSaves.Enqueue(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(mine, _dialogs.LocaleSaveAsked[2].Folder);
    }

    [Fact]
    public async Task Save_OfAFileInTheShippedFolder_AsksWhere()
    {
        var vm = Vm();
        _dialogs.LocaleOpens.Enqueue(Path.Combine(_dir, "de.locale"));
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal(Path.Combine(_dir, "de.locale"), vm.Destination!.Path);
        _dialogs.LocaleSaves.Enqueue(null);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("de.locale", _user, false), _dialogs.LocaleSaveAsked.Single());
    }

    [Fact]
    public async Task Open_LeavesOutIdsThatArentOurs()
    {
        var file = Path.Combine(_dir, "old fr.locale");
        LocaleFixture.Language(_dir, "fr", [("App.kTextGun", "Arme"), ("GMP_App.kTextGun", "Fusil")], "old fr.locale");
        var vm = Vm();
        _dialogs.LocaleOpens.Enqueue(file);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Null(vm.Destination!.Find("App.kTextGun"));
        Assert.Equal("Fusil", vm.Destination.Find("GMP_App.kTextGun")!.Value);
        Assert.Equal(["GMP_App", "GMP_MainWin"], vm.Groups.Select(g => g.Name));
    }

    [Fact]
    public async Task Open_ALocale_ReplacesItsLanguage_AndIsTheDestination()
    {
        var file = Path.Combine(_dir, "my fr.locale");
        var fr = LocaleFile.FromTexts("fr", new Dictionary<string, string>());
        fr.Set("GMP_App", "kTextGun", "Arme");
        fr.Save(file);
        var vm = WithDe(Vm());
        _dialogs.LocaleOpens.Enqueue(file);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal(_user, _dialogs.LocaleOpenFolders.Single());
        Assert.Equal("fr", vm.Destination!.Code);
        Assert.Equal(file, vm.FileText);
        Assert.Equal("Arme", vm.Destination.Find("GMP_App.kTextGun")!.Value);
        Assert.Equal("Main", vm.Destination.Find("GMP_MainWin.kTitle")!.Value);   // English for what it lacks
        Assert.Equal(["GMP_App (2)", "GMP_MainWin (2)"], vm.Groups.Select(g => g.Header));

        var en = Path.Combine(_dir, "en2.locale");
        var e = LocaleFile.FromTexts("en", new Dictionary<string, string> { ["GMP_App.kTextCaliber"] = "Calibre (UK)" });
        e.Save(en);
        _dialogs.LocaleOpens.Enqueue(en);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal("en", vm.Source.Code);
        Assert.Equal("fr", vm.Destination.Code);
        vm.Select("GMP_App", "kTextCaliber");
        Assert.Equal("Calibre (UK)", vm.SourceText);
        Assert.Equal(_dir, _dialogs.LocaleOpenFolders[1]);   // the last file's folder
    }

    [Fact]
    public async Task Open_ABadFile_ShowsTheXmlError()
    {
        var bad = Path.Combine(_dir, "broken.locale");   // not a language code, so not read as a base
        File.WriteAllText(bad, "<GordonsReloadingTool><localization");
        var vm = WithDe(Vm());
        _dialogs.LocaleOpens.Enqueue(bad);
        await vm.OpenCommand.ExecuteAsync(null);
        var (title, message, button) = _dialogs.Alerts.Single();
        Assert.Equal("XML Error", title);
        Assert.Contains(bad, message);
        Assert.DoesNotContain("{err}", message);
        Assert.Equal("Cancel", button);
        Assert.Equal("de", vm.Destination!.Code);
    }

    [Fact]
    public async Task Open_OverAChangedLanguage_AsksFirst()
    {
        var file = Path.Combine(_dir, "de2.locale");
        LocaleFile.FromTexts("de", new Dictionary<string, string>()).Save(file);
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        _dialogs.LocaleOpens.Enqueue(file);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Cancel);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal("Waffe", vm.Destination!.Find("GMP_App.kTextGun")!.Value);
        Assert.Single(_dialogs.LocaleChangedAsked);
    }

    [Fact]
    public async Task Export_WritesTheSourceLanguage()
    {
        var vm = WithDe(Vm());
        vm.ChooseSourceCommand.Execute("fr");
        var path = Path.Combine(_dir, "export.locale");
        _dialogs.LocaleSaves.Enqueue(path);
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal(("fr.locale", _user, true), _dialogs.LocaleSaveAsked.Single());
        var read = LocaleFile.Load(path);
        Assert.Equal("fr", read.Code);
        Assert.Equal("Calibre", read.Find("GMP_App.kTextCaliber")!.Value);
        Assert.Null(vm.Source.Path);
    }

    [Fact]
    public async Task Close_AsksForEveryChangedLanguage_DestinationFirst()
    {
        var vm = WithDe(Vm());
        vm.ChooseDestinationCommand.Execute("fr");
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Arme";
        vm.ChooseDestinationCommand.Execute("de");
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        Assert.True(vm.HasChanges);

        _dialogs.LocaleChanged.Enqueue(SaveChoice.Cancel);   // Back
        Assert.False(await vm.CanCloseAsync());
        Assert.Equal(["de.locale"], _dialogs.LocaleChangedAsked);

        _dialogs.LocaleChanged.Enqueue(SaveChoice.Discard);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Cancel);
        Assert.False(await vm.CanCloseAsync());
        Assert.Equal(["de.locale", "de.locale", "fr.locale"], _dialogs.LocaleChangedAsked);

        var de = Path.Combine(_user, "de.locale");
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Save);
        _dialogs.LocaleSaves.Enqueue(de);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Discard);
        Assert.True(await vm.CanCloseAsync());
        Assert.Equal("Waffe", LocaleFile.Load(de).Find("GMP_App.kTextGun")!.Value);

        _dialogs.LocaleChanged.Enqueue(SaveChoice.Save);   // fr, still changed
        _dialogs.LocaleSaves.Enqueue(null);   // the save dialog cancelled: stay
        Assert.False(await vm.CanCloseAsync());
    }

    [Fact]
    public async Task Close_WithoutChanges_AsksNothing()
    {
        var vm = WithDe(Vm());
        Assert.False(vm.HasChanges);
        Assert.True(await vm.CanCloseAsync());
        Assert.Empty(_dialogs.LocaleChangedAsked);
    }

    [Fact]
    public void Session_RestoresTheLanguagesAndTheItem()
    {
        _prefs.Source = "fr";
        _prefs.Destination = "de";
        _prefs.Item = "GMP_MainWin.kTitle";
        var vm = Vm();
        Assert.Equal(("fr", "de"), (vm.Source.Code, vm.Destination!.Code));
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
        Assert.True(vm.Groups[1].IsExpanded);

        _prefs.Source = "xx";
        _prefs.Destination = "xx";
        _prefs.Item = "Nope.kNo";
        vm = Vm();
        Assert.Equal("en", vm.Source.Code);
        Assert.Null(vm.Destination);
        Assert.Null(vm.Selected);
    }

    [Fact]
    public void BulkChange_RefreshesTheTreeAndProgress()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        vm.Destination!.Set("GMP_App", "kTextGun", "Waffe");
        vm.Destination.Set("GMP_MainWin", "kTitle", "Haupt");
        vm.EntriesChanged();
        Assert.Equal(["GMP_App (0)", "GMP_MainWin (0)"], vm.Groups.Select(g => g.Header));
        Assert.Equal(1, vm.Progress);
        Assert.Equal("Waffe", vm.Translation);
        Assert.True(vm.Groups[1].Entries[1].Changed);
        Assert.True(vm.HasChanges);
    }

    // ---- more cases ----

    [Fact]
    public async Task ALanguageThatCantBeRead_IsLeftOut_WithTheProblem()
    {
        if (OperatingSystem.IsWindows()) return;
        var mo = LocaleFixture.Language(_dir, "de", [("GMP_App.kTextGun", "Waffe")], "gmp.de.locale", edited: false);
        File.SetUnixFileMode(mo, UnixFileMode.None);
        try
        {
            var vm = Vm();
            Assert.Equal(["en", "fr"], vm.DestinationItems.Select(i => i.Code));
            await vm.ShowLoadErrorsAsync();   // the window asks once it is open
            var (title, message, _) = _dialogs.Alerts.Single();
            Assert.Equal("XML Error", title);
            Assert.Contains(mo, message);
        }
        finally { File.SetUnixFileMode(mo, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    [Fact]
    public async Task Export_AnyName_WritesALocale()
    {
        var vm = Vm();
        _dialogs.LocaleSaves.Enqueue(Path.Combine(_dir, "export"));
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal("en", LocaleFile.Load(Path.Combine(_dir, "export.locale")).Code);
    }

    [Fact]
    public async Task SaveAs_OverALanguageFileTheProgramShips_IsRefused_NothingIsWritten()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        var de = LocaleFixture.Language(_dir, "de", [("GMP_App.kTextGun", "Flinte")], "gmp.de.locale", edited: false);
        var before = File.ReadAllBytes(de);
        _dialogs.LocaleSaves.Enqueue(de);
        await vm.SaveAsCommand.ExecuteAsync(null);
        _dialogs.LocaleSaves.Enqueue(Path.Combine(_dir, "GMP.de"));   // gmp.de.locale on a disk that ignores case
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(before, File.ReadAllBytes(de));
        Assert.DoesNotContain("GMP.de.locale", Directory.GetFiles(_dir).Select(Path.GetFileName));
        Assert.Equal(2, _dialogs.Errors.Count);
        Assert.Contains(de, _dialogs.Errors[0]);
        Assert.True(vm.HasChanges);
        Assert.Null(vm.Destination!.Path);
    }

    [Fact]
    public async Task Export_OverTheProgramsEnglish_IsRefused()
    {
        var vm = Vm();
        var en = Path.Combine(_dir, "gmp.en.locale");
        _dialogs.LocaleSaves.Enqueue(Path.Combine(_dir, "gmp.en"));
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.False(File.Exists(en));
        Assert.Contains(en, _dialogs.Errors.Single());
    }

    [Fact]
    public async Task Export_And_SaveAs_KeepTheTypedName_TheCloseQuestionNamesIt()
    {
        var vm = WithDe(Vm());
        _dialogs.LocaleSaves.Enqueue(Path.Combine(_dir, "English v1.2"));
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal("en", LocaleFile.Load(Path.Combine(_dir, "English v1.2.locale")).Code);

        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        _dialogs.LocaleSaves.Enqueue(Path.Combine(_dir, "Deutsch v1.2"));
        await vm.SaveAsCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(_dir, "Deutsch v1.2.locale")));
        vm.Translation = "Gewehr";
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Discard);
        Assert.True(await vm.CanCloseAsync());
        Assert.Equal(["Deutsch v1.2.locale"], _dialogs.LocaleChangedAsked);
    }

    [Fact]
    public async Task TestButton_WithoutADestination_IsOffAndDoesNothing()
    {
        var vm = Vm();
        vm.Select("GMP_App", "kAlertTest");
        Assert.False(vm.TestCommand.CanExecute(null));
        await vm.TestCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Alerts);
        WithDe(vm);
        Assert.True(vm.TestCommand.CanExecute(null));
    }

    [Fact]
    public async Task ALanguageWithAUserLocale_KeepsItsEdits_OpeningAnotherFileReadsOnlyIt()
    {
        Directory.CreateDirectory(_user);
        var mine = Path.Combine(_user, "de.locale");
        var saved = LocaleFile.FromTexts("de", new Dictionary<string, string>());
        saved.Set("GMP_App", "kTextGun", "Knarre");
        saved.Save(mine);
        var vm = WithDe(Vm());
        Assert.Equal(mine, vm.FileText);
        Assert.Equal("Knarre", vm.Destination!.Find("GMP_App.kTextGun")!.Value);
        vm.Select("GMP_App", "kTextCaliber");
        vm.Translation = "Kal.";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.LocaleSaveAsked);
        var read = LocaleFile.Load(mine);
        Assert.Equal(("Knarre", "Kal."), (read.Find("GMP_App.kTextGun")!.Value, read.Find("GMP_App.kTextCaliber")!.Value));

        _dialogs.LocaleOpens.Enqueue(Path.Combine(_dir, "de.locale"));
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal("Gun", vm.Destination!.Find("GMP_App.kTextGun")!.Value);   // the file has none: English
        Assert.False(vm.Destination.Find("GMP_App.kTextGun")!.Edited);
    }

    [Fact]
    public async Task Open_OverAChangedLanguage_SaveWritesItFirst_DiscardDropsIt()
    {
        var file = Path.Combine(_dir, "de2.locale");
        var other = LocaleFile.FromTexts("de", new Dictionary<string, string>());
        other.Set("GMP_App", "kTextGun", "Flinte");
        other.Save(file);
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        var first = Path.Combine(_user, "de.locale");
        _dialogs.LocaleOpens.Enqueue(file);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Save);
        _dialogs.LocaleSaves.Enqueue(first);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal("Waffe", LocaleFile.Load(first).Find("GMP_App.kTextGun")!.Value);
        Assert.Equal(("Flinte", file), (vm.Destination!.Find("GMP_App.kTextGun")!.Value, vm.FileText));

        vm.Translation = "Gewehr";
        _dialogs.LocaleOpens.Enqueue(first);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Discard);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal("Flinte", LocaleFile.Load(file).Find("GMP_App.kTextGun")!.Value);   // not written
        Assert.Equal("Waffe", vm.Destination!.Find("GMP_App.kTextGun")!.Value);
        Assert.False(vm.HasChanges);
    }

    /// <summary>Open of the file being edited, answering Save: the saved edits are shown, not the file as it was before.</summary>
    [Fact]
    public async Task Open_ItsOwnFile_AnsweringSave_ShowsTheSavedEdits()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        var file = Path.Combine(_user, "de.locale");
        _dialogs.LocaleSaves.Enqueue(file);
        await vm.SaveCommand.ExecuteAsync(null);
        vm.Translation = "Gewehr";
        _dialogs.LocaleOpens.Enqueue(file);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Save);
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Equal("Gewehr", LocaleFile.Load(file).Find("GMP_App.kTextGun")!.Value);
        Assert.Equal("Gewehr", vm.Destination!.Find("GMP_App.kTextGun")!.Value);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public async Task Save_ThatFails_ShowsIt_KeepsTheChanges_AndTheWindow()
    {
        var vm = WithDe(Vm());
        vm.Select("GMP_App", "kTextGun");
        vm.Translation = "Waffe";
        var bad = Path.Combine(_dir, "missing", "de.locale");
        _dialogs.LocaleSaves.Enqueue(bad);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Contains(bad, _dialogs.Errors.Single());
        Assert.True(vm.HasChanges);
        Assert.Null(vm.Destination!.Path);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Save);
        _dialogs.LocaleSaves.Enqueue(bad);
        Assert.False(await vm.CanCloseAsync());
    }

    [Fact]
    public void DestinationMenu_EndsWithAddNewLanguage_AndFileNewIsTheSameList()
    {
        var vm = Vm();
        var menu = vm.DestinationMenu;
        Assert.Equal(["de", "en", "fr", null], menu.Select(i => i.Code));
        var add = menu[^1];
        Assert.Equal(Strings.Get("Tr_AddLanguage"), add.Header);
        Assert.Null(add.Command);
        Assert.Equal(vm.AddItems.Select(i => i.Code), add.Items!.Select(i => i.Code));
        Assert.DoesNotContain("de", add.Items!.Select(i => i.Code));
        var it = add.Items!.Single(i => i.Code == "it");
        it.Command!.Execute(it.Code);
        Assert.Equal("it", vm.Destination!.Code);
        Assert.Equal(0, vm.Progress);
        Assert.Contains("it", vm.DestinationItems.Select(i => i.Code));
        Assert.DoesNotContain("it", vm.AddItems.Select(i => i.Code));
    }

    [Fact]
    public void TranslationCorrect_TakesTheFirstTranslation_AndGoesToTheNextUnprocessed()
    {
        File.WriteAllText(Path.Combine(_dir, "gmp.de.locale"), """
            <GordonsReloadingTool><localization isocode="de">
            <constant name="GMP_Cmd.kExpert" value="Expertenmodus" edited="false" />
            </localization></GordonsReloadingTool>
            """);
        var vm = WithDe(Vm(new GuiLanguages(_dir, null, _user, Own(("Cmd_Expert", "Expert mode")))));
        Assert.False(vm.ConfirmCommand.CanExecute(null));   // nothing selected
        Assert.True(vm.Select("GMP_Cmd", "kExpert"));
        Assert.Equal(("Expert mode", "Expertenmodus"), (vm.SourceText, vm.Translation));
        Assert.True(vm.IsFirstTranslation);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        vm.ConfirmCommand.Execute(null);
        var e = vm.Destination!.Find("GMP_Cmd.kExpert")!;
        Assert.Equal(("Expertenmodus", true, true), (e.Value, e.Edited, e.Changed));
        Assert.True(vm.Destination.HasChanges);
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));   // the next unedited one
        vm.Select("GMP_Cmd", "kExpert");
        Assert.False(vm.IsFirstTranslation);                 // checked: no hint
        vm.ConfirmCommand.Execute(null);                     // confirmed this session: just goes on
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
        vm.Destination.Save(Path.Combine(_dir, "mine.de.locale"));
        vm.EntriesChanged();
        vm.Select("GMP_Cmd", "kExpert");
        Assert.False(vm.ConfirmCommand.CanExecute(null));   // saved: done
    }

    /// <summary>Only a shipped first translation can be confirmed, also one that keeps the English (Mach): not an
    /// entry that just shows the English in its place, nor a new language's copy of the English.</summary>
    [Fact]
    public void TranslationCorrect_IsOnlyForAShippedFirstTranslation()
    {
        File.WriteAllText(Path.Combine(_dir, "gmp.de.locale"), """
            <GordonsReloadingTool><localization isocode="de">
            <constant name="GMP_Cmd.kExpert" value="Expertenmodus" edited="false" />
            <constant name="GMP_Cmd.kMach" value="Mach" edited="false" />
            </localization></GordonsReloadingTool>
            """);
        var vm = WithDe(Vm(new GuiLanguages(_dir, null, _user,
            Own(("Cmd_Expert", "Expert mode"), ("Cmd_Other", "Other"), ("Cmd_Mach", "Mach")))));
        Assert.True(vm.Select("GMP_Cmd", "kOther"));
        Assert.Equal(("Other", "Other", true), (vm.SourceText, vm.Translation, vm.Selected!.Unedited));
        Assert.False(vm.ConfirmCommand.CanExecute(null));   // no first translation: the English shown
        Assert.True(vm.Select("GMP_App", "kTextGun"));          // de.locale has none: English shown
        Assert.Equal("Gun", vm.Translation);
        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.True(vm.Select("GMP_Cmd", "kMach"));
        Assert.True(vm.ConfirmCommand.CanExecute(null));    // the same as the English, and right
        var it = vm.AddItems.Single(i => i.Code == "it");
        it.Command!.Execute(it.Code);
        Assert.True(vm.Select("GMP_Cmd", "kExpert"));
        Assert.Equal(("it", "Expert mode"), (vm.Destination!.Code, vm.Translation));
        Assert.False(vm.ConfirmCommand.CanExecute(null));   // a new language: English copied
    }

    /// <summary>After a correction typed into a first translation, Translation correct goes on to the next
    /// unprocessed item, keeping the correction.</summary>
    [Fact]
    public void TranslationCorrect_AfterACorrection_GoesToTheNextUnprocessed()
    {
        File.WriteAllText(Path.Combine(_dir, "gmp.de.locale"), """
            <GordonsReloadingTool><localization isocode="de">
            <constant name="GMP_Cmd.kExpert" value="Expertenmodus" edited="false" />
            </localization></GordonsReloadingTool>
            """);
        var vm = WithDe(Vm(new GuiLanguages(_dir, null, _user, Own(("Cmd_Expert", "Expert mode")))));
        Assert.True(vm.Select("GMP_Cmd", "kExpert"));
        vm.Translation = "Expertenansicht";
        Assert.True(vm.ConfirmCommand.CanExecute(null));
        vm.ConfirmCommand.Execute(null);
        Assert.Equal("GMP_MainWin.kTitle", Id(vm));
        var e = vm.Destination!.Find("GMP_Cmd.kExpert")!;
        Assert.Equal(("Expertenansicht", true), (e.Value, e.Edited));
    }

    /// <summary>A shipped file that can't be read is not reported from the constructor (no owner window yet) but
    /// when the window asks, once.</summary>
    [Fact]
    public async Task BrokenShippedFile_ReportedWhenTheWindowIsOpen()
    {
        File.WriteAllText(Path.Combine(_dir, "gmp.fr.locale"), "<GordonsReloadingTool><localization");
        var vm = Vm();
        Assert.Empty(_dialogs.Alerts);
        await vm.ShowLoadErrorsAsync();
        var (title, message, _) = Assert.Single(_dialogs.Alerts);
        Assert.Equal("XML Error", title);
        Assert.Contains("fr.locale", message);
        await vm.ShowLoadErrorsAsync();
        Assert.Single(_dialogs.Alerts);
    }
}
