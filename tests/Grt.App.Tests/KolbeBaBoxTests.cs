// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Kolbe Ba box works on the load's own Ba, which the .grtload keeps, and says
/// when your powders hold another one.</summary>
public sealed class KolbeBaBoxTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static readonly PowderName N170Key = new("Vihtavuori", "N170");

    static LoadDocument N170()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[]
                 {
                     ("mname", "Vihtavuori"), ("pname", "N170"), ("Ba", "0.43"), ("a0", "0.4"), ("a1", "0"),
                     ("z1", "0.5"), ("z2", "0.8"), ("tcc", "0"), ("tch", "0"), ("Qex", "3800"),
                 })
            doc.Set("propellant", n, v);
        doc.MarkSaved(Path.Combine(Path.GetTempPath(), "n170.grtload"));
        return doc;
    }

    Bnp1PowderStore Store(string folder = "a") => Bnp1PowderStore.Load(Path.Combine(_dir, folder, "bnp1-powders.json"));

    static Bnp1PowderViewModel Panel(LoadDocument doc, Bnp1PowderStore store)
    {
        var p = new Bnp1PowderViewModel(doc, () => store) { IsVisible = true };
        p.Refresh();
        return p;
    }

    static double PerAt(double perBar) => Bnp1Book.FromBookBa(perBar);

    [Fact]
    public void TypingABa_SetsTheLoadsOwn_Undoable_AndLeavesTheListAlone()
    {
        var doc = N170();
        var store = Store();
        var panel = Panel(doc, store);
        Assert.False(doc.Changed);
        panel.BaText = "0.5";
        Assert.False(panel.IsInvalid);
        Assert.True(doc.Changed);
        Assert.True(doc.CanUndo);
        Assert.Equal(PerAt(0.5), Bnp1LoadBa.Read(doc.Snapshot())!.Ba, 15);
        Assert.Equal("user", Bnp1LoadBa.Read(doc.Snapshot())!.Source);
        Assert.Null(store.Saved(Bnp1PowderStore.KeyOf(N170Key)));   // new loads start on the default
        Assert.Equal(Strings.Get("Bnp1_UsedOwn"), panel.UsedText);
        Assert.Equal("(this load's)", panel.SourceNote);
        Assert.Equal(Strings.Get("Bnp1_LoadBaTip") + "\n" + Strings.Get("Bnp1_BaClearVihtavuoriTip"), panel.Tip);   // and what emptying goes back to
        Assert.False(panel.HasDiffers);

        doc.Undo();
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));
    }

    [Fact]
    public void EmptyingTheBox_DropsTheLoadsBaAndYourPowders_BackToTheStartingValue()
    {
        var doc = N170();
        var store = Store();
        var panel = Panel(doc, store);
        var starting = panel.BaText;
        panel.BaText = "0.5";
        panel.BaText = "";
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));
        Assert.Null(store.Saved(Bnp1PowderStore.KeyOf(N170Key)));
        Assert.Equal(starting, panel.BaText);
        Assert.Equal(Strings.Get("Label_Bnp1SourceVihtavuori"), panel.SourceNote);
    }

    [Fact]
    public void KeptFromAFit_LabelSaysThisLoadsFitted()
    {
        var doc = N170();
        var store = Store();
        Bnp1LoadBa.Set(doc, new Bnp1Entry(Bnp1Base.Double, PerAt(0.41), "fitted", "test", DateTime.UtcNow));
        var panel = Panel(doc, store);
        Assert.Equal("(this load's, fitted)", panel.SourceNote);
        Assert.Equal("0.41", panel.BaText);
    }

    [Fact]
    public void ALineChangedSince_NoteAndUseButton_TakeItsBaInOneUndoStep()
    {
        var doc = N170();
        var store = Store();
        var line = store.SetLine(N170Key, new Bnp1Entry(Bnp1Base.Single, PerAt(0.458), "user", null, DateTime.UtcNow) { Name = "Krieger" });
        Bnp1LoadBa.Set(doc, line);
        doc.MarkSaved(Path.Combine(Path.GetTempPath(), "n170.grtload"));
        var panel = Panel(doc, store);
        Assert.Equal("Krieger", panel.UsedText);
        Assert.False(panel.HasDiffers);

        // re-fitted in Powder calibration since: the load keeps its own, the panel says so
        store.SetLine(N170Key, line with { Ba = PerAt(0.462), Source = "fitted", FittedFrom = "test" });
        panel.Refresh();
        Assert.Equal("0.458", panel.BaText);
        Assert.True(panel.HasDiffers);
        Assert.Contains("0.458", panel.DiffersNote);
        Assert.Contains("0.462", panel.DiffersNote);
        Assert.Contains("Krieger", panel.DiffersNote);
        Assert.Equal("Use 0.462", panel.UseStoreText);
        Assert.False(doc.Changed);

        panel.UseStoreBaCommand.Execute(null);
        Assert.Equal("0.462", panel.BaText);
        Assert.False(panel.HasDiffers);
        Assert.Equal("(this load's, fitted)", panel.SourceNote);
        Assert.True(doc.Changed);
        doc.Undo();
        Assert.Equal(PerAt(0.458), Bnp1LoadBa.Read(doc.Snapshot())!.Ba, 15);
    }

    [Fact]
    public void AnotherUsersFolder_WithNoEntry_ShowsTheLoadsBa_WithoutANote()
    {
        var doc = N170();
        var mine = Store("mine");
        Bnp1LoadBa.Set(doc, mine.SetLine(N170Key, new Bnp1Entry(Bnp1Base.Single, PerAt(0.45), "user", null, DateTime.UtcNow) { Name = "Krieger" }));
        var panel = Panel(doc, Store("theirs"));
        Assert.Equal("0.45", panel.BaText);
        Assert.Equal("(this load's)", panel.SourceNote);
        Assert.Equal("Krieger", panel.UsedText);   // the name travels with the load
        Assert.False(panel.HasDiffers);
    }

    [Fact]
    public void LockedLoad_TypingChangesNothing()
    {
        var doc = N170();
        var store = Store();
        var panel = Panel(doc, store);
        doc.Locked = true;
        panel.BaText = "0.5";
        Assert.Null(Bnp1LoadBa.Read(doc.Snapshot()));
        Assert.False(doc.Changed);
        Assert.Null(store.Saved(Bnp1PowderStore.KeyOf(N170Key)));
        Assert.NotEqual("0.5", panel.BaText);
    }
}
