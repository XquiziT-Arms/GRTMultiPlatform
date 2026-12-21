// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Kolbe powders ▸ Export User lines… without a password, and Import…, which takes that file or
/// the defaults' and never mixes the two.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class Bnp1UserLinesFileTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-userlines-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static readonly PowderName H4350 = new("Hodgdon", "H4350");
    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly IReadOnlyList<(PowderName, double)> Db = [(H4350, 3700), (N170, 3800)];

    Bnp1PowderStore Store(string name)
    {
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, name, "bnp1-powders.json"));
        store.BaseTable = Bnp1BaseTable.Load(Path.Combine(_dir, name, Bnp1BaseTable.FileName));   // never the user's real folder
        return store;
    }

    static Bnp1PowdersViewModel List(Bnp1PowderStore store, FakeDialogs dialogs, DbEditMode? edit = null) =>
        new(() => Db, store, dialogs) { DbPowders = () => Db, Edit = edit };

    static Bnp1Entry Line(double ba, string name, int day = 1) =>
        new(Bnp1Base.Single, ba, "user", null, new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc)) { Name = name };

    string Csv(string name) => Path.Combine(_dir, name);

    async Task<string> Exported(Bnp1PowderStore store)
    {
        var dialogs = new FakeDialogs();
        dialogs.ExportSaves.Enqueue(Csv("user.csv"));
        await List(store, dialogs, new DbEditMode()).ExportUserCommand.ExecuteAsync(null);
        return Csv("user.csv");
    }

    [Fact]
    public async Task Export_IsForEveryUser_HasEveryUserLine_AndItsOwnName()
    {
        var store = Store("a");
        var dialogs = new FakeDialogs();
        var vm = List(store, dialogs, new DbEditMode());   // Edit database… is off
        Assert.False(vm.ExportUserCommand.CanExecute(null));   // no User lines yet
        store.SetLine(N170, Line(0.44, "Krieger-1"));
        store.SetLine(H4350, Line(0.5, "Range"));
        Assert.True(vm.ExportUserCommand.CanExecute(null));
        vm.KolbeDefaults = true;   // whatever the list shows
        dialogs.ExportSaves.Enqueue(Csv("user.csv"));
        await vm.ExportUserCommand.ExecuteAsync(null);

        Assert.StartsWith("User powder bases 20", Assert.Single(dialogs.ExportNames).Item1);
        var read = Bnp1UserLinesFile.Read(File.ReadAllText(Csv("user.csv")));
        Assert.Equal(["Krieger-1", "Range"], read.Select(l => l.Entry.Name!).Order(StringComparer.Ordinal));
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Import_IntoAFreshCopy_BringsTheTickedLines_AndLeavesTheDefaults()
    {
        var a = Store("a");
        a.SetLine(N170, Line(0.44, "Krieger-1"));
        a.SetLine(H4350, Line(0.5, "Range"));
        var file = await Exported(a);
        var fresh = Store("b");
        var defaults = new[] { N170, H4350 }.Select(fresh.Default).ToList();
        var dialogs = new FakeDialogs { UserLineAnswer = w =>
        {
            Assert.All(w.Rows, r => Assert.True(r.Bring && r.Change == "New"));
            w.Rows.Single(r => r.Name == "Range").Bring = false;
            return true;
        } };
        var vm = List(fresh, dialogs);
        dialogs.ImportFiles.Enqueue([file]);
        await vm.ImportCommand.ExecuteAsync(null);

        Assert.Single(dialogs.UserLineImports);
        Assert.Equal((0.44, "Krieger-1"), (Assert.Single(fresh.Lines(N170)).Ba, fresh.Lines(N170)[0].Name));
        Assert.Empty(fresh.Lines(H4350));
        Assert.Equal(defaults, new[] { N170, H4350 }.Select(fresh.Default));
        Assert.Contains(vm.AllRows, r => r.IsOwn);   // the list shows it

        dialogs.UserLineAnswer = _ => false;   // Cancel
        dialogs.ImportFiles.Enqueue([file]);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Empty(fresh.Lines(H4350));
    }

    [Fact]
    public async Task Import_SaysWhatALineReplaces_AndLeavesANewerOneUnticked()
    {
        var a = Store("a");
        a.SetLine(N170, Line(0.44, "Krieger-1", 5));
        a.SetLine(H4350, Line(0.5, "Range", 5));
        var file = await Exported(a);
        a.SetLine(N170, a.Lines(N170)[0] with { Ba = 0.46, Date = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc) });
        a.SetLine(H4350, a.Lines(H4350)[0] with { Ba = 0.51, Date = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc) });
        var dialogs = new FakeDialogs();
        dialogs.ImportFiles.Enqueue([file]);
        await List(a, dialogs).ImportCommand.ExecuteAsync(null);

        var w = Assert.Single(dialogs.UserLineImports);
        Assert.All(w.Rows, r => Assert.StartsWith("Replaces ", r.Change));
        Assert.Equal([("Krieger-1", false), ("Range", true)], w.Rows.Select(r => (r.Name, r.Bring)).Order());
        Assert.Equal(0.46, Assert.Single(a.Lines(N170)).Ba);
        Assert.Equal(0.5, Assert.Single(a.Lines(H4350)).Ba);
    }

    [Fact]
    public async Task TheDefaultsFile_LeavesTheUserLines_AndAnIdenticalOrBadFileSaysSo()
    {
        var a = Store("a");
        a.SetLine(N170, Line(0.44, "Krieger-1"));
        var lines = a.Lines(N170).ToList();
        var dialogs = new FakeDialogs();
        var vm = List(a, dialogs);
        dialogs.ExportSaves.Enqueue(Csv("defaults.csv"));
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.StartsWith("Kolbe powder bases 20", dialogs.ExportNames[0].Item1);
        dialogs.ImportFiles.Enqueue([Csv("defaults.csv")]);
        await vm.ImportCommand.ExecuteAsync(null);
        dialogs.ImportFiles.Enqueue([await Exported(a)]);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(["The file changes nothing.", "The file changes nothing."], dialogs.Infos);

        File.WriteAllText(Csv("bad.csv"), "Maker,Powder,User line,Base,Ba\r\nVihtavuori,N170,x,Single,none\r\n");
        dialogs.ImportFiles.Enqueue([Csv("bad.csv")]);
        await vm.ImportCommand.ExecuteAsync(null);
        Assert.StartsWith("bad.csv is not a Kolbe powders file.\nline 2: ", Assert.Single(dialogs.Errors));
        Assert.Empty(dialogs.UserLineImports);
        Assert.Equal(lines, a.Lines(N170));
    }

    [AvaloniaFact]
    public void Window_ShowsTheRows_AndImportFollowsTheTicks()
    {
        var store = Store("a");
        store.SetLine(N170, Line(0.44, "Krieger-1"));
        var vm = new ImportUserLinesViewModel("User powder bases 2026-12-12.csv", Bnp1UserLinesFile.Changes(
            [new(N170, Line(0.46, "Krieger-1", 5)), new(H4350, Line(0.5, "Range rifle with a 26 in barrel"))], store));
        var window = new ImportUserLinesWindow { DataContext = vm };
        window.Show();
        var import = window.FindControl<Button>("ImportButton")!;
        Assert.True(import.IsEnabled);
        vm.NoneCommand.Execute(null);
        Assert.False(import.IsEnabled);
        vm.AllCommand.Execute(null);
        Assert.Equal(2, vm.Chosen.Count());
        window.Close();
    }
}
