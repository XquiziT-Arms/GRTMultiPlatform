// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using SkiaSharp;

namespace Grt.App.Services;

/// <summary>The shot group picture's bytes through SkiaSharp: read a file (its size and type from the image itself)
/// and rotate it a quarter turn.</summary>
public static class ShotGroupImages
{
    /// <summary>The picture in the file, or null when it is no image SkiaSharp can read.</summary>
    public static ShotGroupPicture? Read(string path)
    {
        try { return FromBytes(Path.GetFileName(path), File.ReadAllBytes(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static ShotGroupPicture? FromBytes(string name, byte[] data)
    {
        using var codec = SKCodec.Create(new MemoryStream(data));
        if (codec == null || codec.Info.Width <= 0 || codec.Info.Height <= 0) return null;
        var type = codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Jpeg => "jpeg",
            SKEncodedImageFormat.Png => "png",
            var f => f.ToString().ToLowerInvariant(),
        };
        return new(name, type, codec.Info.Width, codec.Info.Height, data);
    }

    /// <summary>The picture turned 90° clockwise (right) or anticlockwise; a JPEG stays JPEG (quality 95), anything else
    /// becomes PNG.</summary>
    public static ShotGroupPicture? Rotate(ShotGroupPicture p, bool right)
    {
        using var src = SKBitmap.Decode(p.Data);
        if (src == null) return null;
        using var dst = Turn(src, right);
        var jpeg = p.Type == "jpeg";
        var data = Encoded(dst, jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 95);
        return data == null ? null : new(p.Name, jpeg ? "jpeg" : "png", dst.Width, dst.Height, data);
    }

    /// <summary>The bitmap encoded, or null when SkiaSharp can't encode it (an empty bitmap, a color type the
    /// encoder doesn't take).</summary>
    internal static byte[]? Encoded(SKBitmap bitmap, SKEncodedImageFormat format, int quality)
    {
        using var data = bitmap.Encode(format, quality);
        return data?.ToArray();
    }

    /// <summary><paramref name="src"/> turned 90° clockwise (right) or anticlockwise, as a new bitmap.</summary>
    internal static SKBitmap Turn(SKBitmap src, bool right)
    {
        var dst = new SKBitmap(src.Height, src.Width, src.ColorType, src.AlphaType);
        using var c = new SKCanvas(dst);
        if (right)
        {
            c.Translate(src.Height, 0);
            c.RotateDegrees(90);
        }
        else
        {
            c.Translate(0, src.Width);
            c.RotateDegrees(-90);
        }
        c.DrawBitmap(src, 0, 0);
        return dst;
    }
}
