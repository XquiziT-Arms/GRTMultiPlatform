// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The propellant pane showed Gordon's Isentropic exponent k (four decimals, from its database) and
/// Pressure exponent (blank, standard 1) beside Kolbe's rows, which read as if Kolbe's model ran with them. Kolbe's model
/// takes γ from the base (1.24 / 1.22, the book's two decimals) and n 0.9. The Kolbe rows now show that γ and n, and with
/// Compare on, Gordon's powder constants say they are Gordon's model's only.</summary>
public sealed class PropellantPaneKolbeTests : IDisposable
{
    readonly List<IDisposable> _own = [];
    readonly ReloadingDb _noDb = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
    public void Dispose() { foreach (var o in _own) o.Dispose(); _noDb.Dispose(); }

    DocumentViewModel Tab(double qex)
    {
        var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        _own.Add(ws);
        var doc = ws.New();
        doc.Set("propellant", "mname", "Maker");
        doc.Set("propellant", "pname", "Powder");
        doc.SetNumber("propellant", "Qex", qex, "kJ/kg");
        var main = new MainWindowViewModel(ws, _noDb, TestUserDb.Unused(), new FakeDialogs(), a => a());
        _own.Add(main);
        return main.Tabs.Single(t => t.Document == doc);
    }

    static FieldViewModel Field(DocumentViewModel vm, string section, string name) =>
        vm.Groups.SelectMany(g => g.Fields).Single(f => f.Def.Section == section && f.Def.Name == name);

    [Fact]
    public void KolbeRows_ShowTheGammaAndN_KolbesModelRunsWith()
    {
        var single = Tab(3500).Bnp1Panel;
        Assert.Equal(0, single.BaseIndex);
        Assert.Equal("1.24 / 0.9", single.GasText);
        Assert.Equal(1.24, Bnp1Model.K(Bnp1Base.Single));
        Assert.Equal(0.9, Bnp1Model.DefaultPressureExponent);
        var dbl = Tab(4500).Bnp1Panel;
        Assert.Equal(1, dbl.BaseIndex);
        Assert.Equal("1.22 / 0.9", dbl.GasText);
        Assert.Contains("1.24", single.GasTip);
        Assert.Contains("1.22", single.GasTip);
        Assert.Contains("0.9", single.GasTip);
        Assert.Equal("Kolbe γ / n", single.GasLabel);
    }

    [Fact]
    public void GordonsPowderConstants_SayTheyAreGordonsOnly_WhileCompareShowsThemBesideKolbe()
    {
        var vm = Tab(3500);
        var k = Field(vm, "propellant", "k");
        var pn = Field(vm, "propellant", "pn");
        Assert.Null(k.Tip);   // Gordon's model alone: as before
        Assert.Null(pn.Tip);
        vm.Bnp1Mode = true;
        vm.CompareGrt = true;
        Assert.Contains(k, vm.PropellantShownRows);
        Assert.Equal(Strings.Get("Field_GordonModelOnly"), k.Tip);
        Assert.Equal(Strings.Get("Field_GordonModelOnly"), pn.Tip);
        Assert.False(k.IsMuted);   // Compare still runs Gordon's model with them
        vm.CompareGrt = false;   // Kolbe alone: the rows are left out (as before), no note
        Assert.DoesNotContain(k, vm.PropellantShownRows);
        Assert.Null(k.Tip);
        vm.Bnp1Mode = false;
        Assert.Null(k.Tip);
        Assert.Null(pn.Tip);
    }
}
