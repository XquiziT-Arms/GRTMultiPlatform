// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A Chrono vs Sim picture saved to Pictures/Files in the dark look printed mostly black.
/// "Light picture (less toner)", on by default, saves it on white with dark text and the light preset's chart.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class ChronoVsSimPictureTests : IDisposable
{
    public void Dispose() => ViewLook.Current.Light = false;

    static double Brightness(SkiaSharp.SKBitmap b, int x, int y)
    {
        var c = b.GetPixel(x, y);
        return (c.Red + c.Green + c.Blue) / 3.0;
    }

    /// <summary>Mean brightness over a coarse grid of the whole picture.</summary>
    static double MeanBrightness(SkiaSharp.SKBitmap b)
    {
        double sum = 0;
        int n = 0;
        for (int y = 0; y < b.Height; y += 7)
        for (int x = 0; x < b.Width; x += 7) { sum += Brightness(b, x, y); n++; }
        return sum / n;
    }

    [SampleAvaloniaFact]
    public void DarkLook_SavedPicture_IsLightByDefault_AndDarkWhenUnticked()
    {
        ViewLook.Current.Light = false;
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var charges = ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges;
        byte[]? saved = null;
        var vm = new ChronoVsSimViewModel(doc.Snapshot(), new Settings(), charges, () => UnitSet.Imperial, "006.grtload",
            png => { saved = png; return true; });
        var w = new ChronoVsSimWindow { DataContext = vm };
        w.Show();
        try
        {
            Worker.Wait(vm.Ready);
            Dispatcher.UIThread.RunJobs();
            var box = w.FindControl<CheckBox>("LightPictureBox")!;
            Assert.True(box.IsVisible);
            Assert.True(box.IsChecked);   // on by default
            var picture = w.FindControl<Border>("Picture")!;
            var chart = w.FindControl<ChronoVsSimChart>("Chart")!;
            var screenBackground = picture.Background;

            w.FindControl<Button>("SaveButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            using (var light = SkiaSharp.SKBitmap.Decode(saved))
            {
                Assert.True(Brightness(light, 2, 2) > 230, $"corner {Brightness(light, 2, 2)}");
                Assert.True(MeanBrightness(light) > 200, $"mean {MeanBrightness(light)}");
            }
            // the window itself keeps the dark look
            Assert.Same(screenBackground, picture.Background);
            Assert.False(chart.Print);

            box.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.LightPicture);
            w.FindControl<Button>("SaveButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            using var dark = SkiaSharp.SKBitmap.Decode(saved);
            Assert.True(Brightness(dark, 2, 2) < 80, $"corner {Brightness(dark, 2, 2)}");
            Assert.True(MeanBrightness(dark) < 100, $"mean {MeanBrightness(dark)}");
        }
        finally
        {
            vm.LightPicture = true;   // the session's choice, back to its default for the other tests
            w.Close();
        }
    }
}
