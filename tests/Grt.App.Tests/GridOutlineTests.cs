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

/// <summary>A property grid's red (unverified or bad), orange (typed in) or green (verified) outline
/// must not cut the value's digits or decimal point.</summary>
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

    static TextBox Box(string? outline)
    {
        var box = new TextBox { Text = "63.45", Width = 100, Classes = { "cell" } };
        if (outline != null) box.Classes.Add(outline);
        return box;
    }

    [AvaloniaFact]
    public void OutlinedValue_KeepsThePlainBoxsTextArea_AtEveryTextSize()
    {
        (string Class, string Brush)[] outlines =
            [("unverified", "GrtDanger"), ("entered", "GrtMeasure"), ("verified", "GrtGood"), ("invalid", "GrtDanger")];
        var plain = Box(null);
        var boxes = outlines.Select(o => Box(o.Class)).ToArray();
        var grid = new PropertyGrid { Rows = boxes.Prepend(plain).ToArray() };
        var window = new Window { Width = 600, Height = 400, Content = grid };
        window.Show();
        try
        {
            foreach (var size in new[] { ViewSizes.MinText, 1, 1.5, ViewSizes.Max })
            {
                ViewLook.Current.Sizes = new ViewSizes(size, 1, 1);
                window.UpdateLayout();
                for (var i = 0; i < boxes.Length; i++)
                {
                    var (box, what) = (boxes[i], $"{outlines[i].Class} at {size:P0}");
                    Assert.Equal(new Thickness(2), Frame(box).BorderThickness);   // still the thick outline, all round
                    Assert.Equal(Res(outlines[i].Brush), Assert.IsAssignableFrom<ISolidColorBrush>(Frame(box).BorderBrush).Color);
                    Assert.Equal(Area(plain).Bounds.Size, Area(box).Bounds.Size);   // the text has a plain box's room
                    Assert.True(Area(box).Bounds.Height >= Text(box).DesiredSize.Height,
                        $"{what}: the value's line ({Text(box).DesiredSize.Height}) is cut to {Area(box).Bounds.Height}");
                }
            }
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
