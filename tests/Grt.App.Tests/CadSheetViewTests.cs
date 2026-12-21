// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The large drawing window as GRT's CAD sheet: frame, title
/// block, the drawing and the values table zoom and pan together; a navigator shows the visible part when zoomed.</summary>
public class CadSheetViewTests
{
    static LoadDocument Mauser()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[]
                 {
                     ("cipname", "8 x 57 IS"), ("standard", "CIP"), ("ciptype", "Rifle rimless"), ("L1", "46.2"),
                     ("L2", "48.9"), ("L3", "57"), ("L6", "82"), ("R1", "11.95"), ("E1", "10.5"), ("P1", "11.94"),
                     ("P2", "10.95"), ("H1", "9.08"), ("H2", "9.08"), ("G1", "8.22"), ("S", "62.01"), ("Pmax", "3900"),
                     ("c_F", "7.89"), ("c_Z", "8.2"), ("c_G", "3"), ("c_G1", "8.22"), ("c_s_", "1"), ("c_h_", "0.5"),
                     ("c_H2", "9.12"), ("c_H1", "9.12"), ("c_L3", "57.1"), ("c_L2", "49"), ("c_P2", "11"),
                     ("c_alpha", "40"), ("c_L1", "46.3"), ("c_P1", "12"), ("c_R1", "12"),
                 })
            doc.SetVar("caliberfile", n, v);
        return doc;
    }

    static (Window, CartridgeDrawingView) Show(LoadDocument? doc, DrawingKind kind = DrawingKind.Cartridge)
    {
        var view = new CartridgeDrawingView { Document = doc, Sheet = true, Kind = kind };
        var win = new Window { Width = 600, Height = 800, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        return (win, view);
    }

    [SampleAvaloniaFact]
    public void CartridgeChamber_IsAlwaysTheSheet_BothDrawingsBothTables_LabelsFromBoth()
    {
        var view = new CartridgeDrawingView { Document = Mauser(), Kind = DrawingKind.CartridgeChamber };
        var win = new Window { Width = 900, Height = 600, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        var s = view.SheetPicture!;
        Assert.NotEmpty(s.Drawing.Parts);
        Assert.NotNull(s.Chamber.Geometry);
        Assert.Equal(Strings.Get("Cad_CartridgeTitle"), s.Table.Texts[0].Text);
        Assert.Equal(Strings.Get("Cad_ChamberTitle"), s.ChamberTable.Texts[0].Text);
        Assert.Contains(view.Labels, l => l.Column == "L3");
        Assert.Contains(view.Labels, l => l.Column == "c_L3");
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Sheet_LaysOutTheCadSheet_WithTheDrawingAndTable()
    {
        var (win, view) = Show(Mauser());
        var s = view.SheetPicture!;
        Assert.Equal(new Box(7, 7, 585, 785), s.Sheet);
        Assert.NotEmpty(s.Drawing.Parts);
        Assert.Same(s.Drawing, view.ZoomedPicture);
        Assert.Equal(Strings.Get("Cad_CartridgeTitle"), s.Table.Texts[0].Text);
        Assert.Contains(s.Header.Texts, t => t.Text == Strings.Get("Cad_Scale"));
        Assert.Contains(s.Header.Texts, t => t.Text == CadSheet.Brand);
        Assert.Null(view.Navigator);   // nothing to navigate at zoom 1
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Sheet_Chamber_HasTheChamberTable()
    {
        var (win, view) = Show(Mauser(), DrawingKind.Chamber);
        var s = view.SheetPicture!;
        Assert.NotNull(s.Drawing.Geometry);
        Assert.Equal(Strings.Get("Cad_ChamberTitle"), s.Table.Texts[0].Text);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Sheet_ZoomsAsAWhole_AndLabelsFollowTheDrawingScale()
    {
        var (win, view) = Show(Mauser());
        var flat = view.SheetPicture!;
        view.Zoom = 2;
        view.Scroll = new Point(100, 200);
        win.CaptureRenderedFrame();
        var z = view.SheetPicture!;
        Assert.Equal(1.6, z.A12, 6);   // the sheet is laid out at 1200 × 1600: max(1, 1600 / 1000)
        Assert.True(z.Sheet.W > 2 * flat.Sheet.W - 20);
        // a label is hit where it is painted: area origin + a12 · drawing point − scroll
        var d = z.Drawing.Dimensions[0];
        var box = d.LabelBox(CartridgeDrawingView.MeasureText);
        var label = view.Labels.First(l => l.Column == d.Column);
        Assert.Equal(z.DrawingOrigin.X + z.A12 * box.X - 100, label.Box.X, 0);
        Assert.Equal(z.DrawingOrigin.Y + z.A12 * box.Y - 200, label.Box.Y, 0);
        win.Close();
    }

    [AvaloniaFact]
    public void Navigator_ShowsTheVisiblePart_WhenZoomed()
    {
        var (win, view) = Show(Mauser());
        view.Zoom = 2;
        view.Scroll = new Point(300, 400);
        win.CaptureRenderedFrame();
        var (area, draft) = view.Navigator!.Value;
        Assert.Equal(new Rect(600 - 10 - 60, 10, 60, 80), area);
        Assert.Equal(new Rect(area.X + 15, 10 + 20, 30, 40), draft);   // scroll / zoom / 10, size / zoom / 10
        win.Close();
    }

    [SampleAvaloniaFact]
    public void NoCaliber_ShowsTheEmptySheet()
    {
        var (win, view) = Show(null);
        Assert.True(view.SheetPicture!.NoCaliber);
        Assert.NotEmpty(view.SheetPicture.Frame.Texts);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Window_IsASheet_AndTheNavigatorDragPans()
    {
        var w = new CartridgeDrawingWindow { Width = 600, Height = 800 };
        w.Document = Mauser();
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.View.Sheet);
        w.MouseWheel(new Point(300, 400), new Vector(0, 1));
        w.MouseWheel(new Point(300, 400), new Vector(0, 1));
        w.CaptureRenderedFrame();
        var (_, draft) = w.View.Navigator!.Value;
        var from = draft.Center;
        w.MouseDown(from, MouseButton.Left);
        w.MouseMove(from + new Point(5, 5));
        w.MouseUp(from + new Point(5, 5), MouseButton.Left);
        w.CaptureRenderedFrame();
        var (_, moved) = w.View.Navigator!.Value;
        Assert.InRange(moved.X, draft.X + 4, draft.X + 6);   // GRT's whole-pixel rects
        Assert.InRange(moved.Y, draft.Y + 4, draft.Y + 6);
        w.Close();
    }

    /// <summary>GRT's EventMouseDown returns false for a press in mzarea outside mzdraft: nothing moves, and the
    /// press does not start a pan either.</summary>
    [SampleAvaloniaFact]
    public void Window_NavigatorPressOutsideTheVisiblePart_DoesNothing()
    {
        var w = new CartridgeDrawingWindow { Width = 600, Height = 800 };
        w.Document = Mauser();
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.MouseWheel(new Point(300, 400), new Vector(0, 1));
        w.MouseWheel(new Point(300, 400), new Vector(0, 1));
        w.CaptureRenderedFrame();
        var (area, draft) = w.View.Navigator!.Value;
        var at = area.TopLeft + new Point(1, 1);
        Assert.False(draft.Contains(at));
        var scroll = w.View.Scroll;
        w.MouseDown(at, MouseButton.Left);
        w.MouseMove(at + new Point(-40, 30));
        w.MouseUp(at + new Point(-40, 30), MouseButton.Left);
        w.CaptureRenderedFrame();
        Assert.Equal(scroll, w.View.Scroll);
        w.Close();
    }
}
