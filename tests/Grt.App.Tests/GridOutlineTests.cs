// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A property grid's red outline on a bad value must not cut the value's digits or decimal
/// point. Feature request: an input to measure shows its state in the value's colour (red unverified, orange
/// typed in, green verified) with a plain box's underline, no frame.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class GridOutlineTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Sizes = ViewSizes.Standard;

    static Color Res(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, null, out var v), key);
        return Assert.IsAssignableFrom<ISolidColorBrush>(v).Color;
    }

    static Border Frame(TextBox b) => b.GetVisualDescendants().OfType<Border>().First(x => x.Name == "PART_BorderElement");
    static ScrollViewer Area(TextBox b) => b.GetVisualDescendants().OfType<ScrollViewer>().First();
    static TextPresenter Text(TextBox b) => b.GetVisualDescendants().OfType<TextPresenter>().First();
    static Color? BrushColour(IBrush? b) => (b as ISolidColorBrush)?.Color;

    static TextBox Box(string? outline)
    {
        var box = new TextBox { Text = "63.45", Width = 100, Classes = { "cell" } };
        if (outline != null) box.Classes.Add(outline);
        return box;
    }

    [AvaloniaFact]
    public void BadValue_KeepsThePlainBoxsTextArea_AtEveryTextSize()
    {
        var plain = Box(null);
        var box = Box("invalid");
        var grid = new PropertyGrid { Rows = new[] { plain, box } };
        var window = new Window { Width = 600, Height = 400, Content = grid };
        window.Show();
        try
        {
            foreach (var size in new[] { ViewSizes.MinText, 1, 1.5, ViewSizes.Max })
            {
                ViewLook.Current.Sizes = new ViewSizes(size, 1, 1);
                window.UpdateLayout();
                Assert.Equal(new Thickness(2), Frame(box).BorderThickness);   // the thick outline, all round
                Assert.Equal(Res("GrtDanger"), BrushColour(Frame(box).BorderBrush));
                Assert.Equal(Area(plain).Bounds.Size, Area(box).Bounds.Size);   // the text has a plain box's room
                Assert.True(Area(box).Bounds.Height >= Text(box).DesiredSize.Height,
                    $"at {size:P0}: the value's line ({Text(box).DesiredSize.Height}) is cut to {Area(box).Bounds.Height}");
            }
        }
        finally { window.Close(); }
    }

    /// <summary>Red, orange and green go on the value's text; the box looks like any other value's box, its underline
    /// the same at rest and on hover, and the text keeps its colour on hover and focus.</summary>
    [AvaloniaFact]
    public void MeasuredValue_IsColouredText_WithAPlainBoxsUnderline()
    {
        (string Class, string Brush)[] states = [("unverified", "GrtDanger"), ("entered", "GrtMeasure"), ("verified", "GrtGood")];
        var plain = Box(null);
        var boxes = states.Select(o => Box(o.Class)).ToArray();
        var window = new Window { Width = 600, Height = 400, Content = new PropertyGrid { Rows = boxes.Prepend(plain).ToArray() } };
        window.Show();
        try
        {
            window.UpdateLayout();
            void Same(string what, TextBox box)
            {
                Assert.Equal(Frame(plain).BorderThickness, Frame(box).BorderThickness);
                Assert.Equal(BrushColour(Frame(plain).BorderBrush), BrushColour(Frame(box).BorderBrush));
                Assert.Equal(Area(plain).Bounds.Size, Area(box).Bounds.Size);
            }
            Assert.Equal(new Thickness(0, 0, 0, 1), Frame(plain).BorderThickness);   // the plain value's underline
            for (var i = 0; i < boxes.Length; i++)
            {
                Same(states[i].Class, boxes[i]);
                Assert.Equal(Res(states[i].Brush), BrushColour(boxes[i].Foreground));
            }
            // hover: the underline changes the same way as a plain value's
            foreach (var b in boxes.Prepend(plain)) ((IPseudoClasses)b.Classes).Add(":pointerover");
            window.UpdateLayout();
            for (var i = 0; i < boxes.Length; i++)
            {
                Same(states[i].Class + " on hover", boxes[i]);
                Assert.Equal(Res(states[i].Brush), BrushColour(boxes[i].Foreground));
            }
            foreach (var b in boxes.Prepend(plain)) ((IPseudoClasses)b.Classes).Remove(":pointerover");
            boxes[2].Focus();
            window.UpdateLayout();
            Assert.True(boxes[2].IsFocused);
            Assert.Equal(Res("GrtGood"), BrushColour(boxes[2].Foreground));
        }
        finally { window.Close(); }
    }

    /// <summary>A bad value's red outline stays while the box has the focus (Fluent's focus frame would replace it).</summary>
    [AvaloniaFact]
    public void Outline_StaysWhileFocused()
    {
        var box = Box("invalid");
        var window = new Window { Width = 600, Height = 400, Content = new PropertyGrid { Rows = new[] { box } } };
        window.Show();
        try
        {
            box.Focus();
            window.UpdateLayout();
            Assert.True(box.IsFocused);
            Assert.Equal(new Thickness(2), Frame(box).BorderThickness);
            Assert.Equal(Res("GrtDanger"), Assert.IsAssignableFrom<ISolidColorBrush>(Frame(box).BorderBrush).Color);
        }
        finally { window.Close(); }
    }
}
