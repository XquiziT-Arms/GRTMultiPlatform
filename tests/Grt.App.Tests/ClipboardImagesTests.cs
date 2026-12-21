// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Windows screen-capture programs such as FastStone Capture put only a bare bitmap (CF_DIB / CF_DIBV5) on
/// the clipboard; Avalonia 12 names them "CF_DIB" / "CF_DIBV5" (11 said "Unknown_Format_8" / "_17"), bytes with no file
/// header.</summary>
public sealed class ClipboardImagesTests
{
    /// <summary>A 2 x 2 DIB: top row red, green; bottom row blue, white. Bottom-up unless <paramref name="topDown"/>.</summary>
    internal static byte[] Dib(int bpp = 24, int headerSize = 40, int compression = 0, bool topDown = false, byte alpha = 0)
    {
        SKColor[][] rows = [[SKColors.Red, SKColors.Lime], [SKColors.Blue, SKColors.White]];
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var stride = (2 * bpp / 8 + 3) & ~3;
        w.Write(headerSize); w.Write(2); w.Write(topDown ? -2 : 2); w.Write((short)1); w.Write((short)bpp);
        w.Write(compression); w.Write(stride * 2); w.Write(2835); w.Write(2835); w.Write(0); w.Write(0);
        if (headerSize >= 108)
        {
            w.Write(0x00FF0000); w.Write(0x0000FF00); w.Write(0x000000FF); w.Write(unchecked((int)0xFF000000));
            w.Write(0x73524742);   // 'sRGB'
            w.Write(new byte[headerSize - 60]);
        }
        else if (compression == 3) { w.Write(0x00FF0000); w.Write(0x0000FF00); w.Write(0x000000FF); }
        foreach (var row in topDown ? rows : [rows[1], rows[0]])
        {
            foreach (var c in row)
            {
                w.Write(c.Blue); w.Write(c.Green); w.Write(c.Red);
                if (bpp == 32) w.Write(alpha);
            }
            w.Write(new byte[stride - 2 * bpp / 8]);
        }
        return ms.ToArray();
    }

    static SKBitmap Png(byte[]? png)
    {
        Assert.NotNull(png);
        using var codec = SKCodec.Create(new MemoryStream(png));
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        return SKBitmap.Decode(png)!;
    }

    static void AssertPixels(SKBitmap b)
    {
        Assert.Equal((2, 2), (b.Width, b.Height));
        Assert.Equal(SKColors.Red, b.GetPixel(0, 0));
        Assert.Equal(SKColors.Lime, b.GetPixel(1, 0));
        Assert.Equal(SKColors.Blue, b.GetPixel(0, 1));
        Assert.Equal(SKColors.White, b.GetPixel(1, 1));
    }

    [Theory, InlineData("CF_DIB"), InlineData("Unknown_Format_8")]
    public void Dib24_BottomUp_BecomesThePng(string format) => AssertPixels(Png(ClipboardImages.Bytes(format, Dib())));

    [Theory, InlineData("CF_DIB"), InlineData("Unknown_Format_8")]
    public void Dib24_TopDown_BecomesThePng(string format) => AssertPixels(Png(ClipboardImages.Bytes(format, Dib(topDown: true))));

    /// <summary>Screen captures are often 32 bit with the fourth byte left 0; that is no transparency.</summary>
    [Theory, InlineData("CF_DIB"), InlineData("Unknown_Format_8")]
    public void Dib32_AlphaLeftZero_IsOpaque(string format) => AssertPixels(Png(ClipboardImages.Bytes(format, Dib(bpp: 32))));

    [Theory, InlineData("CF_DIB"), InlineData("Unknown_Format_8")]
    public void Dib32_Bitfields_BecomesThePng(string format) =>
        AssertPixels(Png(ClipboardImages.Bytes(format, Dib(bpp: 32, compression: 3))));

    [Theory, InlineData("CF_DIBV5"), InlineData("Unknown_Format_17")]
    public void DibV5_BecomesThePng(string format) =>
        AssertPixels(Png(ClipboardImages.Bytes(format, Dib(bpp: 32, headerSize: 124, compression: 3, alpha: 255))));

    [Fact]
    public void OtherFormats_PassThrough_AndNonBytesGiveNull()
    {
        byte[] png = [1, 2, 3];
        Assert.Same(png, ClipboardImages.Bytes("PNG", png));
        Assert.Null(ClipboardImages.Bytes("Unknown_Format_8", new byte[] { 1, 2, 3 }));   // no bitmap header
        Assert.Null(ClipboardImages.Bytes("PNG", "text"));
    }

    /// <summary>The gallery skips a format that fails and pastes the bare bitmap as GRT's "noname.jpg".</summary>
    [Fact]
    public async Task Gallery_PastesABareWindowsBitmap()
    {
        var dib = Dib();
        var items = await Grt.App.Views.GalleryTabView.ReadClipboardAsync(["Unknown_Format_8", "Unknown_Format_2"],
            f => f == "Unknown_Format_8" ? Task.FromResult<object?>(dib) : throw new System.Runtime.InteropServices.COMException("no HGLOBAL"));
        Assert.Equal("noname.jpg", Assert.Single(items!).Attribute("name")!.Value);
    }

    /// <summary>The bare bitmaps come last, so a program that also offers PNG (Snip &amp; Sketch) still gives its PNG.</summary>
    [Fact]
    public void Order_PutsTheBareBitmapsLast()
    {
        Assert.Equal(["Unknown_Format_2", "PNG", "FileNames", "Unknown_Format_8", "Unknown_Format_17"],
            ClipboardImages.Order(["Unknown_Format_8", "Unknown_Format_2", "Unknown_Format_17", "PNG", "FileNames"]));
    }

    /// <summary>Avalonia 12's names: the bitmap the clipboard decodes itself comes after the bare bitmaps we read.</summary>
    [Fact]
    public void Order_PutsBitmapAfterTheBareBitmaps()
    {
        Assert.Equal(["PNG", "CF_DIB", "CF_DIBV5", ClipboardImages.Bitmap],
            ClipboardImages.Order([ClipboardImages.Bitmap, "CF_DIB", "PNG", "CF_DIBV5"]));
    }
}
