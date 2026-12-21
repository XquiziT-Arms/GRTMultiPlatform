// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The drawing control's chamber mode and the field↔drawing link.</summary>
public class ChamberDrawingViewTests
{
    static LoadDocument Mauser(bool chamber = true)
    {
        var doc = LoadDocument.CreateEmpty();
        var cols = new List<(string, string)>
        {
            ("cipname", "8 x 57 IS"), ("L1", "46.2"), ("L2", "48.9"), ("L3", "57"), ("L6", "82"), ("R1", "11.95"),
            ("P1", "11.94"), ("P2", "10.95"), ("H1", "9.08"), ("H2", "9.08"), ("G1", "8.22"), ("S", "62.01"),
        };
        if (chamber)
            cols.AddRange([
                ("c_F", "7.89"), ("c_Z", "8.2"), ("c_G", "3"), ("c_G1", "8.22"), ("c_s_", "1"), ("c_h_", "0.5"),
                ("c_H2", "9.12"), ("c_H1", "9.12"), ("c_L3", "57.1"), ("c_L2", "49"), ("c_P2", "11"), ("c_alpha", "40"),
                ("c_L1", "46.3"), ("c_P1", "12"), ("c_R1", "12"), ("c_r1max", "0.5"),
            ]);
        foreach (var (n, v) in cols) doc.SetVar("caliberfile", n, v);
        return doc;
    }

    static (Window, CartridgeDrawingView) Show(LoadDocument doc, DrawingKind kind = DrawingKind.Chamber)
    {
        var view = new CartridgeDrawingView { Document = doc, Kind = kind };
        var win = new Window { Width = 700, Height = 800, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        return (win, view);
    }

    static Rect LabelOf(CartridgeDrawingView v, string column) => v.Labels.First(l => l.Column == column).Box;

    static Rect AreaOf(CartridgeDrawingView v, string column) => v.Labels.First(l => l.Column == column).Area;

    static Point Centre(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    [SampleAvaloniaFact]
    public void ChamberMode_DrawsTheChamberAndItsDimensions()
    {
        var (win, view) = Show(Mauser());
        var p = view.Picture!;
        Assert.NotNull(p.Geometry);
        Assert.Empty(p.Parts);
        Assert.Contains(p.Dimensions, d => d.Column == "c_L3");
        Assert.Contains(view.Labels, l => l.Column == "c_r1max");
        win.Close();
    }

    // GRT's RenderCaliber_Chamber: the panel layout, title and values table with Pmax
    [SampleAvaloniaFact]
    public void ChamberPanelMode_DrawsThePanel_WithTheTableAndHittableDimensions()
    {
        var doc = Mauser();
        doc.SetVar("caliberfile", "Pmax", "4400");
        var (win, view) = Show(doc, DrawingKind.ChamberPanel);
        var p = view.Picture!;
        Assert.NotNull(p.Geometry);
        Assert.True(p.Title);
        Assert.Contains(p.Table, r => r.Label == "Pmax");
        Assert.Contains(p.Table, r => r.Label == "L3");
        Assert.NotNull(p.TableBox);
        Assert.Contains(view.Labels, l => l.Column == "c_L3");
        Assert.Equal(Strings.Get("Cd_TabChamber"), CartridgeDrawingView.TitleLine2(DrawingKind.ChamberPanel, "CIP", null));
        Assert.Equal(CartridgeDrawingView.StandardLine("CIP", null), CartridgeDrawingView.TitleLine2(DrawingKind.Cartridge, "CIP", null));
        win.Close();
    }

    [SampleAvaloniaFact]
    public void ChamberMode_WithoutChamberValues_HasNoGeometry()
    {
        var (win, view) = Show(Mauser(chamber: false));
        Assert.False(view.Picture!.NoCaliber);
        Assert.Null(view.Picture.Geometry);
        Assert.Empty(view.Labels);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Hover_FramesTheAreaDashed_AndNothingClearsIt()
    {
        var (win, view) = Show(Mauser());
        var box = AreaOf(view, "c_L3");
        win.MouseMove(Centre(box));
        win.CaptureRenderedFrame();
        Assert.Equal("c_L3", view.HoverColumn);
        var f = Assert.Single(view.LinkFrames);
        Assert.True(f.Dashed);
        Assert.Equal(box.Inflate(2), f.Rect);   // (x − 2, y − 2, w + 4, h + 4) about the Area
        win.MouseMove(new Point(2, 790));
        win.CaptureRenderedFrame();
        Assert.Null(view.HoverColumn);
        Assert.Empty(view.LinkFrames);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Hover_FirstHitWins()
    {
        var (win, view) = Show(Mauser());
        var first = view.Labels[0];
        Assert.Equal(first.Column, view.DimensionAt(Centre(first.Box)));
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Click_RaisesTheColumn()
    {
        var (win, view) = Show(Mauser());
        string? clicked = null;
        view.DimensionClicked += (_, c) => clicked = c;
        var at = Centre(LabelOf(view, "c_H2"));
        win.MouseDown(at, MouseButton.Left);
        win.MouseUp(at, MouseButton.Left);
        Assert.Equal("c_H2", clicked);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void SelectedColumn_FramesItsDimension_r1maxToo()
    {
        var (win, view) = Show(Mauser());
        view.SelectedColumn = "c_r1max";   // GRT's trailing-space quirk misses this one; we frame it
        Dispatcher.UIThread.RunJobs();
        win.CaptureRenderedFrame();
        var box = AreaOf(view, "c_r1max");
        Assert.Equal([(box, false), (box.Inflate(1), false)], view.LinkFrames.Select(f => (f.Rect, f.Dashed)));
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Area_IsTheLabelStripAcrossTheWholeLength()
    {
        var (win, view) = Show(Mauser());
        var box = LabelOf(view, "c_L3");
        var area = AreaOf(view, "c_L3");
        Assert.True(area.Contains(box));
        Assert.Equal((box.X - 2, box.Width + 4), (area.X, area.Width));
        Assert.True(area.Height > 5 * box.Height);
        // the strip away from every label still hovers L3 (labels first, then Areas)
        var at = new Point(box.X + box.Width / 2, area.Bottom - 3);
        Assert.DoesNotContain(view.Labels, l => l.Box.Contains(at));
        win.MouseMove(at);
        Assert.Equal("c_L3", view.HoverColumn);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void Angle_IsDrawn_HoveredAndClicked()
    {
        var (win, view) = Show(Mauser());
        Assert.Contains(view.Picture!.Dimensions, d => d.Column == "c_alpha" && d.Style == 9);
        string? clicked = null;
        view.DimensionClicked += (_, c) => clicked = c;
        var at = Centre(LabelOf(view, "c_alpha"));
        win.MouseMove(at);
        Assert.Equal("c_alpha", view.HoverColumn);
        win.MouseDown(at, MouseButton.Left);
        win.MouseUp(at, MouseButton.Left);
        Assert.Equal("c_alpha", clicked);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void CartridgeMode_LinksByColumnToo()
    {
        var (win, view) = Show(Mauser(), DrawingKind.Cartridge);
        Assert.Null(view.Picture!.Geometry);
        Assert.NotEmpty(view.Picture.Parts);
        win.MouseMove(Centre(LabelOf(view, "L3")));
        Assert.Equal("L3", view.HoverColumn);
        win.Close();
    }
}
