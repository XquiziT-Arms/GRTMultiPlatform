// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Review3 M7: a plugin's toolbar icon is decoded once per file, not on every binding evaluation, and a huge
/// picture is decoded small.</summary>
public class PluginIconTests
{
    static string Png(int size)
    {
        var png = Path.Combine(Path.GetTempPath(), $"grt-icon-{Guid.NewGuid():N}.png");
        using var bmp = new RenderTargetBitmap(new PixelSize(size, size));
        bmp.Save(png, PngBitmapEncoderOptions.Default);
        return png;
    }

    static Bitmap? Convert(string? path) =>
        (Bitmap?)PluginIcon.Load.Convert(path, typeof(Bitmap), null, CultureInfo.InvariantCulture);

    [AvaloniaFact]
    public void SameFile_IsDecodedOnce()
    {
        var png = Png(16);
        try
        {
            var a = Convert(png);
            Assert.NotNull(a);
            Assert.Same(a, Convert(png));
            Assert.Equal(16, a!.PixelSize.Width);
        }
        finally { File.Delete(png); }
    }

    [AvaloniaFact]
    public void HugeIcon_IsDecodedAtToolbarSize()
    {
        var png = Png(2000);
        try
        {
            var b = Convert(png);
            Assert.NotNull(b);
            Assert.True(b!.PixelSize.Width <= PluginIcon.MaxPixels, b.PixelSize.ToString());
        }
        finally { File.Delete(png); }
    }

    [AvaloniaFact]
    public void NotAnImage_GivesNoPicture()
    {
        var path = Path.Combine(Path.GetTempPath(), $"grt-icon-{Guid.NewGuid():N}.png");
        File.WriteAllText(path, "not a picture");
        try { Assert.Null(Convert(path)); }
        finally { File.Delete(path); }
        Assert.Null(Convert(null));
    }
}
