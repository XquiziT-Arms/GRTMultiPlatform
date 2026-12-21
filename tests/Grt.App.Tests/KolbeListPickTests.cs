// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>With Kolbe's model the propellant pane's title names the
/// Kolbe value in use and opens the Kolbe list, where the load takes the default or a User line; the propellant window shows
/// Kolbe's values.</summary>
public sealed class KolbeListPickTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-kolbepick-").FullName;
    readonly TempUserDb _user = new();
    readonly List<IDisposable> _own = [];

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_own)) o.Dispose();
        _user.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static readonly PowderName N170 = new("Vihtavuori", "N170");
    static readonly PowderName N140 = new("Vihtavuori", "N140");
    static readonly PowderName NotInDb = new("Nobody", "Home Brew");
    static readonly PowderName NoDefault = new("Nobody", "Database Brew");   // a database powder without a Kolbe default

    sealed record Rig(MainWindowViewModel Main, DocumentViewModel Tab, LoadDocument Doc, Bnp1PowderStore Store, FakeDialogs Dialogs)
    {
        public SearchRow Title => Tab.PropellantRows.OfType<SearchRow>().First(r => r.Group.Def.Section == "propellant");

        /// <summary>The Kolbe list, opened from the pane's title.</summary>
        public Bnp1PowdersViewModel Open()
        {
            Title.Pick!.Execute(Title.Group);
            return Dialogs.Bnp1Powders[^1];
        }
    }

    Rig MakeRig(string? storeJson = null, bool noDefault = false)
    {
        var db = ReloadingDb.Open(GrtTestDb.Create(_dir,
            "INSERT INTO propellant(id,mname,pname,lotid,mode) VALUES(1,'Vihtavuori','N170','',''),(2,'Vihtavuori','N140','','')"
            + (noDefault ? ",(3,'Nobody','Database Brew','','');" : ";")));
        _own.Add(db);
        foreach (var p in new[] { N170, N140 })
            _user.Db.Add("propellant", DbEntry.Blank("propellant").With("mname", p.Maker).With("pname", p.Name)
                .With("Ba", "0.43").With("a0", "0.4").With("a1", "0").With("z1", "0.5").With("z2", "0.8").With("Qex", "3800"));
        var path = Path.Combine(_dir, "bnp1-powders.json");
        if (storeJson != null) File.WriteAllText(path, storeJson);
        var store = Bnp1PowderStore.Load(path);
        var ws = new Workspace(new Settings { Bnp1Powder = store.Resolve }, TimeSpan.FromMilliseconds(20), LadderDriver.Compute);
        _own.Add(ws);
        var doc = ws.New();
        doc.Set("propellant", "mname", N170.Maker);
        doc.Set("propellant", "pname", N170.Name);
        var d = new FakeDialogs();
        var main = new MainWindowViewModel(ws, db, _user.Db, d, a => a()) { Bnp1Store = store };
        _own.Add(main);
        return new(main, main.Tabs.Single(t => t.Document == doc), doc, store, d);
    }

    static Bnp1Entry Line(string name, double perBar) =>
        new(Bnp1Base.Single, Bnp1Book.FromBookBa(perBar), "user", null, DateTime.UtcNow) { Name = name };

    static Bnp1Entry? Own(Rig r) => Bnp1LoadBa.Read(r.Doc.Snapshot());

    static void Pick(Bnp1PowdersViewModel list, PowderName p, string? line)
    {
        list.Selected = [list.AllRows.Single(r => r.Row.Powder == p && (line is null ? !r.IsOwn : r.IsOwn && r.LineText == line))];
        Assert.True(list.UseInLoadCommand.CanExecute(null));
    }

    [Fact]
    public void Title_OpensTheDatabaseInGordonsModel_AndTheKolbeListInKolbes()
    {
        var r = MakeRig();
        var database = r.Title.Pick;
        Assert.Equal("Vihtavuori N170", r.Title.Text);
        Assert.NotSame(r.Tab.KolbeListCommand, database);

        r.Main.Bnp1Model = true;
        Assert.Equal("Vihtavuori N170 (Kolbe default)", r.Title.Text);
        var list = r.Open();
        Assert.Equal(N170, list.At!.Row.Powder);   // at the load's powder
        Assert.False(list.At.IsOwn);
        Assert.Empty(r.Dialogs.DbWindows);

        r.Main.CompareGrt = true;   // compare works as Kolbe's model
        Assert.Same(r.Tab.KolbeListCommand, r.Title.Pick);

        r.Main.Bnp1Model = false;
        Assert.Same(database, r.Title.Pick);
        Assert.Equal("Vihtavuori N170", r.Title.Text);
        list.Detach();
    }

    [Fact]
    public async Task UseInLoad_TakesALine_OrTheDefaultBack_InOneUndoStepEach()
    {
        var r = MakeRig();
        r.Store.SetLine(N170, Line("Krieger-1 284 Shehane", 0.45));
        r.Store.SetLine(N170, Line("Old barrel", 0.40));
        r.Main.Bnp1Model = true;
        Assert.Null(Own(r));   // a new load starts on the default, whatever lines there are
        Assert.Equal("Vihtavuori N170 (Kolbe default)", r.Title.Text);
        r.Doc.MarkSaved(Path.Combine(_dir, "a.grtload"));

        var list = r.Open();
        int closed = 0;
        list.Used += () => closed++;
        Pick(list, N170, "Krieger-1 284 Shehane");
        await list.UseInLoadCommand.ExecuteAsync(null);
        Assert.Equal(1, closed);
        Assert.Equal("0.45", r.Tab.Bnp1Panel.BaText);
        Assert.Equal("Krieger-1 284 Shehane", Own(r)!.Name);
        Assert.Equal("Vihtavuori N170 (Krieger-1 284 Shehane)", r.Title.Text);
        list.Detach();

        list = r.Open();
        Assert.Equal("Krieger-1 284 Shehane", list.At!.LineText);   // opens at the line in use
        Pick(list, N170, null);
        await list.UseInLoadCommand.ExecuteAsync(null);
        Assert.Null(Own(r));
        Assert.Equal("Vihtavuori N170 (Kolbe default)", r.Title.Text);
        list.Detach();

        r.Doc.Undo();
        Assert.Equal("Krieger-1 284 Shehane", Own(r)!.Name);
        r.Doc.Undo();
        Assert.Null(Own(r));
        Assert.False(r.Doc.Changed);
        Assert.Equal(2, r.Store.Lines(N170).Count);   // the list itself never changed
    }

    [Fact]
    public async Task UseInLoad_AnotherPowder_ComesInWithItsLine_InOneUndoStep()
    {
        var r = MakeRig();
        r.Store.SetLine(N140, Line("My 308", 0.52));
        r.Store.SetLine(NotInDb, Line("Mine", 0.6));
        r.Main.Bnp1Model = true;
        var list = r.Open();
        Pick(list, N140, "My 308");
        await list.UseInLoadCommand.ExecuteAsync(null);
        Assert.Equal("N140", r.Doc.Get("propellant", "pname"));
        Assert.Equal(("My 308", "0.52"), (Own(r)!.Name, r.Tab.Bnp1Panel.BaText));
        Assert.Equal("Vihtavuori N140 (My 308)", r.Title.Text);

        r.Doc.Undo();
        Assert.Equal("N170", r.Doc.Get("propellant", "pname"));
        Assert.Null(Own(r));

        // a powder in no database has no density, coefficients...: the load keeps its own, and a message says why
        Pick(list, NotInDb, "Mine");
        await list.UseInLoadCommand.ExecuteAsync(null);
        Assert.Contains("home brew", Assert.Single(r.Dialogs.Infos), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("N170", r.Doc.Get("propellant", "pname"));
        Assert.Null(Own(r));
        list.Detach();
    }

    [Fact]
    public async Task UseInLoad_ALockedLoad_IsRefused()
    {
        var r = MakeRig();
        r.Store.SetLine(N170, Line("Krieger", 0.45));
        r.Main.Bnp1Model = true;
        r.Doc.Locked = true;
        var list = r.Open();
        Pick(list, N170, "Krieger");
        await list.UseInLoadCommand.ExecuteAsync(null);
        Assert.Equal(Strings.Get("Bnp1List_NoLoad"), list.Error);
        Assert.Null(Own(r));
        list.Detach();
    }

    [Fact]
    public void LineWithOtherSettings_SaysSo_UntilTheyMatch()
    {
        var r = MakeRig();
        r.Main.Bnp1Model = true;
        Bnp1LoadBa.Set(r.Doc, r.Store.SetLine(N170, Line("Krieger", 0.45) with { HeatLoss = 1, Covolume = true }));
        r.Tab.Bnp1Panel.Refresh();
        Assert.False(r.Tab.Bnp1Panel.HasSettingsNote);

        r.Main.Bnp1HeatLoss = 0.5;
        Assert.Contains("100", r.Tab.Bnp1Panel.SettingsNote);
        Assert.Contains("50", r.Tab.Bnp1Panel.SettingsNote);
        r.Main.Bnp1HeatLoss = 1;
        Assert.False(r.Tab.Bnp1Panel.HasSettingsNote);
        r.Main.Bnp1Covolume = false;
        Assert.True(r.Tab.Bnp1Panel.HasSettingsNote);
        r.Main.Bnp1Covolume = true;

        // a line from before the settings were kept says nothing
        Bnp1LoadBa.Set(r.Doc, r.Store.SetLine(N170, Line("Old", 0.44)));
        r.Main.Bnp1HeatLoss = 0.5;
        Assert.False(r.Tab.Bnp1Panel.HasSettingsNote);
    }

    [Fact]
    public void EditedDefault_NamesThePowderInItsTip()
    {
        var r = MakeRig();
        r.Main.Bnp1Model = true;
        r.Store.SetDefault(N170, Bnp1Base.Single, Bnp1Book.FromBookBa(0.5));
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal("(Kolbe default, edited)", r.Tab.Bnp1Panel.SourceNote);
        Assert.Contains("N170", r.Tab.Bnp1Panel.Tip);
        Assert.DoesNotContain("{0}", r.Tab.Bnp1Panel.Tip);
        Assert.Equal("Vihtavuori N170 (Kolbe default)", r.Title.Text);
    }

    /// <summary>Kolbe's force and Qex in place of Gordon's; with Compare on, both.</summary>
    [Fact]
    public void PropellantWindow_ShowsKolbesValues_AndBothWithCompare()
    {
        var r = MakeRig();
        r.Main.OpenPropellantDbCommand.Execute(null);
        var vm = r.Dialogs.DbWindows.Single(w => w.Table == "propellant").Vm;
        vm.SearchText = "N170";
        vm.Selected = vm.Results.First(i => i.Name == "N170" && i.IsUser);
        string[] Labels() => [.. vm.DetailRows.Select(d => d.Label)];
        string[] gordons = [.. vm.Details!.Fields.Where(f => GridRows.GordonsPowderValues.Contains(f.Def.Name)).Select(f => f.Label)];
        var panel = r.Tab.Bnp1Panel;
        string[] kolbes = [panel.BaseLabel, panel.BaLabel, panel.GasLabel, panel.ForceLabel, panel.QexLabel];
        var before = Labels();
        Assert.NotEmpty(gordons);
        Assert.All(gordons, g => Assert.Contains(g, before));
        Assert.DoesNotContain(panel.ForceLabel, before);

        r.Main.Bnp1Model = true;
        Assert.Equal(before.Except(gordons).Union(kolbes).Order(), Labels().Distinct().Order());
        Assert.Contains("909", vm.DetailRows.Single(d => d.Label == panel.ForceLabel).Value);

        r.Main.CompareGrt = true;
        Assert.Equal(before.Length + kolbes.Length, Labels().Length);
        r.Main.Bnp1Model = false;
        Assert.Equal(before, Labels());
        vm.Detach();
    }

    /// <summary>An older version's store: its Ba becomes a User line, a load that kept its own Ba runs as before, and one
    /// that never kept any now runs on the default, with the line offered.</summary>
    [Fact]
    public void AnOlderVersionsBa_BecomesALine_AndLoadsThatKeptTheirsStay()
    {
        const string old = """
            { "Version": 1, "Powders": {
              "vihtavuori|n170": { "Base": "Single", "Ba": 0.44914457, "Source": "fitted", "FittedFrom": "284 Shehane.grtload", "Date": "2026-12-09T10:00:00Z" }
            } }
            """;
        var r = MakeRig(old);
        r.Main.Bnp1Model = true;
        Assert.Equal("0.458", Bnp1PowderViewModel.Show(Assert.Single(r.Store.Lines(N170)).Ba));
        Assert.Equal(Bnp1Book.Get(N170)!.Ba, r.Store.Get(N170)!.Ba);
        Assert.Equal("Vihtavuori N170 (Kolbe default)", r.Title.Text);
        Assert.Contains("284 Shehane.grtload", r.Tab.Bnp1Panel.DiffersNote);
        Assert.Equal("Use 0.458", r.Tab.Bnp1Panel.UseStoreText);

        Bnp1LoadBa.Set(r.Doc, new Bnp1Entry(Bnp1Base.Single, 0.44914457, "fitted", "284 Shehane.grtload", DateTime.UtcNow));   // as an older version kept it: no name
        r.Tab.Bnp1Panel.Refresh();
        Assert.Equal("0.458", r.Tab.Bnp1Panel.BaText);
        Assert.Equal("Vihtavuori N170 (284 Shehane.grtload)", r.Title.Text);
        Assert.False(r.Tab.Bnp1Panel.HasDiffers);
    }

    /// <summary>The list is one window for all main windows: Use in the load goes to the one last in front.</summary>
    [Fact]
    public async Task UseInLoad_WithTwoWindows_GoesToTheLoadInFront()
    {
        var r = MakeRig();
        r.Store.SetLine(N170, Line("Mine", 0.45));
        r.Main.Bnp1Model = true;
        var group = new MainWindows();
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20), LadderDriver.Compute);
        _own.Add(ws);
        var db = ReloadingDb.Open(GrtTestDb.Create(Directory.CreateDirectory(Path.Combine(_dir, "two")).FullName));
        _own.Add(db);
        var a = new MainWindowViewModel(ws, db, _user.Db, r.Dialogs, x => x(), group: group) { Bnp1Store = r.Store };
        var b = new MainWindowViewModel(ws, db, _user.Db, r.Dialogs, x => x(), group: group) { Bnp1Store = r.Store };
        _own.Add(a);
        _own.Add(b);
        LoadDocument Add(MainWindowViewModel w) => group.As(w, () =>
        {
            var d = ws.New();
            d.Set("propellant", "mname", N170.Maker);
            d.Set("propellant", "pname", N170.Name);
            return d;
        });
        var inA = Add(a);
        var inB = Add(b);
        group.Activate(a);
        a.OpenBnp1PowdersCommand.Execute(null);
        var list = r.Dialogs.Bnp1Powders[^1];
        group.Activate(b);
        Pick(list, N170, "Mine");
        await list.UseInLoadCommand.ExecuteAsync(null);
        Assert.Null(Bnp1LoadBa.Read(inA.Snapshot()));
        Assert.Equal("Mine", Bnp1LoadBa.Read(inB.Snapshot())!.Name);
        list.Detach();
    }

    /// <summary>A powder without a default: the line keeps the base its Ba was found with. (A database powder: the
    /// user's own propellants are listed only once they have a Kolbe line.)</summary>
    [Fact]
    public async Task AddLine_FromTheLoadsOwnBa_TakesItsBaseToo()
    {
        var r = MakeRig(noDefault: true);
        r.Doc.Set("propellant", "mname", NoDefault.Maker);
        r.Doc.Set("propellant", "pname", NoDefault.Name);
        Bnp1LoadBa.Set(r.Doc, new Bnp1Entry(Bnp1Base.Double, Bnp1Book.FromBookBa(0.6), "user", null, DateTime.UtcNow));
        r.Main.Bnp1Model = true;
        var list = r.Open();
        var row = list.AllRows.Single(x => x.Row.Powder == NoDefault);
        Assert.NotEqual(Bnp1Base.Double, row.Row.Base);
        list.Selected = [row];
        r.Dialogs.TextAnswers.Enqueue("Mine");
        r.Dialogs.TextAnswers.Enqueue("0.6");
        await list.AddLineCommand.ExecuteAsync(null);
        var line = Assert.Single(r.Store.Lines(NoDefault));
        Assert.Equal(("Mine", Bnp1Base.Double), (line.Name, line.Base));
        list.Detach();
    }

    [Fact]
    public void RenamingALine_KeepsItsDay_AndSaysWhen()
    {
        var r = MakeRig();
        var line = r.Store.SetLine(N170, Line("Old", 0.45) with { Date = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) });
        r.Main.Bnp1Model = true;
        var list = r.Open();
        list.AllRows.Single(x => x.IsOwn).LineText = "New";
        var now = Assert.Single(r.Store.Lines(N170));
        Assert.Equal(("New", line.Date), (now.Name, now.Date));
        Assert.True(now.NameDate > line.Date);
        list.Detach();
    }

    /// <summary>A powder without a default: a load on its seed stays on it when a line comes in, and the pane offers the line.</summary>
    [Fact]
    public void ASeededLoad_StaysOnItsSeed_AndTheNewLineIsOffered()
    {
        var r = MakeRig();
        r.Doc.Set("propellant", "mname", NotInDb.Maker);
        r.Doc.Set("propellant", "pname", NotInDb.Name);
        r.Store.SeedFunc = l => new Bnp1Powder(r.Store.BaseFor(NotInDb, GrtLoad.Parse(l).P.Qex).Base, Bnp1Book.FromBookBa(0.5), true);
        r.Main.Bnp1Model = true;
        Assert.NotNull(r.Store.Resolve(r.Doc.Snapshot()));
        Assert.True(r.Store.KeepSeedIn(r.Doc) || r.Store.SeededFor(r.Doc.Snapshot()) is not null);
        r.Store.SetLine(NotInDb, Line("Mine", 0.6));
        var pane = r.Tab.Bnp1Panel;
        pane.Refresh();
        Assert.Equal(("0.5", "starting value"), (pane.BaText, pane.UsedText));
        Assert.Equal("Starting value in use (your Mine: 0.6)", pane.DiffersNote);
        r.Store.SetLine(NotInDb, Line("Second", 0.7));
        pane.Refresh();
        Assert.Equal("Starting value in use (2 User lines)", pane.DiffersNote);
        r.Store.RemoveLine(NotInDb, r.Store.Lines(NotInDb)[1].Id!);
        pane.Refresh();
        pane.UseStoreBaCommand.Execute(null);
        Assert.Equal(("0.6", "Mine", ""), (pane.BaText, pane.UsedText, pane.DiffersNote));
    }
}
