// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Input;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's large-view zoom and pan.</summary>
public class DrawingZoomTests
{
    static readonly Size S = new(600, 800);

    [Fact]
    public void WheelUp_ZoomsIn_ThePointUnderTheCursorStays()
    {
        var z = new DrawingZoom();
        var at = new Point(200, 300);
        z.Wheel(1, at, S);
        Assert.Equal(1.5, z.Zoom, 9);
        Assert.Equal(at.X / 1, (z.Scroll.X + at.X) / z.Zoom, 9);   // content x under the cursor
        Assert.Equal(at.Y / 1, (z.Scroll.Y + at.Y) / z.Zoom, 9);
        var before = (z.Scroll.X + at.X) / z.Zoom;
        z.Wheel(1, at, S);
        Assert.Equal(before, (z.Scroll.X + at.X) / z.Zoom, 9);
    }

    [Fact]
    public void WheelDown_NeverBelowOne_ScrollBackToZero()
    {
        var z = new DrawingZoom();
        z.Wheel(1, new Point(300, 400), S);
        z.Wheel(-1, new Point(300, 400), S);
        z.Wheel(-1, new Point(300, 400), S);
        Assert.Equal(1, z.Zoom);
        Assert.Equal(default, z.Scroll);
    }

    [Fact]
    public void Zoom_CappedAt7680Pixels()
    {
        var z = new DrawingZoom();
        for (int i = 0; i < 40; i++) z.Wheel(1, new Point(0, 0), S);
        Assert.Equal(7680.0 / 800, z.Zoom, 9);
        Assert.Equal(7680.0 / 800, DrawingZoom.MaxZoom(S), 9);
    }

    [Fact]
    public void Scroll_Clamped()
    {
        var z = new DrawingZoom();
        z.Wheel(1, new Point(300, 400), S);
        z.ScrollTo(new Point(-10_000, 10_000), S);
        Assert.Equal(-0.8 * 600, z.Scroll.X, 9);
        Assert.Equal(1.5 * 800 - 0.2 * 800, z.Scroll.Y, 9);
    }

    [Fact]
    public void AtZoomOne_NoPanning()
    {
        var z = new DrawingZoom();
        z.ScrollTo(new Point(100, 100), S);
        Assert.Equal(default, z.Scroll);
    }

    [Theory]
    [InlineData(Key.Escape)]
    [InlineData(Key.Home)]
    public void ResetKeys(Key key)
    {
        var z = new DrawingZoom();
        z.Wheel(1, new Point(300, 400), S);
        Assert.True(z.Key(key, S));
        Assert.Equal(1, z.Zoom);
        Assert.Equal(default, z.Scroll);
    }

    [Fact]
    public void ArrowsAndPages_ScrollByAnEighthAndAPage()
    {
        var z = new DrawingZoom();
        z.Wheel(1, new Point(0, 0), S);
        z.Wheel(1, new Point(0, 0), S);   // zoom 2.25, scroll 0
        Assert.True(z.Key(Key.Right, S));
        Assert.Equal(75, z.Scroll.X, 9);
        Assert.True(z.Key(Key.Down, S));
        Assert.Equal(100, z.Scroll.Y, 9);
        Assert.True(z.Key(Key.PageDown, S));
        Assert.Equal(900, z.Scroll.Y, 9);
        Assert.True(z.Key(Key.PageUp, S));
        Assert.Equal(100, z.Scroll.Y, 9);
        Assert.True(z.Key(Key.Left, S));
        Assert.Equal(0, z.Scroll.X, 9);
    }

    [Fact]
    public void PlusAndMinus_ZoomAroundTheCentre()
    {
        var z = new DrawingZoom();
        Assert.True(z.Key(Key.Add, S));
        Assert.Equal(1.5, z.Zoom, 9);
        Assert.Equal(300, (z.Scroll.X + 300) / z.Zoom, 9);
        Assert.True(z.Key(Key.OemMinus, S));
        Assert.Equal(1, z.Zoom);
        Assert.False(z.Key(Key.A, S));
    }

    /// <summary>A trackpad swipe is many small deltas: the step follows the delta, so 20 × 0.05 is one notch (×1.5),
    /// not twenty, and the point under the cursor stays put.</summary>
    [Fact]
    public void FractionalWheel_ZoomsByTheDelta()
    {
        var z = new DrawingZoom();
        var at = new Point(200, 300);
        for (int i = 0; i < 20; i++) z.Wheel(0.05, at, S);
        Assert.Equal(1.5, z.Zoom, 9);
        Assert.Equal(at.X, (z.Scroll.X + at.X) / z.Zoom, 9);
        for (int i = 0; i < 10; i++) z.Wheel(-0.05, at, S);
        Assert.Equal(Math.Sqrt(1.5), z.Zoom, 9);
    }

    [Fact]
    public void BigWheelDelta_IsStillOneNotch()
    {
        var z = new DrawingZoom();
        z.Wheel(3, new Point(0, 0), S);
        Assert.Equal(1.5, z.Zoom, 9);
    }

    [Fact]
    public void TinySize_Ignored()
    {
        var z = new DrawingZoom();
        z.Wheel(1, new Point(0, 0), new Size(0, 0));
        Assert.Equal(1, z.Zoom);
    }
}
