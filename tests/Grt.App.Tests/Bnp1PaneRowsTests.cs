// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>While BNP1 runs alone (BNP1 mode on, Compare with Gordon's Reloading Tool off) the panes show only
/// what the BNP1 model reads: its base and Ba, Pcd, the powder temperature, the charge and the ladder. GRT's powder
/// constants, Initial pressure and Bullet resistance are left out of the rows, not out of the load.</summary>
[Collection("IconSet")]   // the headless test shows a window (app-wide resources)
public sealed class Bnp1PaneRowsTests : IDisposable
{
    readonly Workspace _ws = new(new Settings(), TimeSpan.FromMilliseconds(20));
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { _ws.Dispose(); _noDb.Dispose(); }

    DocumentViewModel Vm(LoadDocument doc) => new(_ws, doc, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());

    /// <summary>A row as its field's section.name, "🔍 section" for a search row, "BNP1" for BNP1's row, the title for the rest.</summary>
    static string[] Names(IEnumerable<object> rows) => [.. rows.Select(r => r switch
    {
        SearchRow s => "🔍 " + s.Group.Def.Section,
        SectionRow s => s.Title,
        InfoRow i => i.Label,
        Bnp1PowderViewModel => "BNP1",
        FieldViewModel f => f.Def.Section + "." + f.Def.Name,
        _ => r.ToString()!,
    })];

    static readonly string[] Hidden = ["propellant.Qex", "propellant.k", "propellant.Ba", "propellant.a0", "propellant.z1",
        "propellant.z2", "propellant.pn", "propellant.pc", "projectile.gpressure", "projectile.gfriction"];

    [SampleFact]
    public void Bnp1Alone_PropellantPane_ShowsOnlyWhatBnp1Reads()
    {
        var vm = Vm(_ws.Open(Samples.First));
        vm.Bnp1Mode = true;
        Assert.Equal(new[] { "🔍 propellant", "BNP1", "propellant.pcd", "propellant.pt", "propellant.tcc", "propellant.tch",
            "propellant.mc", "propellant.laddercnt", "propellant.laddermc", Strings.Get("Grid_Optional"), "propellant.primer",
            "propellant.brass" }, Names(vm.PropellantShownRows));
        Assert.Empty(Names(vm.ProjectileShownRows).Intersect(Hidden));
        Assert.Empty(Names(vm.CompactShownRows).Intersect(Hidden));
        // only the hidden fields go: every other row stays, in its order
        Assert.Equal(Names(vm.ProjectileRows).Except(Hidden), Names(vm.ProjectileShownRows));
        Assert.Equal(Names(GridRows.WithBnp1Compact(vm.CompactRows, vm.Bnp1Panel)).Except(Hidden), Names(vm.CompactShownRows));
        Assert.Contains(vm.Bnp1Panel, vm.CompactShownRows);
    }

    [SampleFact]
    public void GrtMode_AndCompare_ShowGrtsRowsAsBefore()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var propellant = vm.PropellantShownRows;
        var compact = vm.CompactShownRows;
        Assert.Same(vm.ProjectileRows, vm.ProjectileShownRows);
        Assert.Equal(Names(GridRows.WithBnp1Propellant(vm.PropellantRows, vm.Bnp1Panel)), Names(propellant));
        vm.Bnp1Mode = true;
        vm.CompareGrt = true;   // Compare runs Gordon's Reloading Tool too, which reads them all
        Assert.Same(propellant, vm.PropellantShownRows);
        Assert.Same(compact, vm.CompactShownRows);
        Assert.Same(vm.ProjectileRows, vm.ProjectileShownRows);
        vm.CompareGrt = false;
        Assert.NotSame(propellant, vm.PropellantShownRows);
        vm.Bnp1Mode = false;
        Assert.Same(propellant, vm.PropellantShownRows);
        Assert.Same(compact, vm.CompactShownRows);
        Assert.Same(vm.ProjectileRows, vm.ProjectileShownRows);
    }

    [SampleFact]
    public void Switching_TellsTheGrids_OnlyWhenTheRowsChange()
    {
        var vm = Vm(_ws.Open(Samples.First));
        var changed = new List<string>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => { if (e.PropertyName!.EndsWith("ShownRows")) changed.Add(e.PropertyName); };
        vm.CompareGrt = true;
        vm.Bnp1Mode = true;
        Assert.Empty(changed);
        vm.CompareGrt = false;
        Assert.Equal(new[] { "PropellantShownRows", "CompactShownRows", "ProjectileShownRows" }, changed);
        vm.Bnp1Mode = true;   // the window sets it again for every tab
        Assert.Equal(3, changed.Count);
        vm.Bnp1Mode = false;
        Assert.Equal(6, changed.Count);
    }

    [SampleFact]
    public void HiddenRows_KeepTheirValues_AndAreSaved()
    {
        var doc = _ws.Open(Samples.First);
        var vm = Vm(doc);
        var before = Hidden.ToDictionary(h => h, h => doc.Get(h.Split('.')[0], h.Split('.')[1]));
        var xml = doc.Xml.ToString();
        vm.Bnp1Mode = true;
        Assert.Equal(xml, doc.Xml.ToString());   // hiding writes nothing
        var path = Path.Combine(Directory.CreateTempSubdirectory("grt-bnp1-pane-").FullName, "load.grtload");
        GrtLoadFile.Save(doc, path);
        var saved = GrtLoadFile.Open(path);
        foreach (var (h, v) in before) Assert.Equal(v, saved.Get(h.Split('.')[0], h.Split('.')[1]));
        vm.Bnp1Mode = false;
        foreach (var h in Hidden)
        {
            var f = vm.Groups.SelectMany(g => g.Fields).Single(x => x.Def.Section + "." + x.Def.Name == h);
            Assert.Contains(f, h.StartsWith("projectile") ? vm.ProjectileShownRows : vm.PropellantShownRows);
            Assert.Equal(before[h], doc.Get(f.Def.Section, f.Def.Name));
        }
    }

    /// <summary>The panes on screen: the window's grids follow the switch (headless).</summary>
    [AvaloniaFact]
    public async Task Panes_OnScreen_FollowBnp1Mode()
    {
        var main = new MainWindowViewModel(_ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        try
        {
            await main.NewCommand.ExecuteAsync(null);
            var win = new Window { Width = 1600, Height = 1000, DataContext = main, Content = new DocumentView { DataContext = main.Selected } };
            win.Show();
            Dispatcher.UIThread.RunJobs();
            ItemsControl Rows(string grid) => win.GetVisualDescendants().OfType<PropertyGrid>().Single(g => g.Name == grid)
                .GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "RowsHost");
            int full = Rows("PropellantGrid").ItemCount, projectile = Rows("ProjectileGrid").ItemCount;
            main.Bnp1Model = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(full - 8, Rows("PropellantGrid").ItemCount);
            Assert.Equal(projectile - 2, Rows("ProjectileGrid").ItemCount);
            main.Bnp1Model = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(full, Rows("PropellantGrid").ItemCount);
            Assert.Equal(projectile, Rows("ProjectileGrid").ItemCount);
            win.Close();
        }
        finally { main.Dispose(); }
    }
}
