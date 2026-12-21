// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

public class LeakageDrawingTests
{
    static (Window Win, LeakageDrawing View) Show(LeakagePicture? picture)
    {
        var view = new LeakageDrawing { Picture = picture };
        var win = new Window { Width = 800, Height = 160, Content = view };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        return (win, view);
    }

    [SampleAvaloniaFact]
    public void Load031_Draws_AndAPressOnAnOpeningRaisesItsIndex()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        var vm = new LeakageViewModel(ws.Open(Samples.Load("031 leak gap and round hole")), UnitCatalog.Millimetre,
            UnitCatalog.SquareMillimetre, new FakeDialogs());
        var (win, view) = Show(vm.Picture);
        Assert.NotNull(win.CaptureRenderedFrame());
        var lay = view.CurrentLayout!;
        Assert.Equal([0, 1], lay.Openings.Select(o => o.Index));
        var hits = new List<int>();
        view.LeakClicked += hits.Add;
        void Press(Point local)
        {
            var p = view.TranslatePoint(local, win)!.Value;
            win.MouseDown(p, MouseButton.Left);
            win.MouseUp(p, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        Press(lay.Openings[1].Shape.Center);                                 // B's hole
        Press(lay.Openings[0].Label.Center);                                 // A's label
        Press(new Point(view.Bounds.Width - 5, view.Bounds.Height - 5));     // empty space
        Assert.Equal([1, 0], hits);
        win.Close();
    }

    /// <summary>The labels are as wide as drawn (not 7 px a character) and follow View ▸ Diagram size.</summary>
    [AvaloniaFact]
    public void Labels_AreMeasured_AndFollowTheDiagramSize()
    {
        var picture = new LeakagePicture(0.008, 0.6, 0.04, [new LeakShape(Leak.Gap, "A", 0.3, 0.001, 0, false)], -1, UnitCatalog.Millimetre);
        var (win, view) = Show(picture);
        var label = view.CurrentLayout!.Openings[0];
        Assert.Equal(PresetBrushes.Label(label.Text, Brushes.Black, 12).Width, label.Label.Width, 3);
        Assert.NotEqual(label.Text.Length * LeakageLayout.CharWidth, label.Label.Width, 3);
        var was = ViewLook.Current.Sizes;
        try
        {
            ViewLook.Current.Sizes = was with { Diagram = 2 };
            var big = view.CurrentLayout!.Openings[0];
            Assert.Equal(PresetBrushes.Label(label.Text, Brushes.Black, 24).Width, big.Label.Width, 3);
            Assert.Equal(2 * LeakageLayout.RowHeight, big.Label.Height, 3);
        }
        finally { ViewLook.Current.Sizes = was; }
        win.Close();
    }

    [AvaloniaFact]
    public void AsksForTheHeightOfAllItsLabelRows()
    {
        // ten holes 1 mm apart: one label row each, far taller than the 160 px window
        var leaks = Enumerable.Range(0, 10).Select(i => new LeakShape(Leak.HoleRound, $"H{i}", 0.57 + i * 0.001, 0.002, 0, false)).ToList();
        var (win, view) = Show(new LeakagePicture(0.008, 0.6, 0.04, leaks, -1, UnitCatalog.Millimetre));
        var lay = view.CurrentLayout!;
        Assert.Equal(9, lay.Openings.Max(o => o.Row));
        Assert.True(lay.Height > 160);
        view.Measure(new Size(view.Bounds.Width, double.PositiveInfinity));   // as the window's ScrollViewer does
        Assert.Equal(lay.Height, view.DesiredSize.Height, 6);
        win.Close();
    }

    [SampleAvaloniaFact]
    public void NoCaliber_DrawsTheNotice_AndPressesDoNothing()
    {
        var (win, view) = Show(new LeakagePicture(0, 0.6, 0, [new LeakShape(0, "A", 0.3, 0.001, 0, true)], 0, UnitCatalog.Millimetre));
        Assert.NotNull(win.CaptureRenderedFrame());
        var hits = new List<int>();
        view.LeakClicked += hits.Add;
        var p = view.TranslatePoint(new Point(400, 36), win)!.Value;
        win.MouseDown(p, MouseButton.Left);
        win.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(hits);
        win.Close();
    }
}
