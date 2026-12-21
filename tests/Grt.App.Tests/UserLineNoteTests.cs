// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Kolbe powders list's Note can be typed on a User line, with and without the
/// Edit database password.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class UserLineNoteTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("grt-test-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    static readonly PowderName H4350 = new("Hodgdon", "H4350");
    static readonly IReadOnlyList<(PowderName, double)> Db = [(H4350, 3800)];

    string TableFile => Path.Combine(_dir, Bnp1BaseTable.FileName);

    Bnp1PowderStore Store()
    {
        var store = Bnp1PowderStore.Load(Path.Combine(_dir, "bnp1-powders.json"));
        store.BaseTable = Bnp1BaseTable.Load(TableFile);   // never the user's real folder
        return store;
    }

    static Bnp1PowdersViewModel List(Bnp1PowderStore store, DbEditMode? edit = null, FakeDialogs? dialogs = null) =>
        new(() => Db, store, dialogs ?? new FakeDialogs()) { DbPowders = () => Db, Edit = edit };

    static Bnp1Entry Line(string name) =>
        new(Bnp1Base.Double, 0.6, "fitted", "a.grtload", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)) { Name = name, HeatLoss = 1, Covolume = true };

    static Bnp1PowderRowViewModel Own(Bnp1PowdersViewModel vm, string name) => vm.AllRows.Single(r => r.IsOwn && r.LineText == name);
    static Bnp1PowderRowViewModel Default(Bnp1PowdersViewModel vm) => vm.AllRows.Single(r => r.IsDefault);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]   // Kolbe-only password
    public void AUserLinesNote_IsTyped_WithAndWithoutThePassword(bool on, bool kolbeOnly)
    {
        var store = Store();
        var line = store.SetLine(H4350, Line("Krieger-1"));
        store.SetLine(H4350, Line("Other"));
        var edit = new DbEditMode();
        if (on) edit.On = true;
        if (kolbeOnly) edit.KolbeOnly = true;
        var vm = List(store, edit);
        Assert.True(Own(vm, "Krieger-1").CanEditNote);
        Assert.Equal(on || kolbeOnly, Default(vm).CanEditNote);
        Assert.Equal("Extruded type", Own(vm, "Krieger-1").NoteText);   // the powder's until the user writes one

        Own(vm, "Krieger-1").NoteText = " lot 7, 21 °C ";
        Assert.Null(vm.Error);
        Assert.Equal("lot 7, 21 °C", Own(vm, "Krieger-1").NoteText);
        Assert.Equal(("Extruded type", "Extruded type"), (Own(vm, "Other").NoteText, Default(vm).NoteText));
        Assert.False(File.Exists(TableFile));   // the Kolbe defaults are untouched
        var saved = Store().Lines(H4350).Single(l => l.Id == line.Id);
        Assert.NotNull(saved.NameDate);
        Assert.Equal(line with { Note = "lot 7, 21 °C", NameDate = saved.NameDate }, saved);   // Ba, date and calibration kept
        vm.Detach();
    }

    [Fact]
    public void TheNote_StaysWhenTheLineChanges_AndEmptyingItBringsThePowdersBack()
    {
        var store = Store();
        store.SetLine(H4350, Line("Krieger-1"));
        var vm = List(store);
        Own(vm, "Krieger-1").NoteText = "";   // nothing of the user's to drop: shown again, nothing saved
        Assert.Equal("Extruded type", Own(vm, "Krieger-1").NoteText);
        Assert.Null(store.Lines(H4350)[0].NameDate);

        Own(vm, "Krieger-1").NoteText = "lot 7";
        Own(vm, "Krieger-1").BaText = "0.7";
        Own(vm, "Krieger-1").BaseIndex = 0;
        Own(vm, "Krieger-1").LineText = "Krieger-2";
        Assert.Equal("lot 7", Own(vm, "Krieger-2").NoteText);
        Assert.Equal("lot 7", Assert.Single(store.Lines(H4350)).Note);

        Own(vm, "Krieger-2").NoteText = "";
        Assert.Equal("Extruded type", Own(vm, "Krieger-2").NoteText);
        Assert.Null(Assert.Single(Store().Lines(H4350)).Note);
        vm.Detach();
    }

    [Fact]
    public void TheImportList_ShowsTheNote()
    {
        var store = Store();
        store.SetLine(H4350, Line("Krieger-1"));
        var row = new ImportUserLineRow(Assert.Single(Bnp1UserLinesFile.Changes([new(H4350, Line("Krieger-1") with { Note = "lot 7" })], store)));
        Assert.EndsWith(", lot 7", row.Value);
        Assert.DoesNotContain("lot 7", row.Change);
    }

    [AvaloniaFact]
    public void TheWindow_HasANoteBoxOnAUserLine_AndEnterSavesIt()
    {
        var store = Store();
        store.SetLine(H4350, Line("Krieger-1"));
        var vm = List(store, new DbEditMode());
        var w = new Bnp1PowdersWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var list = w.FindControl<ListBox>("List")!;
            TextBox Box(Bnp1PowderRowViewModel row) =>
                ((Control)list.ContainerFromItem(row)!).GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "NoteBox");
            Assert.False(Box(Default(vm)).IsVisible);   // locked without the password
            var box = Box(Own(vm, "Krieger-1"));
            Assert.True(box.IsVisible);
            box.Focus();
            box.Text = "lot 7";
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = box });
            Assert.Equal("lot 7", Assert.Single(store.Lines(H4350)).Note);
        }
        finally { w.Close(); vm.Detach(); }
    }
}
