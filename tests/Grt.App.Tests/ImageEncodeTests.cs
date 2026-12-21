// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using SkiaSharp;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A bitmap SkiaSharp can't encode gives null (callers say "could not rotate"), not a
/// NullReferenceException.</summary>
public sealed class ImageEncodeTests
{
    [Fact]
    public void Encoded_ABitmapSkiaCannotEncode_IsNull()
    {
        using var empty = new SKBitmap();
        Assert.Null(ShotGroupImages.Encoded(empty, SKEncodedImageFormat.Png, 95));
        Assert.Null(ShotGroupImages.Encoded(empty, SKEncodedImageFormat.Jpeg, 95));
    }

    [Fact]
    public void Encoded_APicture_IsItsBytes()
    {
        using var b = new SKBitmap(4, 3);
        var png = ShotGroupImages.Encoded(b, SKEncodedImageFormat.Png, 95);
        using var codec = SKCodec.Create(new MemoryStream(png!));
        Assert.Equal((SKEncodedImageFormat.Png, 4, 3), (codec.EncodedFormat, codec.Info.Width, codec.Info.Height));
    }
}
