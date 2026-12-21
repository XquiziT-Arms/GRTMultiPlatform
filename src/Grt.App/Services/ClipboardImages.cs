// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Buffers.Binary;
using SkiaSharp;

namespace Grt.App.Services;

/// <summary>Picture bytes from the system clipboard. Windows screen-capture programs such as FastStone Capture offer
/// only a bare bitmap (CF_DIB / CF_DIBV5), which Avalonia 12 hands over under those names ("Unknown_Format_8" / "_17"
/// in 11) as bytes without the BMP file header, so no decoder reads them as they are.</summary>
public static class ClipboardImages
{
    /// <summary>A picture the clipboard decodes itself, as PNG bytes; tried after the bare bitmaps, which we read.</summary>
    public const string Bitmap = "Bitmap";

    static bool IsDib(string format) => format is "Unknown_Format_8" or "Unknown_Format_17" or "CF_DIB" or "CF_DIBV5";

    /// <summary>The formats to try, the bare bitmaps last, so a program that also offers PNG gives its PNG.</summary>
    public static IEnumerable<string> Order(IEnumerable<string> formats) => formats.OrderBy(f => f == Bitmap ? 2 : IsDib(f) ? 1 : 0);

    /// <summary>The picture bytes for a clipboard format: a bare bitmap as PNG, other bytes as they are; null when
    /// the data is no bytes or no readable bitmap.</summary>
    public static byte[]? Bytes(string format, object? data) => data is not byte[] bytes ? null : IsDib(format) ? DibToPng(bytes) : bytes;

    static byte[]? DibToPng(byte[] dib)
    {
        if (dib.Length < 40) return null;
        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(dib);
        if (headerSize is not (40 or 52 or 56 or 108 or 124) || dib.Length <= headerSize) return null;
        var bpp = BinaryPrimitives.ReadUInt16LittleEndian(dib.AsSpan(14));
        var compression = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(16));
        var colours = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(32));
        if (colours is < 0 or > 256) return null;
        // a 40-byte header is followed by its color masks (BI_BITFIELDS 3, BI_ALPHABITFIELDS 6), then the palette
        var masks = headerSize == 40 ? compression switch { 3 => 12, 6 => 16, _ => 0 } : 0;
        if (colours == 0 && bpp <= 8) colours = 1 << bpp;
        var offset = 14 + headerSize + masks + colours * 4;

        var bmp = new byte[14 + dib.Length];
        bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), offset);
        dib.CopyTo(bmp, 14);

        // Skia's BMP reader takes a 32-bit bitmap whose fourth byte is all 0 as opaque, as Windows does
        using var bitmap = SKBitmap.Decode(bmp);
        if (bitmap == null) return null;
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data?.ToArray();
    }
}
