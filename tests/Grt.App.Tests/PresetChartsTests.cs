// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.PluginHost;
using SkiaSharp;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

/// <summary>Every drawn chart follows View ▸ Colors, Appearance's preset and View ▸ Text and Toolbar size's diagram
/// text, as the results diagram does; pixels read from the rendered frame.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class PresetChartsTests : IDisposable
{
    public void Dispose()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
    }

    static SKColor Pixel(Window w, double x, double y)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = w.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        using var bmp = SKBitmap.Decode(stream.ToArray());
        return bmp.GetPixel((int)x, (int)y);
    }

    static SKColor Hex(PresetColours c, string key) => SKColor.Parse(c.Hex(key));

    static Window Show(Control content, double w = 520, double h = 370)
    {
        var win = new Window { Width = w, Height = h, Content = content };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        return win;
    }

    static PresetColours User(params (string Key, string Hex)[] values) => PresetColours.Of(new ColorPreset(9, "Mine",
        false, false, false, values.Select(v => new KeyValuePair<string, string>(v.Key, v.Hex)).ToList()));

    /// <summary>The burn rate chart was always dark; it now draws Default's shades and listbox, and redraws when the
    /// preset changes while it is open.</summary>
    [SampleAvaloniaFact]
    public void BurnRateChart_FollowsThePreset_WhileOpen()
    {
        ViewLook.Current.Colours = PresetColours.Default;
        var vm = new BurnRateChartViewModel(BurnRateChartViewModelTests.Props, new BurnRatePrefs { HideNote = true, ByMaker = true }, new FakeDialogs());
        var w = new BurnRateChartWindow { DataContext = vm };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var rows = w.FindControl<BurnRateChartView>("Rows")!;
        Point At(int row, double x) => rows.TranslatePoint(new Point(x, (row + 0.5) * rows.RowHeight), w)!.Value;
        Assert.Equal(Hex(PresetColours.Default, "color_burnchart_fast"), Pixel(w, At(0, 3).X, At(0, 3).Y));
        Assert.Equal(Hex(PresetColours.Default, "color_listbox_bg"), Pixel(w, At(0, rows.ValueWidth + 3).X, At(0, 3).Y));
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        Assert.Equal(Hex(PresetColours.DefaultDark, "color_burnchart_fast"), Pixel(w, At(0, 3).X, At(0, 3).Y));
        w.Close();
    }

    [AvaloniaFact]
    public void BurnRateChart_RowsGrowWithTheGuiText_NotTheDiagrams()
    {
        var view = new BurnRateChartView();
        var standard = view.RowHeight;
        var was = ViewLook.Current.Sizes;
        try
        {
            ViewLook.Current.Sizes = new ViewSizes(1, 1.5, 1);   // An on-screen list, not a diagram
            Assert.Equal(standard, view.RowHeight);
            ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
            Assert.True(view.RowHeight > standard * 1.3, $"{view.RowHeight} vs {standard}");
            Assert.True(view.ValueWidth > 0);
        }
        finally { ViewLook.Current.Sizes = was; }
    }

    [SampleAvaloniaFact]
    public void MeasurementChart_FollowsThePreset()
    {
        var chart = new MeasurementChart
        {
            Picture = new("t", [new(0, 0.0026, [new("", 800, 3000, ""), new("", 820, 3200, "")])],
                ChartMode.VP, -1, UnitCatalog.MetrePerSecond, UnitCatalog.Bar, UnitCatalog.Gram),
        };
        var w = Show(chart);
        Assert.Equal(Hex(PresetColours.DefaultDark, "color_diagram_bg"), Pixel(w, 2, 2));
        ViewLook.Current.Colours = PresetColours.Default;
        Assert.Equal(Hex(PresetColours.Default, "color_diagram_bg"), Pixel(w, 2, 2));
        var plot = MeasurementChartLayout.Of(chart.Picture!, chart.Bounds.Size).Plot;
        Assert.Equal(Hex(PresetColours.Default, "color_diagram_bg_graph"), Pixel(w, plot.Left + 3, plot.Bottom - 3));
        // the chart export's colours are the preset's too
        Assert.Equal(PresetColours.Default.Hex("color_diagram_pressure"),
            (string?)System.Text.Json.Nodes.JsonNode.Parse(chart.ChartData())!["pcolor"]);
        w.Close();
    }

    [SampleAvaloniaFact]
    public void PropellantChart_FollowsThePreset_AndTheDiagramText()
    {
        var doc = LoadDocument.CreateEmpty();
        foreach (var (n, v) in new[] { ("mname", "Hodgdon"), ("pname", "H4831SC"), ("Ba", "0.4372495"), ("a0", "0.4014"),
                     ("a1", "0"), ("z1", "0.5063"), ("z2", "0.8091"), ("tcc", "0"), ("tch", "0") })
            doc.Set("propellant", n, v);
        var view = new PropellantChartView { Document = doc };
        var w = Show(view, 400, 300);
        Pixel(w, 0, 0);
        var f = view.Picture!.Frame!.Value;
        var standardText = view.Picture.Texts.Max(t => t.Box.H);
        ViewLook.Current.Colours = User(("color_diagram_bg_graph", "#123456"));
        Assert.Equal(SKColor.Parse("#123456"), Pixel(w, f.X + 3, f.Y + 3));
        ViewLook.Current.Sizes = new ViewSizes(1, 1.5, 1);
        Pixel(w, 0, 0);
        Assert.True(view.Picture!.Texts.Max(t => t.Box.H) > standardText * 1.3);
        view.Print = true;   // paper is always Default
        Assert.Equal(Hex(PresetColours.Default, "color_diagram_bg_graph"), Pixel(w, f.X + 3, f.Y + 3));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void CartridgeDrawing_FollowsThePreset()
    {
        var w = Show(new CartridgeDrawingView(), 300, 400);
        Assert.Equal(Hex(PresetColours.DefaultDark, "color_drawing_bg"), Pixel(w, 5, 5));
        ViewLook.Current.Colours = PresetColours.Default;
        Assert.Equal(Hex(PresetColours.Default, "color_drawing_bg"), Pixel(w, 5, 5));
        w.Close();
    }

    [SampleAvaloniaFact]
    public void TrackDiagram_FollowsThePreset()
    {
        var view = new TrackDiagram
        {
            Picture = new TrackDiagramPicture([[new(0, 800, 0), new(10, 790, 10)]], 0, UnitCatalog.MetrePerSecond, "V20", "meter"),
        };
        var w = Show(view);
        Assert.Equal(Hex(PresetColours.DefaultDark, "color_diagram_bg_diagram"), Pixel(w, 2, 2));
        ViewLook.Current.Colours = PresetColours.Default;
        Assert.Equal(Hex(PresetColours.Default, "color_diagram_bg_diagram"), Pixel(w, 2, 2));
        w.Close();
    }
}
