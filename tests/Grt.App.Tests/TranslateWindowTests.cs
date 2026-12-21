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

/// <summary>Help ▸ Translate Application..: the window's controls and close question, the main window's command and
/// the session values.</summary>
public sealed class TranslateWindowTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grttrw-").FullName;
    readonly FakeDialogs _dialogs = new();

    readonly Dictionary<string, string> _own = LocaleFixture.Own([("GMP_App.kAlertTest", "[2][T][M][I][&OK][][]"), ("GMP_App.kTextGun", "Gun")]);

    public TranslateWindowTests() => LocaleFixture.Language(_dir, "de", [("GMP_App.kTextGun", "Waffe")]);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    TranslateViewModel Vm(TranslatePrefs? prefs = null) => new(_dialogs, new GuiLanguages(_dir, null, null, _own), prefs ?? new());

    [AvaloniaFact]
    public void Window_ShowsTheSelection_EditsTheBox_AsksBeforeClosing()
    {
        var vm = Vm(new TranslatePrefs { Destination = "de", Item = "GMP_App.kTextGun" });
        var w = new TranslateWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        T Get<T>(string name) where T : Control => w.FindControl<T>(name)!;
        Assert.Equal("GMP_App.kTextGun", Get<TextBlock>("KeyLabel").Text);
        Assert.Equal("Gun", Get<TextBox>("SourceBox").Text);
        Assert.Equal("Waffe", Get<TextBox>("TranslationBox").Text);
        Assert.False(Get<Button>("TestButton").IsVisible);
        Assert.True(Get<MenuItem>("FindReplaceItem").Command!.CanExecute(null));
        Assert.Equal("de: Deutsch", Get<MenuItem>("DestinationPicker").Header);
        Get<TextBox>("TranslationBox").Text = "Gewehr";
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.HasChanges);
        Assert.Equal("Gewehr", vm.Destination!.Find("GMP_App.kTextGun")!.Value);

        w.Close();   // asked: Back (the default) keeps it
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.IsVisible);
        Assert.Equal(["de.locale"], _dialogs.LocaleChangedAsked);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Discard);
        Get<MenuItem>("CloseItem").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
    }

    [Fact]
    public void MainWindow_OpensTheEditor_KeepsItsSessionValues()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var main = new MainWindowViewModel(ws, noDb, TestUserDb.Unused(), _dialogs, a => a())
        {
            Languages = new GuiLanguages(_dir, null, null, _own),
        };
        Assert.Null(main.LastOpen().TranslateDestination);
        main.LoadDrawingFlags(new LastOpen([], 0, TranslateSource: "de", TranslateDestination: "de", TranslateItem: "GMP_App.kTextGun"));
        main.OpenTranslateCommand.Execute(null);
        var vm = Assert.Single(_dialogs.Translates);
        Assert.Equal(("de", "de", "GMP_App.kTextGun"), (vm.Source.Code, vm.Destination!.Code, vm.Selected!.Id));
        vm.ChooseSourceCommand.Execute("en");
        vm.Select("GMP_App", "kAlertTest");
        var s = main.LastOpen();
        Assert.Equal(("en", "de", "GMP_App.kAlertTest"), (s.TranslateSource, s.TranslateDestination, s.TranslateItem));
        using var sibling = main.Sibling();
        Assert.Same(main.Translate, sibling.Translate);
        main.LoadDrawingFlags(new LastOpen([], 0));
        Assert.Null(main.Translate.Destination);
    }

    /// <summary>Its owner closing (or the app quitting) closes it without asking: the main window asked already.</summary>
    [AvaloniaFact]
    public void OwnerClosing_ClosesIt_WithoutAsking()
    {
        var owner = new Window();
        owner.Show();
        var vm = Vm(new TranslatePrefs { Destination = "de", Item = "GMP_App.kTextGun" });
        var w = new TranslateWindow { DataContext = vm };
        w.Show(owner);
        vm.Translation = "Gewehr";
        owner.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(owner.IsVisible);
        Assert.False(w.IsVisible);
        Assert.Empty(_dialogs.LocaleChangedAsked);
    }

    /// <summary>Quit asks the editor too, before anything closes: Back stops it with nothing closed and a later Quit asks
    /// again; Discard closes everything.</summary>
    [SampleFact]
    public async Task Quit_AsksTheEditor_BackStopsIt_DiscardClosesAll()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        var group = new MainWindows();
        var closed = new List<MainWindowViewModel>();
        group.Close = m =>
        {
            closed.Add(m);
            return true;
        };
        using var main = new MainWindowViewModel(ws, noDb, TestUserDb.Unused(), _dialogs, a => a(), group: group)
        {
            Languages = new GuiLanguages(_dir, null, null, _own),
        };
        var load = Path.Combine(_dir, "a.grtload");
        File.Copy(Samples.First, load);
        await main.OpenPathAsync(load);
        main.Tabs[0].Document.Set("gun", "GunName", "Test");
        main.OpenTranslateCommand.Execute(null);
        var editor = _dialogs.Translates.Single();
        editor.ChooseDestinationCommand.Execute("de");
        editor.Select("GMP_App", "kTextGun");
        editor.Translation = "Gewehr";

        // the editor is asked first (Back, the default): the load is not asked
        Assert.False(await group.QuitAsync());
        Assert.Empty(_dialogs.Asked);
        Assert.Equal(["de.locale"], _dialogs.LocaleChangedAsked);
        Assert.Empty(closed);
        Assert.False(group.Quitting);

        _dialogs.SaveChanges.Enqueue(SaveChoice.Discard);
        _dialogs.LocaleChanged.Enqueue(SaveChoice.Discard);
        Assert.True(await group.QuitAsync());
        Assert.Equal(["a"], _dialogs.Asked);   // then the load
        Assert.Equal(2, _dialogs.LocaleChangedAsked.Count);
        Assert.Equal([main], closed);
        Assert.True(group.Quitting);
    }
}
