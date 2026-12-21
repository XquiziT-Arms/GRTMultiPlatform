// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Measurement ▸ Chrono vs Sim..: modeless, opened by Dialogs.ShowChronoVsSim. The chart on top, the table
/// below, the summary under it.</summary>
public partial class ChronoVsSimWindow : Window
{
    public ChronoVsSimWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        CanResize = true;   // Drag it bigger until every column and row shows; Save keeps that size
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Save to Pictures/Files: the chart, table and summary as drawn, at the
    /// screen's scaling but at least <see cref="MinPictureScale"/>. The picture is the window's size when everything fits, else its full size: what is
    /// scrolled out of view is saved too.</summary>
    void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ChronoVsSimViewModel vm) vm.Save(PicturePng(vm.LightPicture));
    }

    /// <summary>The picture as a PNG. <paramref name="light"/>: drawn on white with dark text and the
    /// light Default preset's chart colors, whatever the screen shows, so it prints with little toner; the window
    /// goes back to its own look right after.</summary>
    internal byte[] PicturePng(bool light = false)
    {
        if (!light) return Render();
        var paper = AppLook.LightColours().ToDictionary(c => c.Key, c => c.Colour);
        var chart = Chart;
        PictureTheme.RequestedThemeVariant = ThemeVariant.Light;
        using var bg = Picture.SetValue(Border.BackgroundProperty, new SolidColorBrush(paper["GrtWindowBg"]), BindingPriority.Animation);
        using var fg = Picture.SetValue(TextElement.ForegroundProperty, new SolidColorBrush(paper["GrtText"]), BindingPriority.Animation);
        chart.Print = true;
        try
        {
            Picture.UpdateLayout();
            return Render();
        }
        finally
        {
            chart.Print = false;
            PictureTheme.RequestedThemeVariant = null;
        }
    }

    /// <summary>The picture is drawn at least this many pixels per screen pixel, so on a 100 % screen
    /// it isn't 96 dpi and coarse when printed across a page.</summary>
    internal const double MinPictureScale = 2;

    byte[] Render()
    {
        var scale = Math.Max(MinPictureScale, RenderScaling > 0 ? RenderScaling : 1);
        var size = new PixelSize(Math.Max(1, (int)Math.Ceiling(Picture.Bounds.Width * scale)),
            Math.Max(1, (int)Math.Ceiling(Picture.Bounds.Height * scale)));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(Picture);
        using var png = new MemoryStream();
        bitmap.Save(png, PngBitmapEncoderOptions.Default);
        return png.ToArray();
    }
}
