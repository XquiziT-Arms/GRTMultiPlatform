// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Media.Imaging;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's drawing image export picture: the cartridge + chamber CAD sheet on a
/// page of the config's size in mm at 300 dpi, as a PNG signed with the app's name; null when the page is under
/// 1 px or over 16384 px a side (RenderCaliber_CAD's limit) or the picture cannot be made.</summary>
public static class DrawingPicture
{
    public static byte[]? Png(Func<string, string?> column, UnitSet? units, ExportDrawingConfig c)
    {
        int w = DrawingExport.Px(c.WidthMm), h = DrawingExport.Px(c.HeightMm);
        if (!(c.WidthMm > 1 && c.HeightMm > 1) || !DrawingExport.PxOk(w) || !DrawingExport.PxOk(h)) return null;
        try
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize(w, h));
            using (var ctx = bitmap.CreateDrawingContext())
                CartridgeDrawingView.PaintExport(ctx, column, units, w, h, DrawingExport.PenPx(c.PenMm), c.Colors,
                    c.Effect3D && c.Colors, c.Shadow && c.Effect3D && c.Colors, c.Dimensioning, c.DimensionsTable);
            using var png = new MemoryStream();
            bitmap.Save(png, PngBitmapEncoderOptions.Default);
            return PictureFile.Signed(png.ToArray());
        }
        catch (Exception e) when (e is OutOfMemoryException or InvalidOperationException or ArgumentException)
        {
            return null;   // GRT: "The picture is too big or of invalid size."
        }
    }
}
