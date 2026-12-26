// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's Edit Projectile has an Edit.. assistant on Construction / Material, the UBCS
/// chart: a click on a list entry puts its letter or digit in that box, OK writes the code.</summary>
public sealed class UbcsTests
{
    static UserEntry Bullet(string ubcs = "") =>
        DbEntry.Blank("projectile").With("mname", "Hornady").With("pname", "ELD-M 26177").With("gUBCS", ubcs);

    static FieldViewModel Ubcs(EntryEditorViewModel vm) => vm.Fields.Single(f => f.Def.Name == "gUBCS");

    [Fact]
    public void EditProjectile_EditButton_PicksWriteTheCode_OnOk()
    {
        var d = new FakeDialogs
        {
            UbcsPicks = c =>
            {
                c.Pick(1, 'H'); c.Pick(2, '2'); c.Pick(3, 'B'); c.Pick(4, '1'); c.Pick(5, 'B');
                c.Pick(6, '2'); c.Pick(7, 'C'); c.Pick(8, '4'); c.Pick(9, 'N'); c.Pick(10, '3');
            },
        };
        var vm = new EntryEditorViewModel("projectile", Bullet(), () => UnitSet.Metric, "t", dialogs: d);
        var field = Ubcs(vm);
        Assert.True(field.HasEdit);
        Assert.True(field.HasInfoWindow);
        Assert.Equal(2, field.InputSpan);   // the box runs on into the unit column, up to the narrow pencil
        field.Edit!.Execute(null);
        Assert.Equal("Hornady ELD-M 26177", Assert.Single(d.UbcsCharts).Name);
        Assert.Equal("H2B1B-2C4N3", field.Text);
        Assert.Equal("H2B1B-2C4N3", vm.Result().Get("gUBCS"));
    }

    [Fact]
    public void EditProjectile_Cancel_KeepsTheCode()
    {
        var d = new FakeDialogs { UbcsOk = false, UbcsPicks = c => c.Pick(1, 'M') };
        var vm = new EntryEditorViewModel("projectile", Bullet("H2B1B-2C4N3"), () => UnitSet.Metric, "t", dialogs: d);
        Ubcs(vm).Edit!.Execute(null);
        Assert.Equal("H2B1B-2C4N3", Ubcs(vm).Text);
        Assert.Equal("M2B1B-2C4N3", d.UbcsCharts[0].Code);   // the chart opened on the stored code
    }

    [Fact]
    public void EditProjectile_OkWithoutPicks_KeepsTypedText()
    {
        // Construction / Material is free text; an untouched OK must not turn "Polymer tip, bonded" into a code
        var vm = new EntryEditorViewModel("projectile", Bullet("Polymer tip, bonded"), () => UnitSet.Metric, "t", dialogs: new FakeDialogs());
        Ubcs(vm).Edit!.Execute(null);
        Assert.Equal("Polymer tip, bonded", Ubcs(vm).Text);
    }

    [Fact]
    public void Chart_StartsFromTheCode_MarksPicks_AndClears()
    {
        var c = new UbcsViewModel("x", "H2B1B-2C4N3");
        Assert.Equal("H2B1B-2C4N3", c.Code);
        Assert.Equal("Hunting", c.Attributes[0].Choices.Single(x => x.IsPicked).Name);
        c.Pick(1, 'T');
        Assert.Equal("T2B1B-2C4N3", c.Code);
        Assert.Equal("Target shooting", c.Attributes[0].Choices.Single(x => x.IsPicked).Name);
        c.ClearCommand.Execute(null);
        Assert.Equal("", c.Code);
        Assert.All(c.Attributes.SelectMany(a => a.Choices), x => Assert.False(x.IsPicked));
        Assert.Equal([1, 3, 5, 6, 8, 10], c.UpperRow.Select(a => a.Position));
        Assert.Equal([2, 4, 7, 9], c.LowerRow.Select(a => a.Position));
    }

    [Fact]
    public void EditorWithoutDialogs_HasNoEditButton()
    {
        var vm = new EntryEditorViewModel("projectile", Bullet(), () => UnitSet.Metric, "t");
        Assert.False(Ubcs(vm).HasEdit);
        Assert.Equal(2, Ubcs(vm).InputSpan);
    }

    [AvaloniaFact]
    public void Window_ClickingAnEntry_PutsItsCodeInTheBox()
    {
        var c = new UbcsViewModel("Hornady ELD-M 26177", "");
        var w = new UbcsWindow { DataContext = c };
        w.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Hornady ELD-M 26177", w.FindControl<TextBlock>("NameText")!.Text);
            var entries = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("choice")).ToList();
            Assert.Equal(Grt.Core.Ubcs.Attributes.Sum(a => a.Choices.Count), entries.Count);
            var boattail = entries.Single(b => b.DataContext is UbcsChoiceViewModel { Name: "Boat tail (BT)" });
            boattail.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("????B-?????", c.Code);
            Assert.Contains("picked", boattail.Classes);
            Assert.Contains(w.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "B" && t.FontWeight == Avalonia.Media.FontWeight.Bold);
        }
        finally { w.Close(); }
    }

    /// <summary>The six lists of the top row ran past the window's right edge: every list is whole at the window's own
    /// size, at every View ▸ Text size.</summary>
    [AvaloniaTheory]
    [InlineData(0.8)]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(2.0)]
    public void Window_EveryList_IsInsideTheWindow(double textSize)
    {
        var before = ViewLook.Current.Sizes;
        ViewLook.Current.Sizes = new ViewSizes(textSize, 1, 1);
        var w = new UbcsWindow { DataContext = new UbcsViewModel("Hornady ELD-M 26177", "") };
        try
        {
            w.Show();
            Dispatcher.UIThread.RunJobs();
            var lists = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("list")).ToList();
            Assert.Equal(Grt.Core.Ubcs.Count, lists.Count);
            // a window too big for its screen scrolls (ScreenFit); its content is then what the lists must be inside
            var frame = w.Content is ScrollViewer s ? (Control)s.Content! : w;
            Assert.All(lists, l =>
            {
                var left = l.TranslatePoint(default, frame)!.Value.X;
                Assert.True(left >= 0 && left + l.Bounds.Width <= frame.Bounds.Width,
                    $"{((UbcsAttributeViewModel)l.DataContext!).Name}: {left}..{left + l.Bounds.Width} of {frame.Bounds.Width}");
            });
        }
        finally { w.Close(); ViewLook.Current.Sizes = before; }
    }
}
