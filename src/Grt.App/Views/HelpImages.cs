// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Grt.Core.Report;

namespace Grt.App.Views;

/// <summary>The handbook's pictures (<c>help/en/media</c>, <c>help/en/faq/media</c>), sized like the report's
/// (<see cref="ReportImages.Fit"/>). A missing or undecodable picture is skipped.</summary>
public static class HelpImages
{
    static readonly string Root = Path.Combine(AppContext.BaseDirectory, "help", "en");

    public static Control? Create(DokuImage image, double pageWidth)
    {
        if (HelpMedia.Resolve(Root, image.Name) is not { } path) return null;
        Bitmap bitmap;
        try
        {
            bitmap = new Bitmap(path);
        }
        catch (Exception)
        {
            return null;   // not a picture Avalonia can decode
        }
        var size = ReportImages.Fit(image, new Size(Math.Max(1, bitmap.PixelSize.Width), Math.Max(1, bitmap.PixelSize.Height)), pageWidth);
        return new Image { Source = bitmap, Stretch = Stretch.Uniform, Width = size.Width, Height = size.Height };
    }
}
