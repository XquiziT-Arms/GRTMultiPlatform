// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Grt.App.ViewModels;
using Grt.App.Views;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Results tab's value lists cut every number ("525…", "3196…") when the panel was a
/// little narrower than both lists wanted, while the long labels kept their whole width.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class SummaryListTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Sizes = ViewSizes.Standard;

    [Fact]
    public void Split_keeps_both_whole_when_they_fit() =>
        Assert.Equal((200.0, 60.0), SummaryList.Split(200, 60, 400));

    [Fact]
    public void Split_takes_the_missing_room_from_the_label() =>
        Assert.Equal((176.0, 60.0), SummaryList.Split(200, 60, 260));

    [Fact]
    public void Split_cuts_the_value_only_when_it_alone_does_not_fit() =>
        Assert.Equal((0.0, 26.0), SummaryList.Split(200, 60, 50));

    static SummaryRow[] Left() =>
    [
        new("maximum pressure", "52501 psi", ResultKind.Pressure), new("Muzzle pressure", "10553 psi", ResultKind.Pressure),
        new("Projectile energy", "1504 ft-lb", ResultKind.Energy), new("Muzzle velocity", "2810.8 ft/s", ResultKind.Velocity),
        new("Barrel time, total (BT)", "1.263 ms", ResultKind.Time), new("Barrel time from 10% pmax (BLT)", "1.208 ms", ResultKind.Time),
        new("Optimal Barrel Time (OBT #5)", "1.225 ms", ResultKind.Time),
    ];

    static SummaryRow[] Right() =>
    [
        new("Gas outflow velocity", "3196.4 ft/s", ResultKind.Velocity, 1), new("Projectile spin", "289.1 m/s", Column: 1),
        new("Recoil energy", "-", Column: 1), new("IPSC/MIP-Factor", "240, Minor", Column: 1), new("Load ratio", "96.9 %", Column: 1),
        new("burnt propellant", "91.6 %", Column: 1), new("Effective efficiency rate", "27.3 %", Column: 1),
    ];

    [AvaloniaFact]
    public void Results_ValuesStayWhole_WhenTheListsAreSqueezed_AtEveryTextSize()
    {
        var lists = new[] { new SummaryList { Rows = Left() }, new SummaryList { Rows = Right() } };
        var panel = new SummaryColumnsPanel();
        panel.Children.AddRange(lists);
        var window = new Window { Width = 2000, Height = 400, Content = new Border { Child = panel, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left } };
        window.Show();
        try
        {
            foreach (var size in new[] { ViewSizes.MinText, 1, 1.2, ViewSizes.Max })
            {
                ViewLook.Current.Sizes = new ViewSizes(size, 1, 1);
                panel.Width = double.NaN;
                window.UpdateLayout();
                double natural = lists.Sum(l => l.DesiredSize.Width);
                panel.Width = natural - 40;   // a little short, as in a tester's screenshot
                window.UpdateLayout();
                var cells = lists.SelectMany(l => l.Children.OfType<TextBlock>()).ToList();
                foreach (var t in cells.Where(t => t.Classes.Contains("value")))
                {
                    var whole = new TextBlock { Text = t.Text, FontSize = t.FontSize, FontWeight = t.FontWeight, FontFamily = t.FontFamily };
                    whole.Measure(Size.Infinity);
                    Assert.True(t.Bounds.Width + 0.5 >= whole.DesiredSize.Width, $"{t.Text} at {size:P0}: {t.Bounds.Width} < {whole.DesiredSize.Width}");
                    Assert.True(t.Bounds.Height + 0.5 >= whole.DesiredSize.Height, $"{t.Text} at {size:P0}: row too low");
                }
                // the room came off a label, whose full text is in its tooltip
                var label = cells.Single(t => t.Text == "Barrel time from 10% pmax (BLT):");
                var full = new TextBlock { Text = label.Text, FontSize = label.FontSize, FontFamily = label.FontFamily };
                full.Measure(Size.Infinity);
                Assert.True(label.Bounds.Width < full.DesiredSize.Width);
                Assert.Equal("Barrel time from 10% pmax (BLT)", ToolTip.GetTip(label));
            }
        }
        finally { window.Close(); }
    }
}
