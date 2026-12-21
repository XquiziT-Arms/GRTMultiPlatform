// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Bring back changes…: pick the USB copy, see what it added or changed, bring the ticked rows in.</summary>
public sealed class BringBackTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grtapp-bringback-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));

    public void Dispose()
    {
        _ws.Dispose();
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    string Stick => Path.Combine(_dir, "GRTMultiPlatform");
    string StickData => Path.Combine(Stick, UserDb.PortableFolderName);
    string Loads => Path.Combine(_dir, "pc-loads");

    MainWindowViewModel Vm() => new(_ws, _noDb, _user.Db, _dialogs, a => a()) { LoadsFolder = Loads };

    static UserEntry Gun(string name, string barrel) =>
        DbEntry.Blank("gun").With("name", name).With("cdate", "2026-11-01").With("mode", "userfile").With("descr", barrel);

    void StickHas(params UserEntry[] guns)
    {
        Directory.CreateDirectory(StickData);
        UserDb.WriteFile("gun", guns, Path.Combine(StickData, "gun.xml"));
    }

    [AvaloniaFact]
    public async Task ListsWhatTheStickChanged_BringsInTheTickedRows_AndSaysSo()
    {
        _user.Db.Add("gun", Gun("Krieger", "600"));
        StickHas(Gun("Krieger", "650").With("mdate", "2026-11-25"), Gun("Range rifle", "560"));
        Directory.CreateDirectory(Path.Combine(Stick, "Loads"));
        File.WriteAllText(Path.Combine(Stick, "Loads", "Ladder.grtload"), "load");
        using var vm = Vm();
        _dialogs.Folders.Enqueue(Stick);
        _dialogs.BringBackAnswer = w =>
        {
            Assert.Equal(["Gun|Krieger|Changed there later", "Gun|Range rifle|New", "Load|Ladder.grtload|New"],
                w.Rows.Select(r => $"{r.What}|{r.Name}|{r.Change}"));
            Assert.All(w.Rows, r => Assert.True(r.Bring));
            w.Rows[1].Bring = false;
            return true;
        };

        await vm.BringBackCommand.ExecuteAsync(null);

        Assert.Single(_dialogs.BringBacks);
        Assert.Equal(["Krieger"], _user.Db.Entries("gun").Select(e => e.Get("name")));
        Assert.Equal("650", _user.Db.Entries("gun")[0].Get("descr"));
        Assert.Equal("load", File.ReadAllText(Path.Combine(Loads, "Ladder.grtload")));
        Assert.Equal(("Bring back changes", "Brought back 1 entries and 1 files.", Strings.Get("Ok")), Assert.Single(_dialogs.Alerts));
    }

    [AvaloniaFact]
    public async Task Cancel_BringsNothingIn()
    {
        StickHas(Gun("Range rifle", "560"));
        using var vm = Vm();
        _dialogs.Folders.Enqueue(Stick);
        _dialogs.BringBackAnswer = _ => false;
        await vm.BringBackCommand.ExecuteAsync(null);
        Assert.Empty(_user.Db.Entries("gun"));
        Assert.Empty(_dialogs.Alerts);
    }

    [AvaloniaFact]
    public async Task NotAGmpFolder_ThisCopysOwn_OrNothingNew_IsSaid_AndNoWindowOpens()
    {
        using var vm = Vm();
        _dialogs.Folders.Enqueue(_dir);
        await vm.BringBackCommand.ExecuteAsync(null);
        _user.Db.Add("gun", Gun("Krieger", "600"));
        _dialogs.Folders.Enqueue(_user.Dir);
        await vm.BringBackCommand.ExecuteAsync(null);
        StickHas(_user.Db.Entries("gun")[0]);
        _dialogs.Folders.Enqueue(Stick);
        await vm.BringBackCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.BringBacks);
        Assert.Collection(_dialogs.Alerts,
            a => Assert.StartsWith("No GMP data was found in ", a.Message),
            a => Assert.StartsWith("That is this copy's own folder.", a.Message),
            a => Assert.StartsWith("Nothing to bring back: ", a.Message));
    }

    [AvaloniaFact]
    public void Window_ShowsTheRows_AndBringBackFollowsTheTicks()
    {
        StickHas(Gun("Range rifle", "560"));
        var vm = new BringBackViewModel(Stick, BringBack.Plan(BringBack.Find(Stick)!, _user.Db, null, null));
        var window = new BringBackWindow { DataContext = vm };
        window.Show();
        Assert.True(vm.CanBring);
        vm.NoneCommand.Execute(null);
        Assert.False(vm.CanBring);
        vm.AllCommand.Execute(null);
        Assert.Single(vm.Chosen);
        window.Close();
    }
}
