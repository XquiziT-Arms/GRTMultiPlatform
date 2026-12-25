// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

[Collection("IconSet")]   // drawn in the app-wide ViewLook colours
public class MeasurementChartViewTests
{
    static Shot S(double ms, double bar = 0) => new("", ms, bar, "");

    static (Window, MeasurementChart) Show(int focus = -1)
    {
        var chart = new MeasurementChart
        {
            Picture = new("t", [new(0, 0.0026, [S(800, 3000), S(820, 3200)]), new(1, 0.0027, [S(830), S(850)])],
                ChartMode.VP, focus, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram),
        };
        var w = new Window { Content = chart, Width = 520, Height = 370 };
        w.Show();
        return (w, chart);
    }

    static byte[] Pixels(Window w)
    {
        using var frame = w.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    static Point FirstMarker(MeasurementChart chart) =>
        MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size).Markers[0].At;

    [SampleAvaloniaFact]
    public void HoveringACluster_DrawsItsInfoBox_LeavingRemovesIt()
    {
        var (w, chart) = Show();
        var plain = Pixels(w);
        w.MouseMove(FirstMarker(chart));
        Assert.NotEqual(plain, Pixels(w));
        w.MouseMove(new Point(260, 5));   // the title strip: no cluster
        Assert.Equal(plain, Pixels(w));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void HoveredMarker_FramesItsValueInTheBoxAtThePlotsTopLeft()
    {
        var (w, chart) = Show();
        Pixels(w);   // lay the window out first
        var l = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size);
        var bounds = l.Clusters[0].Bounds;
        var between = Enumerable.Range(1, (int)bounds.Height - 1).Select(dy => new Point(bounds.Center.X, bounds.Top + dy))
            .First(at => l.MarkerAt(at) == null);
        w.MouseMove(between);   // the charge's cluster, on no marker
        var cluster = Pixels(w);
        using (var bmp = SkiaSharp.SKBitmap.Decode(cluster))
            Assert.Equal(SkiaSharp.SKColor.Parse(PresetColours.DefaultDark.Hex("color_diagram_mousetip_bg")),
                bmp.GetPixel((int)l.Plot.Left + 10, (int)l.Plot.Top + 10));
        w.MouseMove(l.Markers[0].At);   // same charge, now on a shot
        var first = Pixels(w);
        Assert.NotEqual(cluster, first);
        w.MouseMove(l.Markers.First(m => m.Charge == 0 && m.Shot == 1).At);
        Assert.NotEqual(first, Pixels(w));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void ClickPinsTheInfoBox_ClickElsewhereUnpins()
    {
        var (w, chart) = Show();
        var plain = Pixels(w);
        var at = FirstMarker(chart);
        w.MouseDown(at, MouseButton.Left);
        w.MouseUp(at, MouseButton.Left);
        w.MouseMove(new Point(260, 5));
        var pinned = Pixels(w);
        Assert.NotEqual(plain, pinned);
        w.MouseDown(new Point(260, 5), MouseButton.Left);
        w.MouseUp(new Point(260, 5), MouseButton.Left);
        Assert.Equal(plain, Pixels(w));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void Wheel_ZoomsBoth_ShiftOnlyY_CtrlOnlyX_KeptAcrossPictures()
    {
        var (w, chart) = Show();
        var mid = new Point(260, 180);
        w.MouseWheel(mid, new Vector(0, 1));
        Assert.Equal(new ChartZoom(1.25, 1.25), chart.Zoom);
        w.MouseWheel(mid, new Vector(0, 1), RawInputModifiers.Shift);
        Assert.Equal(1.25, chart.Zoom.X, 9);
        Assert.Equal(1.5625, chart.Zoom.Y, 9);
        w.MouseWheel(mid, new Vector(0, -1), RawInputModifiers.Control);
        Assert.Equal(1, chart.Zoom.X, 9);
        chart.Picture = chart.Picture! with { Focus = 0 };
        Assert.Equal(1.5625, chart.Zoom.Y, 9);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void Drag_PansOnlyWhenZoomed()
    {
        var (w, chart) = Show();
        var mid = new Point(260, 180);
        Drag(w, mid, mid + new Vector(-40, 0));
        Assert.Equal(ChartZoom.None, chart.Zoom);
        w.MouseWheel(mid, new Vector(0, 3));
        var before = chart.Zoom.CentreX;
        Drag(w, mid, mid + new Vector(-40, 0));
        Assert.True(chart.Zoom.CentreX > before);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void PressingAnArrow_ScrollsThatWay()
    {
        var (w, chart) = Show();
        w.MouseWheel(new Point(260, 180), new Vector(0, 3), RawInputModifiers.Control);
        var l = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size, chart.Zoom);
        var right = l.Arrows.Single(a => a.Side == 'R').At.Center;
        var before = chart.Zoom.CentreX;
        w.MouseDown(right, MouseButton.Left);
        w.MouseUp(right, MouseButton.Left);
        Assert.True(chart.Zoom.CentreX > before);
        w.Close();
    }

    /// <summary>A held arrow's auto-repeat stops when the chart leaves the window (its tab or document replaced).</summary>
    [SampleAvaloniaFact]
    public async Task HeldArrow_StopsRepeatingWhenTheChartIsRemoved()
    {
        var (w, chart) = Show();
        w.MouseWheel(new Point(260, 180), new Vector(0, 3), RawInputModifiers.Control);
        var l = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size, chart.Zoom);
        w.MouseDown(l.Arrows.Single(a => a.Side == 'R').At.Center, MouseButton.Left);
        w.Content = null;
        var removed = chart.Zoom;
        await Task.Delay(700);   // past the 333 ms first repeat
        Assert.Equal(removed, chart.Zoom);
        w.Close();
    }

    /// <summary>A second press on an arrow (no release between) replaces the first repeat: after the release nothing
    /// keeps scrolling.</summary>
    [SampleAvaloniaFact]
    public async Task SecondArrowPress_LeavesNoRepeatRunningAfterTheRelease()
    {
        var (w, chart) = Show();
        w.MouseWheel(new Point(260, 180), new Vector(0, 3), RawInputModifiers.Control);
        var l = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size, chart.Zoom);
        var right = l.Arrows.Single(a => a.Side == 'R').At.Center;
        w.MouseDown(right, MouseButton.Left);
        w.MouseDown(right, MouseButton.Left);
        w.MouseUp(right, MouseButton.Left);
        var released = chart.Zoom;
        await Task.Delay(700);   // past the 333 ms first repeat
        Assert.Equal(released, chart.Zoom);
        w.Close();
    }

    [AvaloniaTheory]
    [InlineData("png", new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [InlineData("jpg", new byte[] { 0xFF, 0xD8, 0xFF })]
    [InlineData("JPEG", new byte[] { 0xFF, 0xD8, 0xFF })]
    public void SavePicture_PngOrJpegByTheExtension(string ext, byte[] magic)
    {
        var (w, chart) = Show();
        var path = Path.Combine(Path.GetTempPath(), $"grt-chart-{Guid.NewGuid():N}.{ext}");
        try
        {
            chart.SavePicture(path);
            Assert.Equal(magic, File.ReadAllBytes(path).Take(magic.Length).ToArray());
        }
        finally
        {
            File.Delete(path);
            w.Close();
        }
    }

    /// <summary>The exported picture is the chart alone: a pinned and a hovered info box (and the readout) stay on
    /// screen but are left out of the file.</summary>
    [SampleAvaloniaFact]
    public void SavePicture_LeavesOutTheInfoBoxes_KeepsThemOnScreen()
    {
        var (w, chart) = Show();
        var path = Path.Combine(Path.GetTempPath(), $"grt-chart-{Guid.NewGuid():N}.png");
        try
        {
            Pixels(w);   // lay the window out first
            chart.SavePicture(path);
            var plain = File.ReadAllBytes(path);
            var at = FirstMarker(chart);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            var shown = Pixels(w);
            chart.SavePicture(path);
            Assert.Equal(plain, File.ReadAllBytes(path));
            Assert.Equal(shown, Pixels(w));
        }
        finally
        {
            File.Delete(path);
            w.Close();
        }
    }

    /// <summary>The PNG says which program made it (a tEXt "Software" chunk right after IHDR) and still decodes.</summary>
    [AvaloniaFact]
    public void SavePicture_PngNamesTheSoftware()
    {
        var (w, chart) = Show();
        var path = Path.Combine(Path.GetTempPath(), $"grt-chart-{Guid.NewGuid():N}.png");
        try
        {
            chart.SavePicture(path);
            var png = File.ReadAllBytes(path);
            Assert.Equal("tEXt", System.Text.Encoding.ASCII.GetString(png, 37, 4));
            int len = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
            Assert.Equal("Software\0GRTMultiPlatform " + BuildInfo.Text, System.Text.Encoding.Latin1.GetString(png, 41, len));
            Assert.Equal(PngText.Crc(png.AsSpan(37, 4 + len)), System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(41 + len)));
            using var bmp = SkiaSharp.SKBitmap.Decode(png);
            Assert.Equal((int)chart.Bounds.Width, bmp.Width);
        }
        finally
        {
            File.Delete(path);
            w.Close();
        }
    }

    [Fact]
    public void PngCrc_IsCrc32() => Assert.Equal(0xCBF43926u, PngText.Crc("123456789"u8));

    [SampleAvaloniaFact]
    public void ChargeView_DrawsTheShotLine_AndTheAveragesBox()
    {
        var (w, chart) = Show(focus: 0);
        using var bmp = SkiaSharp.SKBitmap.Decode(Pixels(w));
        var l = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size);
        var background = SkiaSharp.SKColor.Parse(PresetColours.DefaultDark.Hex("color_diagram_bg_graph"));
        var line = l.ShotLines[0].Points;
        var mid = (line[0] + line[1]) / 2;
        Assert.NotEqual(background, bmp.GetPixel((int)mid.X, (int)mid.Y));
        var label = l.AverageLabels[0].At;
        Assert.NotEqual(background, bmp.GetPixel((int)label.X, (int)label.Y - 6));   // inside the box, above the line
        w.Close();
    }

    static void Drag(Window w, Point from, Point to)
    {
        w.MouseDown(from, MouseButton.Left);
        w.MouseMove(to, RawInputModifiers.LeftMouseButton);
        w.MouseUp(to, MouseButton.Left);
    }

    [SampleAvaloniaFact]
    public void DrawnDark_InDefaultDarksDiagramColours()
    {
        var (w, chart) = Show();
        using var bmp = SkiaSharp.SKBitmap.Decode(Pixels(w));
        var plot = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size).Plot;
        Assert.Equal(SkiaSharp.SKColor.Parse(PresetColours.DefaultDark.Hex("color_diagram_bg")), bmp.GetPixel(2, 2));
        Assert.Equal(SkiaSharp.SKColor.Parse(PresetColours.DefaultDark.Hex("color_diagram_bg_graph")),
            bmp.GetPixel((int)plot.Left + 3, (int)plot.Bottom - 3));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void ChargeView_ReadoutFollowsThePointer()
    {
        var (w, _) = Show(focus: 1);
        var plain = Pixels(w);
        w.MouseMove(new Point(200, 150));
        Assert.NotEqual(plain, Pixels(w));
        w.Close();
    }
}
