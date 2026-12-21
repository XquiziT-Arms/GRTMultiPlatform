// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Translate Application.. ▸ Edit ▸ Find/Replace..: search all, the
/// result list, replace all with one undo, the session values and the single window.</summary>
public sealed class TranslateSearchTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grttrs-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly TranslatePrefs _prefs = new();

    public TranslateSearchTests()
    {
        _own = LocaleFixture.Own([("GMP_App.kTextCaliber", "Caliber"), ("GMP_App.kTextGun", "Gun"),
            ("GMP_App.kTextGunName", "Gun name"), ("GMP_MainWin.kTitle", "Main")]);
        Write("de", ("GMP_App.kTextCaliber", "Kaliber"), ("GMP_App.kTextGun", "Waffe"), ("GMP_MainWin.kTitle", "Haupt waffe"));
        Write("fr", ("GMP_App.kTextCaliber", "Calibre"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    void Write(string code, params (string, string)[] entries) =>
        LocaleFixture.Language(_dir, code, entries);

    readonly Dictionary<string, string> _own;

    TranslateViewModel Editor(string? destination = "de", IDialogs? dialogs = null)
    {
        var vm = new TranslateViewModel(dialogs ?? _dialogs, new GuiLanguages(_dir, null, null, _own), _prefs);
        if (destination != null) vm.ChooseDestinationCommand.Execute(destination);
        return vm;
    }

    TranslateSearchViewModel Search(TranslateViewModel editor)
    {
        editor.FindReplaceCommand.Execute(null);
        return _dialogs.TranslateSearches[^1];
    }

    static async Task<string[]> Find(TranslateSearchViewModel s, string text, bool destination = false, bool regex = false,
        bool caseSensitive = false)
    {
        s.SearchIn = destination ? 1 : 0;
        s.UseRegex = regex;
        s.CaseSensitive = caseSensitive;
        s.FindText = text;
        await s.SearchAllCommand.ExecuteAsync(null);
        return s.Results.Select(r => r.Id).ToArray();
    }

    [Fact]
    public async Task SearchAll_Source_Destination_PlainRegexAndCase()
    {
        var s = Search(Editor());
        Assert.Equal(["Source Language (en)", "Destination Language (de)"], s.SearchInItems);
        Assert.Equal(Strings.Get("Tr_SearchAll"), s.SearchCaption);
        Assert.Equal(["GMP_App.kTextGun", "GMP_App.kTextGunName"], await Find(s, "gun"));
        Assert.Equal(Strings.Get("Tr_NewSearch"), s.SearchCaption);
        Assert.Equal("Gun name", s.Results[1].Value);
        Assert.Equal(["GMP_App.kTextGun", "GMP_MainWin.kTitle"], await Find(s, "waffe", destination: true));
        Assert.Equal(["GMP_App.kTextGun"], await Find(s, "Waffe", destination: true, caseSensitive: true));
        Assert.Equal(["GMP_App.kTextGun"], await Find(s, "^gun$", regex: true));
        Assert.Empty(await Find(s, "^gun$"));   // plain: the ^ and $ are text
        Assert.Equal(["GMP_App.kTextGunName"], await Find(s, "  gun name "));   // trimmed
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task NoResults_ShowsGrtsAlert_BadRegex_ShowsTheRegexAlert_EmptyText_DoesNothing()
    {
        var s = Search(Editor());
        Assert.Equal(["GMP_App.kTextGun", "GMP_App.kTextGunName"], await Find(s, "gun"));
        Assert.Empty(await Find(s, "nothing like it"));
        var a = Assert.Single(_dialogs.Alerts);
        Assert.Equal("No Results", a.Title);
        Assert.StartsWith("The search did not yield any results.", a.Message);
        Assert.Equal(Strings.Get("Tr_SearchAll"), s.SearchCaption);

        Assert.Empty(await Find(s, "(gun", regex: true));
        Assert.Equal(2, _dialogs.Alerts.Count);
        Assert.Equal("Error", _dialogs.Alerts[1].Title);
        Assert.Contains("\"(gun\"", _dialogs.Alerts[1].Message);

        await Find(s, "gun");
        await Find(s, "   ");
        Assert.Equal(2, _dialogs.Alerts.Count);
        Assert.Equal(2, s.Results.Count);   // nothing happened: the last results stay
    }

    [Fact]
    public async Task ClickingAResult_SelectsTheEntry()
    {
        var editor = Editor();
        var s = Search(editor);
        await Find(s, "waffe", destination: true);
        s.SelectedResult = s.Results[1];
        Assert.Equal("GMP_MainWin.kTitle", editor.Selected!.Id);
        Assert.Equal("Haupt waffe", editor.Translation);
    }

    [Fact]
    public async Task ReplaceAll_OnlyForTheDestination_WithResults()
    {
        var s = Search(Editor());
        Assert.False(s.CanReplace);
        await Find(s, "gun");
        Assert.False(s.CanReplace);
        Assert.False(s.ReplaceAllCommand.CanExecute(null));
        await Find(s, "waffe", destination: true);
        Assert.True(s.CanReplace);
        Assert.True(s.ReplaceAllCommand.CanExecute(null));
        s.SearchIn = 0;   // the results are the destination's, but the choice is the source now
        Assert.False(s.CanReplace);

        _prefs.Destination = null;
        var none = Search(Editor(destination: null));
        Assert.Equal(["Source Language (en)"], none.SearchInItems);
        Assert.False(none.HasDestination);
        none.InDestination = true;
        Assert.Equal(0, none.SearchIn);
    }

    [Fact]
    public async Task ReplaceAll_Plain_ThenUndo_PutsValuesFlagsAndHasChangesBack()
    {
        var editor = Editor();
        var s = Search(editor);
        var de = editor.Destination!;
        Assert.False(editor.HasChanges);
        await Find(s, "WAFFE", destination: true);
        s.ReplaceText = "Gewehr$1";   // plain: $1 is text
        await s.ReplaceAllCommand.ExecuteAsync(null);
        Assert.Equal("Gewehr$1", de.Find("GMP_App.kTextGun")!.Value);
        Assert.Equal("Haupt Gewehr$1", de.Find("GMP_MainWin.kTitle")!.Value);
        Assert.Equal("Kaliber", de.Find("GMP_App.kTextCaliber")!.Value);
        Assert.True(de.Find("GMP_App.kTextGun")!.Changed);
        Assert.True(editor.HasChanges);
        Assert.True(editor.Groups.Single(g => g.Name == "GMP_App").Entries.Single(e => e.Name == "kTextGun").Changed);
        Assert.Equal("Haupt Gewehr$1", s.Results[1].Value);
        Assert.True(s.UndoCommand.CanExecute(null));

        s.UndoCommand.Execute(null);
        Assert.Equal("Waffe", de.Find("GMP_App.kTextGun")!.Value);
        Assert.Equal("Haupt waffe", de.Find("GMP_MainWin.kTitle")!.Value);
        Assert.All(new[] { "GMP_App.kTextGun", "GMP_MainWin.kTitle" }, id =>
        {
            var e = de.Find(id)!;
            Assert.Equal((true, false), (e.Edited, e.Changed));
        });
        Assert.False(de.HasChanges);
        Assert.False(editor.HasChanges);
        Assert.False(editor.Groups.Single(g => g.Name == "GMP_App").Entries.Single(e => e.Name == "kTextGun").Changed);
        Assert.False(s.UndoCommand.CanExecute(null));
        Assert.Equal("Haupt waffe", s.Results[1].Value);
    }

    [Fact]
    public async Task ReplaceAll_RegexWithGroups_CaseSensitive_KeepsOneUndo_UneditedComesBackUnedited()
    {
        var editor = Editor();
        var s = Search(editor);
        var de = editor.Destination!;
        Assert.False(de.Find("GMP_App.kTextGunName")!.Edited);   // English copy, unprocessed
        await Find(s, "(G)un", destination: true, regex: true, caseSensitive: true);
        Assert.Equal(["GMP_App.kTextGunName"], s.Results.Select(r => r.Id));
        s.ReplaceText = "$1ewehr";
        await s.ReplaceAllCommand.ExecuteAsync(null);
        Assert.Equal("Gewehr name", de.Find("GMP_App.kTextGunName")!.Value);
        Assert.True(de.Find("GMP_App.kTextGunName")!.Edited);

        s.ReplaceText = "X";   // a second replace all over the same results: nothing matches "(G)un" now
        await s.ReplaceAllCommand.ExecuteAsync(null);
        Assert.Equal("Gewehr name", de.Find("GMP_App.kTextGunName")!.Value);

        s.UndoCommand.Execute(null);   // the one record: before the first replace
        var e = de.Find("GMP_App.kTextGunName")!;
        Assert.Equal(("Gun name", false, false), (e.Value, e.Edited, e.Changed));
        Assert.False(editor.HasChanges);
        Assert.Equal(1.0 * 3 / 4, editor.Progress, 6);
    }

    [Fact]
    public async Task ReplaceAll_KeepsEarlierChanges_UndoKeepsHasChanges()
    {
        var editor = Editor();
        var s = Search(editor);
        var de = editor.Destination!;
        editor.Select("GMP_App", "kTextCaliber");
        editor.Translation = "Kal.";
        await Find(s, "waffe", destination: true);
        s.ReplaceText = "W";
        await s.ReplaceAllCommand.ExecuteAsync(null);
        s.UndoCommand.Execute(null);
        Assert.True(de.HasChanges);
        Assert.True(de.Find("GMP_App.kTextCaliber")!.Changed);
        Assert.Equal("Kal.", de.Find("GMP_App.kTextCaliber")!.Value);
    }

    /// <summary>Undo never hides unsaved work: an edit made after the replace, or a save between the replace and the
    /// undo (the file then differs from the restored values).</summary>
    [Fact]
    public async Task Undo_AfterAnEditOrASave_StillHasChanges()
    {
        var editor = Editor();
        var s = Search(editor);
        var de = editor.Destination!;
        await Find(s, "waffe", destination: true);
        s.ReplaceText = "W";
        await s.ReplaceAllCommand.ExecuteAsync(null);
        editor.Select("GMP_App", "kTextCaliber");
        editor.Translation = "Kal.";
        s.UndoCommand.Execute(null);
        Assert.True(editor.HasChanges);
        Assert.Equal("Waffe", de.Find("GMP_App.kTextGun")!.Value);

        var path = Path.Combine(_dir, "user-de.locale");
        await s.ReplaceAllCommand.ExecuteAsync(null);
        de.Save(path);
        Assert.False(de.HasChanges);
        s.UndoCommand.Execute(null);
        Assert.Equal("Waffe", de.Find("GMP_App.kTextGun")!.Value);
        Assert.True(de.Find("GMP_App.kTextGun")!.Changed);
        Assert.True(editor.HasChanges);
    }

    /// <summary>Replace, save, a hand edit of a replaced entry, then Undo: the file still has the replace, so the
    /// restored entries are changes.</summary>
    [Fact]
    public async Task Undo_AfterASaveAndAHandEditOfAReplacedEntry_StillHasChanges()
    {
        var editor = Editor();
        var s = Search(editor);
        var de = editor.Destination!;
        await Find(s, "waffe", destination: true);
        s.ReplaceText = "Gewehr";
        await s.ReplaceAllCommand.ExecuteAsync(null);
        de.Save(Path.Combine(_dir, "user-de.locale"));
        editor.Select("GMP_App", "kTextGun");
        editor.Translation = "Flinte";
        s.UndoCommand.Execute(null);
        Assert.Equal("Waffe", de.Find("GMP_App.kTextGun")!.Value);
        Assert.True(de.Find("GMP_App.kTextGun")!.Changed);
        Assert.True(de.Find("GMP_MainWin.kTitle")!.Changed);
        Assert.True(editor.HasChanges);
    }

    /// <summary>An alert text with no buttons (e.g. from a user's .locale) falls back to our alert.</summary>
    [Fact]
    public async Task NewSearch_AlertWithoutButtons_FallsBack()
    {
        Write("en", ("GMP_Alert.kNewSearchResetUndo", "[4][t][m][i][][][]"));   // the user's English edit
        var editor = Editor();
        var s = Search(editor);
        await Find(s, "waffe", destination: true);
        s.ReplaceText = "W";
        await s.ReplaceAllCommand.ExecuteAsync(null);
        _dialogs.AlertAnswers.Enqueue(false);
        await Find(s, "Kaliber", destination: true);
        var (title, _, yes, no) = _dialogs.AlertAsks.Single();
        Assert.Equal(("Content changed", "Yes", "Back"), (title, yes, no));
    }

    [Fact]
    public async Task ReplaceAll_RegexTimeoutOrBadReplacement_ShowsAnAlert_NoChange()
    {
        var editor = Editor();
        var s = Search(editor);
        await Find(s, "waffe", destination: true, regex: true);
        s.FindText = "(";   // changed after the search: the pattern is made again for the replace
        await s.ReplaceAllCommand.ExecuteAsync(null);
        Assert.Equal("Error", Assert.Single(_dialogs.Alerts).Title);
        Assert.False(editor.HasChanges);
        Assert.False(s.UndoCommand.CanExecute(null));
    }

    /// <summary>The reset-undo alert: Back keeps the results and Undo and doesn't search; Yes
    /// searches and drops Undo. No question without an undo record.</summary>
    [Fact]
    public async Task NewSearch_WithAnUndo_AsksFirst()
    {
        var editor = Editor();
        var s = Search(editor);
        await Find(s, "WAFFE", destination: true);
        Assert.Empty(_dialogs.AlertAsks);   // no undo yet: no question
        s.ReplaceText = "Gewehr";
        await s.ReplaceAllCommand.ExecuteAsync(null);

        _dialogs.AlertAnswers.Enqueue(false);   // Back
        Assert.Equal(["GMP_App.kTextGun", "GMP_MainWin.kTitle"], await Find(s, "Kaliber", destination: true));
        var (title, message, yes, no) = _dialogs.AlertAsks.Single();
        Assert.Equal(("Content changed", "Yes", "Back"), (title, yes, no));
        Assert.Contains("Undo", message);
        Assert.True(s.UndoCommand.CanExecute(null));

        _dialogs.AlertAnswers.Enqueue(true);   // Yes
        Assert.Equal(["GMP_App.kTextCaliber"], await Find(s, "Kaliber", destination: true));
        Assert.Equal(2, _dialogs.AlertAsks.Count);
        Assert.False(s.UndoCommand.CanExecute(null));
        Assert.Equal("Gewehr", editor.Destination!.Find("GMP_App.kTextGun")!.Value);   // the replace stays
    }

    [Fact]
    public async Task LanguageChange_ClearsResultsAndUndo()
    {
        var editor = Editor();
        var s = Search(editor);
        await Find(s, "waffe", destination: true);
        s.ReplaceText = "W";
        await s.ReplaceAllCommand.ExecuteAsync(null);
        Assert.True(s.UndoCommand.CanExecute(null));
        editor.ChooseDestinationCommand.Execute("fr");
        Assert.Empty(s.Results);
        Assert.False(s.UndoCommand.CanExecute(null));
        Assert.False(s.CanReplace);
        Assert.Equal(["Source Language (en)", "Destination Language (fr)"], s.SearchInItems);
        Assert.Equal(Strings.Get("Tr_SearchAll"), s.SearchCaption);

        await Find(s, "gun");
        editor.ChooseSourceCommand.Execute("de");
        Assert.Empty(s.Results);
        Assert.Equal("Source Language (de)", s.SearchInItems[0]);
    }

    [Fact]
    public void Command_NeedsTheEditor_OpensOneSearchPerEditor_KeepsTheSession()
    {
        var editor = Editor(destination: null);
        Assert.True(editor.FindReplaceCommand.CanExecute(null));
        editor.FindReplaceCommand.Execute(null);
        editor.FindReplaceCommand.Execute(null);
        Assert.Equal(2, _dialogs.TranslateSearches.Count);
        Assert.Same(_dialogs.TranslateSearches[0], _dialogs.TranslateSearches[1]);
        Assert.Same(editor, _dialogs.TranslateSearches[0].Editor);

        var s = _dialogs.TranslateSearches[0];
        (s.FindText, s.ReplaceText, s.UseRegex, s.CaseSensitive) = ("a", "b", true, true);
        Assert.Equal(("a", "b", true, true), (_prefs.FindText, _prefs.ReplaceText, _prefs.FindRegEx, _prefs.FindCaseSensitive));
        _dialogs.TranslateSearches.Clear();
        var again = Search(Editor());
        Assert.Equal(("a", "b", true, true), (again.FindText, again.ReplaceText, again.UseRegex, again.CaseSensitive));
    }

    [Fact]
    public void MainWindow_KeepsTheSearchSessionValues()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var main = new MainWindowViewModel(ws, noDb, TestUserDb.Unused(), _dialogs, a => a())
        {
            Languages = new GuiLanguages(_dir, null, null, _own),
        };
        var empty = main.LastOpen();
        Assert.Equal(("", "", false, false), (empty.TranslateFindText, empty.TranslateReplaceText, empty.TranslateFindRegEx!.Value,
            empty.TranslateFindCaseSensitive!.Value));
        main.LoadDrawingFlags(new LastOpen([], 0, TranslateFindText: "gun", TranslateReplaceText: "w", TranslateFindRegEx: true,
            TranslateFindCaseSensitive: true));
        main.OpenTranslateCommand.Execute(null);
        var s = Search(_dialogs.Translates.Single());
        Assert.Equal(("gun", "w", true, true), (s.FindText, s.ReplaceText, s.UseRegex, s.CaseSensitive));
        (s.FindText, s.ReplaceText, s.UseRegex, s.CaseSensitive) = ("x", "y", false, false);
        var saved = main.LastOpen();
        Assert.Equal(("x", "y", false, false), (saved.TranslateFindText, saved.TranslateReplaceText, saved.TranslateFindRegEx!.Value,
            saved.TranslateFindCaseSensitive!.Value));
        s.FindText = new string('a', 2000);
        Assert.Equal(FindPrefs.MaxLength, main.LastOpen().TranslateFindText!.Length);
    }

    /// <summary>Dialogs: one window per editor, owned by it; again = the same window; it closes with the editor.</summary>
    [AvaloniaFact]
    public void Window_OneForTheEditor_ClosesWithIt()
    {
        var main = new Window();
        main.Show();
        var dialogs = new Dialogs(() => main);
        TranslateViewModel? editor = null;
        dialogs.ShowTranslate(() => editor = Editor(dialogs: dialogs));
        Dispatcher.UIThread.RunJobs();
        var editorWindow = main.OwnedWindows.OfType<TranslateWindow>().Single();
        Assert.True(editorWindow.FindControl<MenuItem>("FindReplaceItem")!.Command!.CanExecute(null));
        editor!.FindReplaceCommand.Execute(null);
        editor.FindReplaceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var w = editorWindow.OwnedWindows.OfType<TranslateSearchWindow>().Single();
        Assert.True(w.IsVisible);
        Assert.Equal("Source Language (en)", w.FindControl<RadioButton>("SourceButton")!.Content);
        Assert.True(w.FindControl<RadioButton>("SourceButton")!.IsChecked);
        Assert.Equal("Destination Language (de)", w.FindControl<RadioButton>("DestinationButton")!.Content);
        Assert.False(w.FindControl<Button>("ReplaceAllButton")!.IsEffectivelyEnabled);
        editorWindow.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        Assert.False(editorWindow.IsVisible);
    }
}
