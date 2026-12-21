// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Grt.App.Views;

/// <summary>
/// The loading ladder's row of equal boxes across the width. Asks for the widest box times the count, so a strip
/// too narrow for them scrolls. Unlike <see cref="Avalonia.Controls.Primitives.UniformGrid"/>, which rounds
/// every box up and so pushed the last one past the edge, the box edges fall on whole screen pixels and the
/// last box ends exactly at the right edge; boxes differ by at most one pixel.
/// </summary>
public sealed class LadderPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        var count = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible) continue;
            child.Measure(Size.Infinity);
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
            count++;
        }
        return new Size(width * count, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = Children.Where(c => c.IsVisible).ToList();
        if (shown.Count == 0) return finalSize;
        var scale = LayoutHelper.GetLayoutScale(this);
        var pixels = Math.Floor(finalSize.Width * scale + 1e-6);   // whole screen pixels
        for (var i = 0; i < shown.Count; i++)
        {
            var left = Math.Floor(pixels * i / shown.Count) / scale;
            var right = Math.Floor(pixels * (i + 1) / shown.Count) / scale;
            shown[i].Arrange(new Rect(left, 0, right - left, finalSize.Height));
        }
        return finalSize;
    }
}
