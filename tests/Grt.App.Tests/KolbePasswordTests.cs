// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Extras ▸ Edit database… takes a second password (BNP1's) that unlocks only the
/// Kolbe powders window; the Edit database password still unlocks everything.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class KolbePasswordTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly FakeDialogs _dialogs = new();
    readonly TempUserDb _user = new();

    public void Dispose()
    {
        _ws.Dispose();
        _user.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>The test's own password checks (the real hashes are never tested against their passwords).</summary>
    static DbEditMode Mode() => new() { Check = p => p == "charlie pass", KolbeCheck = p => p == "kolbe pass" };

    string Plain => ReloadingDb.PlainFolder(_user.Dir);

    string TestDb() => TestSupport.GrtTestDb.Create(_dir,
        "INSERT INTO caliber(id,cipname,mode) VALUES(1,'.308 Win','');" +
        "INSERT INTO propellant(id,mname,pname,mode,Ba) VALUES(4,'Hodgdon','H4831','',0.43);");

    ReloadingDb PlainDb()
    {
        using (var db = ReloadingDb.Open(TestDb())) db.SavePlainFiles(Plain);
        return ReloadingDb.Open(Plain);
    }

    MainWindowViewModel Vm(ReloadingDb db, DbEditMode mode) =>
        new(_ws, db, _user.Db, _dialogs, a => a()) { DbEdit = mode, Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };

    static readonly PowderName H110 = new("Hodgdon", "H110");
    static readonly IReadOnlyList<(PowderName, double)> Db = [(H110, 3800)];

    Bnp1PowdersViewModel Kolbe(DbEditMode edit)
    {
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, "bnp1-powders.json"));
        store.BaseTable = Bnp1BaseTable.Load(Path.Combine(_dir, Bnp1BaseTable.FileName));   // never the user's real folder
        return new(() => Db, store, new FakeDialogs()) { DbPowders = () => Db, Edit = edit, User = _user.Db };
    }

    [AvaloniaFact]
    public async Task KolbePassword_TurnsOnKolbeOnly_NotGordonsSide_AndOffClearsIt()
    {
        using var db = PlainDb();
        var mode = Mode();
        using var vm = Vm(db, mode);
        var w = new MainWindow(vm, host: null);
        var item = w.Part<MenuItem>("DbEditItem");
        var picker = DbPickerViewModel.Create(db, _user.Db, "propellant", _dialogs, () => UnitSet.Metric, standalone: true, edit: mode);

        _dialogs.PasswordAnswers.Enqueue("kolbe pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Errors);
        Assert.True(mode.KolbeOn);
        Assert.True(mode.KolbeOnly);
        Assert.False(mode.On);
        Assert.False(picker.IsEditing);   // the database windows' Gordon's side stays locked
        Assert.True(w.FindControl<Border>("DbEditBanner")!.IsVisible);   // The red bar shows, saying Kolbe mode
        Assert.Equal(Strings.Get("DbEdit_KolbeOn"), Assert.Single(_dialogs.Infos));
        Assert.True(item.IsChecked);
        Assert.Equal("Edit database (Kolbe powders only)…", AltText.Plain(item.Header));
        Assert.Null(vm.LastOpen().DbEditOn);

        await vm.ToggleDbEditCommand.ExecuteAsync(null);   // off clears it
        Assert.False(mode.KolbeOn);
        Assert.False(mode.On);
        Assert.False(item.IsChecked);
        Assert.Equal("Edit database…", AltText.Plain(item.Header));
        Assert.Equal(2, _dialogs.Infos.Count);
        Assert.Equal(1, _dialogs.PasswordAsked);

        _dialogs.PasswordAnswers.Enqueue("nope");   // a wrong password behaves as before
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.False(mode.KolbeOn);
        Assert.Equal(Strings.Get("DbEdit_Wrong"), Assert.Single(_dialogs.Errors));
        picker.Detach();
    }

    [AvaloniaFact]
    public async Task EditPassword_TurnsOnBoth()
    {
        using var db = PlainDb();
        var mode = Mode();
        using var vm = Vm(db, mode);
        _dialogs.PasswordAnswers.Enqueue("charlie pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.True(mode.On);
        Assert.True(mode.KolbeOn);
        Assert.False(mode.KolbeOnly);
        Assert.Equal(Strings.Get("Cmd_DbEdit"), mode.MenuText);
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.False(mode.On);
        Assert.False(mode.KolbeOn);
    }

    [AvaloniaFact]
    public async Task KolbePassword_OnTheEncryptedDb_NeedsNoCopyNorRestart()
    {
        var group = new MainWindows();
        var closed = 0;
        group.Close = _ => { closed++; return true; };
        using var db = ReloadingDb.Open(TestDb());
        var mode = Mode();
        using var vm = new MainWindowViewModel(_ws, db, _user.Db, _dialogs, a => a(), group: group)
            { DbEdit = mode, Datasheets = new(_dialogs, Path.Combine(_dir, "sheets")) };
        _dialogs.PasswordAnswers.Enqueue("kolbe pass");
        await vm.ToggleDbEditCommand.ExecuteAsync(null);
        Assert.True(mode.KolbeOn);
        Assert.False(mode.On);
        Assert.Empty(_dialogs.AlertAsks);
        Assert.False(ReloadingDb.HasPlainFiles(Plain));
        Assert.False(group.Restarting);
        Assert.Equal(0, closed);
    }

    [Fact]
    public void KolbeViewer_IsEditableWithEitherPassword()
    {
        var mode = Mode();
        var vm = Kolbe(mode);
        Assert.False(vm.EditOn);
        Assert.False(Row(vm).CanEditNote);
        Assert.False(Row(vm).CanEditBase);
        Assert.True(Row(vm).IsLocked);

        mode.KolbeOnly = true;
        Assert.True(vm.EditOn);
        Assert.True(Row(vm).CanEditNote);
        Assert.True(Row(vm).CanEditBase);
        Assert.False(Row(vm).IsLocked);

        mode.TurnOff();
        Assert.False(vm.EditOn);
        Assert.True(Row(vm).IsLocked);

        mode.On = true;   // the Edit database password: the Kolbe viewer too
        Assert.True(vm.EditOn);
        Assert.True(Row(vm).CanEditNote);
        mode.KolbeOnly = true;   // the two levels exclude each other
        Assert.False(mode.On);
        Assert.True(vm.EditOn);
        vm.Detach();
    }

    static Bnp1PowderRowViewModel Row(Bnp1PowdersViewModel vm) => vm.AllRows.Single(r => r.Row.Powder.Equals(H110));
}
