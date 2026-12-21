// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The cartridge drawing control: renders at any size, redraws on caliberfile changes.</summary>
public class CartridgeDrawingViewTests
{
    internal static LoadDocument Mauser()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[]
                 {
                     ("cipname", "8 x 57 IS"), ("L1", "46.2"), ("L2", "48.9"), ("L3", "57"), ("L6", "82"), ("R", "1.3"),
                     ("R1", "11.95"), ("E", "3.19"), ("E1", "10.5"), ("Emin", "0.9"), ("beta", "45"), ("P1", "11.94"),
                     ("P2", "10.95"), ("H1", "9.08"), ("H2", "9.08"), ("G1", "8.22"), ("f", "0.3"), ("M", "25"),
                     ("S", "62.01"), ("Pmax", "3900"),
                 })
            doc.SetVar("caliberfile", n, v);
        return doc;
    }

    static (Window, CartridgeDrawingView) Show(LoadDocument? doc, double w, double h, bool icon = true)
    {
        var view = new CartridgeDrawingView { Document = doc, ShowZoomIcon = icon };
        var win = new Window { Width = w, Height = h, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        return (win, view);
    }

    [SampleAvaloniaTheory]
    [InlineData(10, 10)]
    [InlineData(300, 400)]
    [InlineData(4000, 4000)]
    public void Render_TinyAndHuge_DoesNotThrow(double w, double h)
    {
        var (win, view) = Show(Mauser(), w, h);
        if (w < CartridgeDrawing.MinSize) Assert.Null(view.Picture);
        else Assert.NotEmpty(view.Picture!.Parts);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void NoDocument_ShowsTheMessage()
    {
        var (win, view) = Show(null, 300, 400);
        Assert.True(view.Picture!.NoCaliber);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void CaliberfileChange_AndUndo_Redraw()
    {
        var doc = Mauser();
        var (win, view) = Show(doc, 300, 400);
        doc.SetVar("caliberfile", "cipname", "7 x 64");
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        Assert.Equal("7 x 64", view.Picture!.Name);

        doc.Undo();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        Assert.Equal("8 x 57 IS", view.Picture!.Name);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void ValueChanged_FromWorkerThread_RedrawsOnUiThread()
    {
        var doc = Mauser();
        var (win, view) = Show(doc, 300, 400);
        Worker.Run(() => doc.SetVar("caliberfile", "cipname", "From a worker"));
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        Assert.Equal("From a worker", view.Picture!.Name);
        win.Close();
    }

    /// <summary>Whether a handler targeting the view is on the document's ValueChanged (the event's backing field).</summary>
    static bool Listens(LoadDocument doc, object target) =>
        (typeof(LoadDocument).GetField("ValueChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(doc) as Delegate)?.GetInvocationList().Any(d => ReferenceEquals(d.Target, target)) == true;

    [AvaloniaFact]
    public void Detached_StopsListening()
    {
        var doc = Mauser();
        var (win, view) = Show(doc, 300, 400);
        Assert.True(Listens(doc, view));
        win.Content = null;   // detached
        Dispatcher.UIThread.RunJobs();
        Assert.False(Listens(doc, view));
        win.Close();
    }

    [SampleAvaloniaFact]
    public void DocumentSwap_StopsListeningToTheOldDocument()
    {
        var doc1 = Mauser();
        var doc2 = Mauser();
        var (win, view) = Show(doc1, 300, 400);
        view.Document = doc2;
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        Assert.False(Listens(doc1, view));
        Assert.True(Listens(doc2, view));
        var before = view.Picture;
        doc1.SetVar("caliberfile", "cipname", "Old tab");
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        Assert.Same(before, view.Picture);
        doc2.SetVar("caliberfile", "cipname", "New tab");
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        Assert.Equal("New tab", view.Picture!.Name);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Flags_ReachTheLayout()
    {
        var (win, view) = Show(Mauser(), 300, 400);
        view.Dimensioning = false;
        view.ValuesTable = false;
        win.CaptureRenderedFrame();
        Assert.Empty(view.Picture!.Dimensions);
        Assert.Empty(view.Picture.Table);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Effects_PaintGrtsMarksOnlyWith3D()
    {
        var (win, view) = Show(Mauser(), 300, 400);
        Assert.Empty(view.Effects);
        var flatTop = view.Picture!.Parts[0].Top;
        view.Glow = true;
        win.CaptureRenderedFrame();
        Assert.Empty(view.Effects);   // Glow alone draws nothing
        view.Effect3D = true;
        win.CaptureRenderedFrame();
        Assert.Equal(flatTop + 10, view.Picture!.Parts[0].Top, 6);
        Assert.Contains(view.Effects, m => m.Kind == MarkKind.RoundRect);   // the case tubes' glow rings
        view.Glow = false;
        win.CaptureRenderedFrame();
        Assert.Equal(flatTop, view.Picture!.Parts[0].Top, 6);
        Assert.DoesNotContain(view.Effects, m => m.Kind == MarkKind.RoundRect);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Effects_FollowTheZoomedLayout_NoneWithoutACaliber()
    {
        var (win, view) = Show(Mauser(), 300, 400);
        view.Effect3D = true;
        view.Zoom = 2;
        win.CaptureRenderedFrame();
        var clip = view.Effects.First(m => m.Clip is not null).Clip!.Value;
        Assert.Equal(600, clip.W);   // the projectile clip spans the zoomed canvas
        Assert.Equal(view.ZoomedPicture!.Parts[0].Top - 10, clip.Y, 0);
        win.Close();

        (win, view) = Show(null, 300, 400);
        view.Effect3D = view.Glow = true;
        win.CaptureRenderedFrame();
        Assert.Empty(view.Effects);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Units_ReachTheTable()
    {
        var (win, view) = Show(Mauser(), 300, 400);
        Assert.Equal("8.22", view.Picture!.Table.Single(r => r.Label == "ØG1").Value);
        view.Units = UnitSet.Imperial;
        win.CaptureRenderedFrame();
        Assert.Equal("0.3236", view.Picture!.Table.Single(r => r.Label == "ØG1").Value);
        win.Close();
    }

    [Theory]
    [InlineData("CIP", "metric", "(CIP) Standard dimensions, all values in millimeters")]
    [InlineData("", "imperial", "Standard dimensions, all values in inches")]
    public void StandardLine_NamesTheTablesUnit(string standard, string system, string expected)
    {
        var units = system == "metric" ? UnitSet.Metric : UnitSet.Imperial;
        Assert.Equal(expected, CartridgeDrawingView.StandardLine(standard, units));
    }

    [SampleAvaloniaFact]
    public void ZoomIcon_Hit_OnlyWhenShown()
    {
        var (win, view) = Show(Mauser(), 300, 400);
        var icon = view.Picture!.ZoomIcon!.Value;
        Assert.True(view.IsOnZoomIcon(new Point(icon.X + 10, icon.Y + 10)));
        Assert.False(view.IsOnZoomIcon(new Point(10, 200)));
        view.ShowZoomIcon = false;
        win.CaptureRenderedFrame();
        Assert.False(view.IsOnZoomIcon(new Point(icon.X + 10, icon.Y + 10)));
        win.Close();
    }

    [AvaloniaFact]
    public async Task DocumentView_HasThePanel_OnTheTabsDocument()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var win = new Window { Width = 1600, Height = 1000, DataContext = vm, Content = new DocumentView { DataContext = vm.Selected } };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        var panel = win.GetVisualDescendants().OfType<CartridgeDrawingView>().Single();
        Assert.Same(vm.Selected!.Document, panel.Document);
        Assert.True(panel.ShowZoomIcon);
        vm.Dimensioning = false;
        vm.ValuesTable = false;
        vm.Effect3D = vm.Glow = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(panel.Dimensioning);
        Assert.False(panel.ValuesTable);
        Assert.True(panel.Effect3D);
        Assert.True(panel.Glow);
        vm.Dimensioning = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(panel.Dimensioning);
        Assert.Same(UnitSet.Metric, panel.Units);
        vm.Selected!.IsImperial = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Same(UnitSet.Imperial, panel.Units);
        win.Close();
    }

    [AvaloniaFact]
    public async Task LargeView_FollowsSelectedTab_ClosesWithLastTab()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var first = vm.Selected!;
        var main = new MainWindow(vm, null);
        main.Show();

        main.OpenCartridgeDrawing();
        var large = main.CartridgeDrawing!;
        main.OpenCartridgeDrawing();   // again: the same window
        Assert.Same(large, main.CartridgeDrawing);
        Assert.Same(first.Document, large.Document);
        Assert.True(large.View.Dimensioning);
        vm.ToggleDimensioningCommand.Execute(null);
        Assert.False(large.View.Dimensioning);
        vm.ToggleEffect3DCommand.Execute(null);
        vm.ToggleGlowCommand.Execute(null);
        Assert.True(large.View.Effect3D);
        Assert.True(large.View.Glow);

        vm.Selected!.IsImperial = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Same(UnitSet.Imperial, large.View.Units);

        await vm.NewCommand.ExecuteAsync(null);
        Assert.Same(vm.Selected!.Document, large.Document);

        await vm.CloseTabCommand.ExecuteAsync(vm.Tabs[1]);
        Assert.Same(first.Document, large.Document);
        await vm.CloseTabCommand.ExecuteAsync(vm.Tabs[0]);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(main.CartridgeDrawing);
        Assert.False(large.IsVisible);
        main.Close();
    }

    /// <summary>GRT's Drawing pane has Cartridge | Chamber tabs (ViewDrawingActive); the Chamber tab shows the
    /// RenderCaliber_Chamber panel with the cartridge tab's zoom icon, and the large view follows (GRT's zoom window
    /// mode 1, the chamber's CAD drawing).</summary>
    [SampleAvaloniaFact]
    public async Task DrawingTabs_PickTheChamberPanel_AndTheLargeViewFollows()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var main = new MainWindow(vm, null) { Width = 1600, Height = 1000 };
        main.Show();
        var doc = Mauser();
        foreach (var n in new[] { "cipname", "L1", "L2", "L3", "L6", "R", "R1", "E", "E1", "Emin", "beta", "P1", "P2",
                     "H1", "H2", "G1", "f", "M", "S", "Pmax" })
            vm.Selected!.Document.SetVar("caliberfile", n, doc.GetVar("caliberfile", n)!);
        Dispatcher.UIThread.RunJobs();
        var tabs = main.GetVisualDescendants().OfType<TabStrip>().Single(t => t.Name == "DrawingTabs");
        var panel = main.GetVisualDescendants().OfType<CartridgeDrawingView>().Single();
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Equal(DrawingKind.Cartridge, panel.Kind);

        tabs.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, vm.DrawingActive);
        Assert.Equal(DrawingKind.ChamberPanel, panel.Kind);
        main.CaptureRenderedFrame();
        Assert.NotNull(panel.Picture?.ZoomIcon);   // the cartridge tab's icon

        main.OpenCartridgeDrawing();
        var large = main.CartridgeDrawing!;
        Assert.Equal(DrawingKind.Chamber, large.View.Kind);
        Assert.Equal(Strings.Format("Drawing_ChamberWindowTitle", "8 x 57 IS"), large.Title);
        vm.DrawingActive = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Equal(DrawingKind.Cartridge, large.View.Kind);
        Assert.Equal(Strings.Format("Drawing_WindowTitle", "8 x 57 IS"), large.Title);
        large.Close();
        main.Close();
    }

    [SampleAvaloniaFact]
    public async Task PanelZoomIcon_Click_OpensTheLargeView()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var main = new MainWindow(vm, null) { Width = 1600, Height = 1000 };
        main.Show();
        vm.Selected!.Document.SetVar("caliberfile", "cipname", "8 x 57 IS");   // a new document has no caliber, hence no icon
        Dispatcher.UIThread.RunJobs();
        main.CaptureRenderedFrame();
        var panel = main.GetVisualDescendants().OfType<CartridgeDrawingView>().Single();
        var icon = panel.Picture!.ZoomIcon!.Value;
        var at = panel.TranslatePoint(new Point(icon.X + 10, icon.Y + 10), main)!.Value;
        main.MouseDown(at, MouseButton.Left);
        main.MouseUp(at, MouseButton.Left);
        Assert.NotNull(main.CartridgeDrawing);
        main.CartridgeDrawing!.Close();
        main.Close();
    }
    /// <summary>The panel takes the free space under the grid (not a fixed 300 px), so at the default window size
    /// the whole values table fits (final review Important 2).</summary>
    [SampleAvaloniaFact]
    public async Task Panel_GetsTheFreeSpaceUnderTheGrid()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(Path.GetTempPath(), "no-such-grt.db"));
        using var vm = new MainWindowViewModel(ws, db, TestUserDb.Unused(), new FakeDialogs(), a => a());
        await vm.NewCommand.ExecuteAsync(null);
        var main = new MainWindow(vm, null) { Width = 1600, Height = 1000 };
        main.Show();
        var doc = Mauser();
        foreach (var n in new[] { "cipname", "L1", "L2", "L3", "L6", "R", "R1", "E", "E1", "Emin", "beta", "P1", "P2",
                     "H1", "H2", "G1", "f", "M", "S", "Pmax" })
            vm.Selected!.Document.SetVar("caliberfile", n, doc.GetVar("caliberfile", n)!);
        Dispatcher.UIThread.RunJobs();
        main.CaptureRenderedFrame();
        var panel = main.GetVisualDescendants().OfType<CartridgeDrawingView>().Single();
        Assert.True(panel.Bounds.Height > 380, $"panel {panel.Bounds.Height} px");
        var p = panel.Picture!;
        Assert.Equal(p.Table, p.VisibleTable);
        main.Close();
    }

    /// <summary>The painter lays out with its own font measure: the table is cut with a "…" row inside a short
    /// panel, and the title room ends before the table.</summary>
    [SampleAvaloniaFact]
    public void ShortPanel_TableCutWithAnEllipsis_MeasuredWithTheFont()
    {
        var (win, view) = Show(Mauser(), 300, 200);
        var p = view.Picture!;
        Assert.Equal(CartridgeDrawingView.MeasureText("Pmax", CartridgeDrawing.SmallTextSize).Height + 2, p.TableRowHeight);
        Assert.Equal("…", p.VisibleTable[^1].Label);
        var box = p.TableBox!.Value;
        Assert.True(box.Y + box.H <= view.Bounds.Height - CartridgeDrawing.Margin);
        Assert.True(CartridgeDrawing.Margin + 10 + p.StandardWidth <= box.X - 4);
        win.Close();
    }

    /// <summary>The large view at high zoom: only the cartridge and its dimensions zoom and pan; the title, the values
    /// table and the zoom icon stay where they are at zoom 1.</summary>
    [SampleAvaloniaFact]
    public void Zoomed_TitleTableAndIconStay_PartsZoomAndPan()
    {
        var (win, view) = Show(Mauser(), 600, 500);
        var flat = view.Picture!;
        Assert.Same(flat, view.ZoomedPicture);
        view.Zoom = 5;
        view.Scroll = new Point(700, 900);
        win.CaptureRenderedFrame();
        var p = view.Picture!;
        Assert.Equal(flat.TableBox, p.TableBox);
        Assert.Equal(flat.VisibleTable, p.VisibleTable);
        Assert.Equal(flat.NameWidth, p.NameWidth);
        Assert.Equal(flat.StandardWidth, p.StandardWidth);
        Assert.Equal(flat.ZoomIcon, p.ZoomIcon);
        var z = view.ZoomedPicture!;
        Assert.NotSame(p, z);
        Assert.True(z.Scale > 4 * flat.Scale, $"scale {z.Scale} vs {flat.Scale}");
        var icon = p.ZoomIcon!.Value;
        Assert.True(view.IsOnZoomIcon(new Point(icon.X + 10, icon.Y + 10)));   // the icon is hit where it is drawn
        win.Close();
    }
}
