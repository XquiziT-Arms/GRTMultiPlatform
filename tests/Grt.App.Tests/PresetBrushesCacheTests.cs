// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The drawn views' pens and brushes are made once per look, and a new colour gets its own.</summary>
public sealed class PresetBrushesCacheTests
{
    static readonly ImmutableDashStyle Dash = new([4, 3], 0);

    [Fact]
    public void Pen_IsMadeOncePerColourWidthAndDash_AndKeepsThem()
    {
        var red = new ImmutableSolidColorBrush(Colors.Red);
        var pen = PresetBrushes.Pen(red, 1.5, Dash, PenLineCap.Square, PenLineJoin.Round);
        Assert.Same(pen, PresetBrushes.Pen(new ImmutableSolidColorBrush(Colors.Red), 1.5, Dash, PenLineCap.Square, PenLineJoin.Round));
        Assert.Equal(Colors.Red, ((ISolidColorBrush)pen.Brush!).Color);
        Assert.Equal(1.5, pen.Thickness);
        Assert.Same(Dash, pen.DashStyle);
        Assert.Equal(PenLineCap.Square, pen.LineCap);
        Assert.Equal(PenLineJoin.Round, pen.LineJoin);

        Assert.NotSame(pen, PresetBrushes.Pen(new ImmutableSolidColorBrush(Colors.Blue), 1.5, Dash, PenLineCap.Square, PenLineJoin.Round));
        Assert.NotSame(pen, PresetBrushes.Pen(new ImmutableSolidColorBrush(Colors.Red, 0.5), 1.5, Dash, PenLineCap.Square, PenLineJoin.Round));
        Assert.NotSame(pen, PresetBrushes.Pen(red, 2, Dash, PenLineCap.Square, PenLineJoin.Round));
        Assert.NotSame(pen, PresetBrushes.Pen(red, 1.5, null, PenLineCap.Square, PenLineJoin.Round));
    }

    [Fact]
    public void Hex_AndSolid_AreMadeOncePerColourAndOpacity()
    {
        var b = PresetBrushes.Hex("#123456", 0.55);
        Assert.Same(b, PresetBrushes.Hex("#123456", 0.55));
        Assert.Equal(Color.Parse("#123456"), b.Color);
        Assert.Equal(0.55, b.Opacity);
        Assert.NotSame(b, PresetBrushes.Hex("#123456"));
        Assert.Same(PresetBrushes.Solid(Colors.Black, 0.5), PresetBrushes.Solid(Colors.Black, 0.5));
        Assert.NotSame(PresetBrushes.Solid(Colors.Black, 0.5), PresetBrushes.Solid(Colors.White, 0.5));
    }
}
