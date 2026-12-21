// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The UBCS Edit.. on the load's projectile. OK asks GRT's "Apply value to DB?" when the
/// database has no or another UBCS code: Yes saves it to the database (and the load), No to the load only, Back returns to
/// the chart. The Edit.. button is a narrow pencil, so the whole code shows in the box.</summary>
public sealed class UbcsToDbTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly TempUserDb _user = new();
    readonly string _dir = Directory.CreateTempSubdirectory("grt-ubcs-").FullName;
    readonly ReloadingDb _db;

    public UbcsToDbTests() =>
        _db = ReloadingDb.Open(TestSupport.GrtTestDb.Create(_dir,
            "INSERT INTO projectile(id,mname,pname,lotid,gUBCS,mode) VALUES(7,'Hornady','FTX 45201','','H2B1B-2C4N3','');"));

    public void Dispose()
    {
        _db.Dispose();
        _ws.Dispose();
        _user.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    const string Picked = "M2B1B-2C4N3";

    (DocumentViewModel Vm, LoadDocument Doc, FieldViewModel Ubcs) Load(FakeDialogs d, string maker = "Hornady", string name = "FTX 45201",
        string code = "H2B1B-2C4N3")
    {
        var doc = _ws.New();
        doc.Set("projectile", "mname", maker);
        doc.Set("projectile", "pname", name);
        doc.Set("projectile", "lotid", "");
        doc.Set("projectile", "gUBCS", code);
        var vm = new DocumentViewModel(_ws, doc, _db, _user.Db, d, a => a());
        return (vm, doc, vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Name == "gUBCS"));
    }

    static FakeDialogs PickM(params UbcsDbChoice[] answers)
    {
        var d = new FakeDialogs { UbcsPicks = c => c.Pick(1, 'M') };
        foreach (var a in answers) d.UbcsDbAnswers.Enqueue(a);
        return d;
    }

    [Fact]
    public async Task LoadGrid_DifferentCodeInGrtsDb_Yes_SavesToTheDatabaseAndTheLoad()
    {
        var d = PickM(UbcsDbChoice.Yes);
        var (_, doc, ubcs) = Load(d);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        Assert.Equal(1, d.UbcsDbAsked);
        Assert.Equal(Picked, doc.Get("projectile", "gUBCS"));
        // GRT's own entries can't change: the load's projectile is saved as the user's copy with the new code
        var saved = Assert.Single(_user.Db.Entries("projectile"));
        Assert.Equal(Picked, saved.Get("gUBCS"));
        Assert.Equal("FTX 45201 Copy1", saved.Get("pname"));
        Assert.Equal("FTX 45201 Copy1", doc.Get("projectile", "pname"));
    }

    [Fact]
    public async Task LoadGrid_UsersOwnEntry_Yes_UpdatesItsCode()
    {
        _user.Db.Add("projectile", DbEntry.Blank("projectile").With("mname", "Sierra").With("pname", "MK 2200").With("gUBCS", "H2B1B-2C4N3"));
        var d = PickM(UbcsDbChoice.Yes);
        var (_, doc, ubcs) = Load(d, "Sierra", "MK 2200");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        var saved = Assert.Single(_user.Db.Entries("projectile"));
        Assert.Equal(Picked, saved.Get("gUBCS"));
        Assert.Equal("MK 2200", saved.Get("pname"));
        Assert.Equal(Picked, doc.Get("projectile", "gUBCS"));
        Assert.Equal("MK 2200", doc.Get("projectile", "pname"));
    }

    [Fact]
    public async Task LoadGrid_NotInTheDatabase_No_SavesToTheLoadOnly()
    {
        var d = PickM(UbcsDbChoice.No);
        var (_, doc, ubcs) = Load(d, "Nosler", "Partition 16325");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        Assert.Equal(1, d.UbcsDbAsked);
        Assert.Equal(Picked, doc.Get("projectile", "gUBCS"));
        Assert.Empty(_user.Db.Entries("projectile"));
    }

    [Fact]
    public async Task LoadGrid_Back_ReturnsToTheChart_WithThePicksKept()
    {
        var d = PickM(UbcsDbChoice.Back, UbcsDbChoice.No);
        var (_, doc, ubcs) = Load(d);
        var picks = 0;
        d.UbcsPicks = c => { if (picks++ == 0) c.Pick(1, 'M'); };   // the second time the chart opens, OK as it is
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        Assert.Equal(2, d.UbcsCharts.Count);
        Assert.Same(d.UbcsCharts[0], d.UbcsCharts[1]);
        Assert.Equal(2, d.UbcsDbAsked);
        Assert.Equal(Picked, doc.Get("projectile", "gUBCS"));
        Assert.Empty(_user.Db.Entries("projectile"));
    }

    [Fact]
    public async Task LoadGrid_BackThenCancel_KeepsTheLoadsCode()
    {
        var d = PickM(UbcsDbChoice.Back);
        var (_, doc, ubcs) = Load(d);
        d.UbcsPicks = c => { c.Pick(1, 'M'); d.UbcsOk = d.UbcsCharts.Count < 2; };
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        Assert.Equal(2, d.UbcsCharts.Count);
        Assert.Equal("H2B1B-2C4N3", doc.Get("projectile", "gUBCS"));
    }

    [Fact]
    public async Task LoadGrid_SameCodeAsTheDatabase_DoesNotAsk()
    {
        var d = new FakeDialogs { UbcsPicks = c => c.Pick(1, 'H') };
        var (_, doc, ubcs) = Load(d, code: "T2B1B-2C4N3");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        Assert.Equal(0, d.UbcsDbAsked);
        Assert.Equal("H2B1B-2C4N3", doc.Get("projectile", "gUBCS"));
    }

    [Fact]
    public async Task EditProjectile_IsTheDatabase_DoesNotAsk()
    {
        var d = PickM(UbcsDbChoice.Back);
        var vm = new EntryEditorViewModel("projectile", DbEntry.Blank("projectile").With("mname", "Hornady").With("pname", "FTX 45201"),
            () => UnitSet.Metric, "t", dialogs: d);
        var ubcs = vm.Fields.Single(f => f.Def.Name == "gUBCS");
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)ubcs.Edit!).ExecuteAsync(null);
        Assert.Equal(0, d.UbcsDbAsked);
        Assert.Equal("M????-?????", ubcs.Text);
    }

    [AvaloniaFact]
    public void LoadGrid_EditButtonIsNarrow_TheWholeCodeShows()
    {
        var (vm, _, ubcs) = Load(new FakeDialogs(), code: "H2B1B-2C4N3");
        var w = new Window { Content = new PropertyGrid { Rows = new[] { ubcs } }, Width = 600, Height = 200 };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            w.UpdateLayout();
            var box = w.GetVisualDescendants().OfType<TextBox>().Single(b => b.DataContext == ubcs);
            var edit = w.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("edit") && b.IsEffectivelyVisible);
            Assert.True(edit.Bounds.Width <= 24, $"Edit.. is {edit.Bounds.Width} px wide");
            var text = new FormattedText("H2B1B-2C4N3", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(box.FontFamily, box.FontStyle, box.FontWeight), box.FontSize, null);
            var room = box.Bounds.Width - box.Padding.Left - box.Padding.Right;
            Assert.True(room >= text.Width, $"the box has {room} px for the code's {text.Width} px");
            var boxRight = box.TranslatePoint(new Avalonia.Point(box.Bounds.Width, 0), w)!.Value.X;
            var editLeft = edit.TranslatePoint(new Avalonia.Point(0, 0), w)!.Value.X;
            Assert.True(boxRight <= editLeft + 0.5, "the box runs under the Edit.. button");
        }
        finally { w.Close(); }
        GC.KeepAlive(vm);
    }
}
