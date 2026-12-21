// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Sections 5 and 6: behaviour and consistency.</summary>
[Collection("IconSet")]   // the main window reads the app-wide look
public sealed class GuiBehaviourTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt244c-").FullName;
    readonly TempUserDb _user = new();
    public void Dispose()
    {
        _user.Dispose();
        Directory.Delete(_tmp, recursive: true);
    }

    static Point Centre(MenuItem item, Window w) =>
        item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), w)!.Value;

    static void Click(Window w, Point p)
    {
        w.MouseMove(p);
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Runs <paramref name="body"/> with a main window and its File and Edit menus.</summary>
    static void WithMainMenu(Action<Window, MenuItem, MenuItem> body)
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => Dispatcher.UIThread.Post(a));
        var w = new MainWindow(vm, host: null) { Width = 1600, Height = 900 };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var items = w.FindControl<Menu>("MainMenu")!.Items.OfType<MenuItem>().ToList();
            body(w, items.Single(m => (string?)m.Header == Strings.Get("Menu_File")),
                items.Single(m => (string?)m.Header == Strings.Get("Menu_Edit")));
        }
        finally { w.Close(); }
    }

    /// <summary>B1: with File open, a click on Edit opened Edit on the way in (hover) and the click then closed it,
    /// so the menu needed a second click. The click now leaves Edit open.</summary>
    [AvaloniaFact]
    public void MainMenu_ClickOnAnotherMenu_WhileOneIsOpen_LeavesItOpen() => WithMainMenu((w, file, edit) =>
    {
        Click(w, Centre(file, w));
        Assert.True(file.IsSubMenuOpen);
        Click(w, Centre(edit, w));
        Assert.False(file.IsSubMenuOpen);
        Assert.True(edit.IsSubMenuOpen);
    });

    /// <summary>B1: a click on the menu a click opened still closes it, as before.</summary>
    [AvaloniaFact]
    public void MainMenu_SecondClickOnTheSameMenu_StillClosesIt() => WithMainMenu((w, file, edit) =>
    {
        Click(w, Centre(file, w));
        Assert.True(file.IsSubMenuOpen);
        Click(w, Centre(file, w));
        Assert.False(file.IsSubMenuOpen);
        Click(w, Centre(edit, w));
        Assert.True(edit.IsSubMenuOpen);
        Click(w, Centre(edit, w));
        Assert.False(edit.IsSubMenuOpen);
    });

    /// <summary>B1: File opened by a click, Edit by hovering over it, then two clicks on Edit: the first keeps it
    /// open, the second closes it.</summary>
    [AvaloniaFact]
    public void MainMenu_HoverOpenedMenu_FirstClickKeeps_SecondClickCloses() => WithMainMenu((w, file, edit) =>
    {
        Click(w, Centre(file, w));
        w.MouseMove(Centre(edit, w));
        Dispatcher.UIThread.RunJobs();
        Assert.True(edit.IsSubMenuOpen);
        Click(w, Centre(edit, w));
        Assert.True(edit.IsSubMenuOpen);
        Click(w, Centre(edit, w));
        Assert.False(edit.IsSubMenuOpen);
    });

    /// <summary>C2: the Gun Database's apply button sits left of Cancel, as Choose does in the caliber, projectile
    /// and propellant pickers.</summary>
    [AvaloniaFact]
    public void GunDb_ApplyIsLeftOfCancel_AsInTheOtherPickers()
    {
        static List<string?> Order(Window w, params string[] names)
        {
            var row = (Panel)w.FindControl<Button>(names[0])!.Parent!;
            return row.Children.OfType<Button>().Select(b => b.Name).Where(names.Contains).ToList();
        }
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var gun = new GunDbWindow
        {
            DataContext = new GunDbViewModel(null, ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db")), _user.Db, new FakeDialogs(), () => ws.Units),
        };
        gun.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["ApplyButton", "CancelButton"], Order(gun, "ApplyButton", "CancelButton"));
        gun.Close();

        using var db = ReloadingDb.Open(GrtTestDb.Create(_tmp, ""));
        var picker = new DbWindow { DataContext = DbPickerViewModel.Create(db, _user.Db, "projectile", new FakeDialogs(), () => UnitSet.Metric) };
        picker.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["ApplyButton", "CancelButton"], Order(picker, "ApplyButton", "CancelButton"));
        picker.Close();
    }

    /// <summary>C3: the Gun Database's "No exact match" question has the words of the other databases' question
    /// (GRT's kAlertNoExactMatchAddToDb), with or without the gun's name.</summary>
    [Fact]
    public void GunDb_NoMatchQuestion_IsWordedAsTheOtherDatabases()
    {
        Assert.Equal("No exact match found. \"My Rifle\" Do you want to import as a new entry into the database?",
            Strings.Format("Db_NoMatch", "My Rifle"));
        Assert.Equal("No exact match found. Do you want to import as a new entry into the database?", Strings.Get("GunDb_NoMatchUnnamed"));
        Assert.Null(Strings.English().Select(e => e.Key).FirstOrDefault(k => k == "GunDb_NoMatch"));
    }

    /// <summary>C5: Extras ▸ Powder Calibration has a shortcut like the other tools of its block (Ctrl+Shift+9), and
    /// the window binds it.</summary>
    [Fact]
    public void PowderCalibration_HasAShortcut_AsTheOtherTools()
    {
        var item = MenuModel.KeyBindings.Single(e => e.Command == "OpenPowderCalibrationCommand");
        Assert.Equal("Ctrl+Shift+D9", item.Gesture);
        Assert.True(item.Binds);
        Assert.Single(MenuModel.KeyBindings, e => e.Gesture == "Ctrl+Shift+D9" || e.MacGesture == "Cmd+Shift+D9");
    }

    /// <summary>C9: in Choose a projectile the diameter filter's tick box sits above the column headers, not between
    /// the headers and their rows.</summary>
    [AvaloniaFact]
    public void ProjectilePicker_DiameterFilter_SitsAboveTheColumnHeaders()
    {
        using var db = ReloadingDb.Open(GrtTestDb.Create(_tmp,
            "INSERT INTO projectile(id,mname,pname,lotid,caliber,gdia,glen,gmass,g1bc,g7bc,gUBCS,mode) VALUES" +
            "(7,'Sierra','MatchKing','','.308',7.82,31.5,168,0.462,0.218,'MSB1','');"));
        var vm = DbPickerViewModel.Create(db, _user.Db, "projectile", new FakeDialogs(), () => UnitSet.Metric);
        vm.DiameterFilter = 7.82;
        var w = new DbWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            double Top(Control c) => c.TranslatePoint(default, w)!.Value.Y;
            var filter = w.FindControl<CheckBox>("DiameterFilter")!;
            var headers = w.FindControl<Control>("ProjectileHeaders")!;
            var list = w.FindControl<ListBox>("List")!;
            Assert.True(filter.IsEffectivelyVisible);
            Assert.True(Top(filter) + filter.Bounds.Height <= Top(headers), "the tick box is above the headers");
            Assert.True(Top(headers) < Top(list), "the headers are above the rows");
        }
        finally { w.Close(); }
    }
}
