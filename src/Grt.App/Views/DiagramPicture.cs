// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's ExportResultsPicture: the results diagram drawn off-screen at a
/// given pixel size, as a PNG. "Complete" is the summary (propellant graph in its corner) above the curves; the
/// light preset is Default, the dark one DefaultDark, the colors we show on screen.</summary>
public static class DiagramPicture
{
    /// <exception cref="IOException">a size past the dialog's limits, or a surface Skia can't make (the export shows
    /// it as GRT's "picture is too big" error rather than crash)</exception>
    public static byte[] Png(DocumentViewModel doc, DiagramOutput output, int width, int height, bool light,
        bool propellantGraph = true)
    {
        if (!ExportDiagramViewModel.SizeOk(width, height)) throw new IOException(Strings.Get("ExpDrw_Failed"));
        var content = Content(doc, output, light, propellantGraph);
        var bg = light ? ChartPainter.Light.FigureBg : ChartPainter.Dark.FigureBg;
        var surface = new Border { Background = new SolidColorBrush(Avalonia.Media.Color.Parse(bg.ToHex())), Child = content };
        // the host window is never shown, so the theme's text colour never reaches it: text without its own colour
        // (result-line parts, neutral summary rows) would come out black, unreadable on the dark picture
        surface[!Avalonia.Controls.Documents.TextElement.ForegroundProperty] =
            new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GrtText");
        var host = new Window
        {
            RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark,
            DataContext = doc,
            Content = surface,
        };
        host.Resources["GrtFontSize"] = AppLook.ExportFontSize * ViewLook.Current.Sizes.Gui;
        // the picture's own colors, whatever preset the app shows
        if (light)
            foreach (var (key, colour) in AppLook.LightColours()) host.Resources[key] = new SolidColorBrush(colour);
        else
            foreach (var (key, brush) in AppLook.DarkBrushes()) host.Resources[key] = brush;
        try
        {
            var size = new Size(width, height);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
            bitmap.Render(surface);
            using var png = new MemoryStream();
            bitmap.Save(png, PngBitmapEncoderOptions.Default);
            return PngText.With(png.ToArray(), "Software", BuildInfo.WindowTitle);
        }
        catch (Exception e) when (e is InvalidOperationException or OutOfMemoryException or ArgumentException)
        {
            throw new IOException(Strings.Get("ExpDrw_Failed"), e);
        }
        finally
        {
            host.Content = null;   // the chart stops listening to the document
            host.Close();          // frees the hidden native window
        }
    }

    /// <summary>What the picture draws.</summary>
    internal static Control Content(DocumentViewModel doc, DiagramOutput output, bool light, bool propellantGraph = true) =>
        output switch
        {
            DiagramOutput.PropellantOnly => new PropellantChartView { Document = doc.Document, Print = light },
            DiagramOutput.DiagramOnly => doc.HasModelLabel ? Labelled(doc.ModelLabel, light) : Chart(light),
            _ => Complete(light, propellantGraph),
        };

    static ChartView Chart(bool light) => new() { Print = light, ShowToolbar = false };

    /// <summary>"Diagram only" of a BNP1 result: the chart with the model's name above it (a GRT chart stays the chart
    /// alone), so a posted picture says which model drew it.</summary>
    static Grid Labelled(string modelLabel, bool light)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var label = new TextBlock { Name = "ModelLabel", Text = modelLabel, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 4) };
        label[!TextBlock.ForegroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("GrtText");
        grid.Children.Add(label);
        var chart = Chart(light);
        Grid.SetRow(chart, 1);
        grid.Children.Add(chart);
        return grid;
    }

    static Grid Complete(bool light, bool propellantGraph)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(new DiagramHeaderView { Print = light, ShowPropellantGraph = propellantGraph, Margin = new Thickness(8, 6) });
        var chart = Chart(light);
        Grid.SetRow(chart, 1);
        grid.Children.Add(chart);
        return grid;
    }
}
