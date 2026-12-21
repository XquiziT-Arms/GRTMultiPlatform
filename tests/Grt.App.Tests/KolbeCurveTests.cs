// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless;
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

/// <summary>BNP1: the propellant window's vivacity chart drew Gordon's curve in Kolbe's model too, beside the
/// results' chart with Kolbe's. And 0% heat loss is not "closest to Gordon's Reloading Tool".</summary>
public sealed class KolbeCurveTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-kolbecurve-").FullName;
    readonly TempUserDb _user = new();
    readonly List<IDisposable> _own = [];

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_own)) o.Dispose();
        _user.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Synthetic values: N170 has a starting Kolbe Ba, "Nobody / Unknown" has none.</summary>
    ReloadingDb Db()
    {
        var db = ReloadingDb.Open(GrtTestDb.Create(_dir,
            "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Vihtavuori','N170','',''),(2,'Nobody','Unknown','','');"));
        _own.Add(db);
        foreach (var (maker, name) in new[] { ("Vihtavuori", "N170"), ("Nobody", "Unknown") })
            _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", maker).With("pname", name)
                .With("Ba", "0.43").With("a0", "0.4").With("a1", "0").With("z1", "0.5").With("z2", "0.8")
                .With("Qex", "3800"));
        return db;
    }

    sealed record Rig(MainWindowViewModel Main, DocumentViewModel Tab, LoadDocument Doc, Bnp1PowderStore Store, FakeDialogs Dialogs);

    Rig MakeRig()
    {
        var db = Db();
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, "bnp1-powders.json"));
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20), LadderDriver.Compute);
        _own.Add(ws);
        var doc = ws.New();
        doc.Set("propellant", "mname", "Vihtavuori");
        doc.Set("propellant", "pname", "N170");
        var d = new FakeDialogs();
        var main = new MainWindowViewModel(ws, db, _user.Db, d, a => a()) { Bnp1Store = store };
        _own.Add(main);
        return new(main, main.Tabs.Single(t => t.Document == doc), doc, store, d);
    }

    static DbPickerViewModel Standalone(Rig r)
    {
        r.Main.OpenPropellantDbCommand.Execute(null);
        return r.Dialogs.DbWindows.Single(w => w.Table == "propellant").Vm;
    }

    static void Select(DbPickerViewModel vm, string name)
    {
        vm.SearchText = name;
        vm.Selected = vm.Results.First(i => i.Name == name && i.IsUser);
        Assert.NotNull(vm.Details);
    }

    static DbWindow Show(DbPickerViewModel vm)
    {
        var w = new DbWindow { DataContext = vm, Width = 1100, Height = 800 };
        w.Show();
        Redraw(w);
        return w;
    }

    static void Redraw(Window w)
    {
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame();
    }

    static PropellantPicture Picture(DbWindow w) => w.FindControl<PropellantChartView>("PropellantChart")!.Picture!;
    static double StartValue(PropellantPicture p) => (p.Plot.Y + p.Plot.H - p.Curve[0].Points[0].Y) / p.YPerBa;
    static double N170Ba => Bnp1Book.ToBookBa(Bnp1Book.Get(new PowderName("Vihtavuori", "N170"))!.Ba);

    [AvaloniaFact]
    public void Chart_FollowsTheModel_WhileTheWindowIsOpen()
    {
        var r = MakeRig();
        var vm = Standalone(r);
        Select(vm, "N170");
        var w = Show(vm);
        Assert.Null(vm.ChartPowder);
        Assert.Equal(3, Picture(w).Markers.Count);           // Gordon's curve, as before
        Assert.Equal(0.43, StartValue(Picture(w)), 6);

        r.Main.Bnp1Model = true;
        Redraw(w);
        Assert.Empty(Picture(w).Markers);
        Assert.Equal(N170Ba * Bnp1Model.FormFunction(0), StartValue(Picture(w)), 6);
        Assert.Contains(Picture(w).Labels, l => l.Text == Strings.Get("PropChart_Bnp1Model"));
        Assert.False(vm.ShowsNoKolbeBa);

        r.Store.SetDefault(new PowderName("Vihtavuori", "N170"), Bnp1Base.Single, Bnp1Book.FromBookBa(0.5));
        Redraw(w);
        Assert.Equal(0.5 * Bnp1Model.FormFunction(0), StartValue(Picture(w)), 6);   // a changed Ba redraws

        r.Main.Bnp1Model = false;
        Redraw(w);
        Assert.Equal(3, Picture(w).Markers.Count);
        w.Close();
    }

    [AvaloniaFact]
    public void PowderWithoutABa_DrawsNoCurve_AndSaysWhy()
    {
        var r = MakeRig();
        r.Main.Bnp1Model = true;
        var vm = Standalone(r);
        Select(vm, "Unknown");
        var w = Show(vm);
        Assert.True(Picture(w).Empty);                       // not Gordon's curve under Kolbe's model
        var note = w.FindControl<TextBlock>("NoKolbeBa")!;
        Assert.True(note.IsEffectivelyVisible);
        Assert.Equal(Strings.Get("Bnp1_NoEntryYet"), note.Text);

        vm.PropellantTab = 1;                                // the picture tab has no note
        Redraw(w);
        Assert.False(note.IsEffectivelyVisible);
        vm.PropellantTab = 0;
        Select(vm, "N170");
        Redraw(w);
        Assert.False(note.IsEffectivelyVisible);
        Assert.False(Picture(w).Empty);
        w.Close();
    }

    [Fact]
    public async Task LoadsPicker_DrawsTheLoadsOwnBa_ForItsPowder()
    {
        var r = MakeRig();
        r.Main.Bnp1Model = true;
        double ba = Bnp1Book.FromBookBa(0.45);
        Bnp1LoadBa.Set(r.Doc, new Bnp1Entry(Bnp1Base.Single, ba, "user", null, DateTime.UtcNow));
        r.Dialogs.NoMatch.Enqueue(DuplicateChoice.ShowAll);
        await r.Tab.PickCommand.ExecuteAsync(r.Tab.Groups.Single(g => g.Def.Section == "propellant"));
        var vm = r.Dialogs.LastPicker!;
        Select(vm, "N170");
        Assert.Same(r.Tab.Bnp1Panel, vm.ChartPowder);        // the curve the results show
        Assert.Equal(ba, vm.ChartPowder!.ChartBa!.Value, 9);
        Select(vm, "Unknown");
        Assert.NotNull(vm.ChartPowder);
        Assert.NotSame(r.Tab.Bnp1Panel, vm.ChartPowder);
        vm.Detach();
    }

    [Fact]
    public void ClosedWindow_StopsFollowing()
    {
        var r = MakeRig();
        var vm = Standalone(r);
        Select(vm, "N170");
        vm.Detach();
        r.Main.Bnp1Model = true;
        r.Store.Set(new PowderName("Vihtavuori", "N170"), new Bnp1Entry(Bnp1Base.Single, 0.5, "user", null, DateTime.UtcNow));
        Assert.Null(vm.ChartPowder);
    }

    [Fact]
    public void OtherTables_HaveNoKolbeCurve()
    {
        var r = MakeRig();
        r.Main.OpenCaliberDbCommand.Execute(null);
        Assert.Null(r.Dialogs.DbWindows.Single(w => w.Table == "caliber").Vm.Kolbe);
    }

    [Theory]
    [InlineData("Tip_Bnp1HeatLoss")]
    [InlineData("Cmd_Bnp1HeatLossNone")]
    public void HeatLoss_MakesNoClaimAboutGordons(string key) => Assert.DoesNotContain("Gordon", Strings.Get(key));
}
