// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The tracking diagram's hover survives a change to a series it can't draw.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class TrackDiagramHoverTests
{
    static TrackDiagramPicture Pic(double time) =>
        new([[new(0, 800, 0), new(time, 790, 10)]], 0, UnitCatalog.MetrePerSecond, "V20", "meter");

    [AvaloniaFact]
    public void Hovering_ThenShowingASeriesWithANaNTime_DrawsWithoutTheHover()
    {
        var view = new TrackDiagram { Picture = Pic(10) };
        var w = new Window { Width = 520, Height = 370, Content = view };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.MouseMove(new Point(260, 185));
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(view.Hover);
        view.Picture = Pic(double.NaN);   // same shots and points, but nothing drawable
        Dispatcher.UIThread.RunJobs();
        using (w.CaptureRenderedFrame()) { }
        Assert.Null(view.Hover);
        w.Close();
    }

    static TrackDiagramPicture Shots(double v0, double v1, int highlight) =>
        new([
            [new(0, v0, 0), new(4, v0 - 5, 3), new(8, v0 - 10, 6)],
            [new(0, v1, 0), new(4, v1 - 5, 3), new(8, v1 - 10, 6)],
        ], highlight, UnitCatalog.MetrePerSecond, "V20", "meter");

    static (Window, TrackDiagram) Show(TrackDiagramPicture p, double width)
    {
        var view = new TrackDiagram { Picture = p };
        var w = new Window { Width = width, Height = 370, Content = view };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (w, view);
    }

    static byte[] Pixels(Window w)
    {
        using var frame = w.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    /// <summary>The diagram keeps its layouts between pointer moves; after a new picture or a new size
    /// it hovers and draws exactly as a diagram shown afresh with that picture at that size.</summary>
    [AvaloniaFact]
    public void KeptLayouts_FollowANewPictureAndSize()
    {
        var at = new Point(300, 120);
        void Same(Window w, TrackDiagram view, TrackDiagramPicture p, double width)
        {
            w.MouseMove(at);
            Dispatcher.UIThread.RunJobs();
            var (fw, fresh) = Show(p, width);
            fw.MouseMove(at);
            Dispatcher.UIThread.RunJobs();
            try
            {
                Assert.Equal(fresh.Hover, view.Hover);
                Assert.Equal(Pixels(fw), Pixels(w));
            }
            finally { fw.Close(); }
        }

        var first = Shots(800, 700, 0);
        var (w, view) = Show(first, 520);
        try
        {
            Same(w, view, first, 520);
            Assert.NotNull(view.Hover);
            w.MouseMove(new Point(300, 330));   // over the other shot, then back
            Dispatcher.UIThread.RunJobs();
            Same(w, view, first, 520);

            var moved = Shots(900, 650, 1);   // other velocities, the other shot highlighted
            view.Picture = moved;
            Dispatcher.UIThread.RunJobs();
            Same(w, view, moved, 520);

            w.Width = 700;
            Dispatcher.UIThread.RunJobs();
            Same(w, view, moved, 700);
        }
        finally { w.Close(); }
    }
}
