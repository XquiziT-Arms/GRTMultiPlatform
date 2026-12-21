// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using SkiaSharp;

namespace Grt.App.Views;

/// <summary>Writes a picture the way the save dialog's type says: JPEG (quality 90; GRT's drawing export 100) for
/// .jpg/.jpe/.jpeg, TIFF at 300 dpi for .tif/.tiff (GRT's drawing export matches only "tiff"; ours takes .tif too),
/// else PNG signed with the app's name. A picture that can't be decoded throws <see cref="IOException"/> with
/// ExpDrw_Failed, which the save paths already show.</summary>
public static class PictureFile
{
    public static void Write(string path, byte[] png, int jpegQuality = 90)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".tif" or ".tiff")
        {
            using var data = new MemoryStream(png);
            using var codec = SKCodec.Create(data) ?? throw Failed();
            using var rgba = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888,
                SKAlphaType.Unpremul)) ?? throw Failed();
            AtomicFile.WriteAllBytes(path, TiffWriter.Encode(rgba.Width, rgba.Height, rgba.GetPixelSpan(), DrawingExport.Dpi,
                BuildInfo.WindowTitle));
            return;
        }
        AtomicFile.WriteAllBytes(path, ext is ".jpg" or ".jpe" or ".jpeg" ? Jpeg(png, jpegQuality) : Signed(png));
    }

    /// <summary>The encoded picture as JPEG at <paramref name="quality"/>.</summary>
    public static byte[] Jpeg(byte[] encoded, int quality)
    {
        using var image = SKImage.FromEncodedData(encoded) ?? throw Failed();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, quality) ?? throw Failed();
        return jpeg.ToArray();
    }

    static IOException Failed() => new(Strings.Get("ExpDrw_Failed"));

    /// <summary>The PNG with a "Software" text chunk, once.</summary>
    public static byte[] Signed(byte[] png) =>
        System.Text.Encoding.Latin1.GetString(png, 0, Math.Min(png.Length, 64)).Contains("Software\0")
            ? png : PngText.With(png, "Software", BuildInfo.WindowTitle);
}
