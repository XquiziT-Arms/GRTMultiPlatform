// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Platform;
using SkiaSharp;

namespace Grt.App.Services;

/// <summary>The GMP icon, faint in the bottom-right corner of a powder photo from GRT's database, plus inch numbers on
/// its ruler (<see cref="RulerScale"/>), added where the photo is shown or opened. The stored photo is never changed, and
/// a user's own pictures get neither.</summary>
public static class PowderWatermark
{
    public const double SizeFraction = 0.16;   // icon width, of the photo's shorter side
    public const byte Alpha = 96;              // of 255
    const int MinSize = 16;                    // a smaller photo gets no mark

    static readonly Lazy<SKImage?> Icon = new(() =>
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://GRTMultiPlatform/Assets/GRTMultiPlatform.png"));
            using var bitmap = SKBitmap.Decode(stream);
            return bitmap == null ? null : SKImage.FromBitmap(bitmap);
        }
        catch (Exception) { return null; }
    });

    /// <summary>The photo with the mark and ruler numbers, as JPEG; the bytes unchanged when there is nothing to add
    /// (no picture, too large, too small for the mark and no ruler).</summary>
    public static byte[] Mark(byte[] photo)
    {
        if (photo.Length == 0 || GalleryImages.TooLarge(photo)) return photo;
        using var src = GalleryImages.Decode(photo);
        if (src == null) return photo;
        var size = (int)Math.Round(Math.Min(src.Width, src.Height) * SizeFraction);
        using var dst = GalleryImages.Flatten(src);
        var changed = RulerScale.Draw(dst);
        if (size >= MinSize && Icon.Value is { } icon)
        {
            var margin = size / 8f;
            var dest = SKRect.Create(dst.Width - margin - size, dst.Height - margin - size, size, size);
            using var c = new SKCanvas(dst);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(Alpha) };
            c.DrawImage(icon, dest, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
            changed = true;
        }
        return changed ? ShotGroupImages.Encoded(dst, SKEncodedImageFormat.Jpeg, GalleryImages.JpegQuality) ?? photo : photo;
    }
}
