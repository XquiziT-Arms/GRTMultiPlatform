// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Measurement ▸ Chrono vs Sim..'s window on sample load 006 with the measurement fixture.</summary>
public class ChronoVsSimWindowTests
{
    [SampleAvaloniaFact]
    public void Shows_ChartRowsAndSummary_ThenCloses()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var charges = ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges;
        var vm = new ChronoVsSimViewModel(doc.Snapshot(), new Settings(), charges, () => UnitSet.Imperial, "006.grtload");
        var w = new ChronoVsSimWindow { DataContext = vm };
        w.Show();
        Worker.Wait(vm.Ready);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("006.grtload", w.Title);
        Assert.Equal(vm.Points, w.FindControl<ChronoVsSimChart>("Chart")!.Points);
        Assert.Equal(vm.Rows.Count, w.FindControl<ItemsControl>("RowList")!.ItemCount);
        Assert.False(string.IsNullOrEmpty(w.FindControl<SelectableTextBlock>("SummaryText")!.Text));

        w.FindControl<Button>("CloseButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
    }

    [SampleAvaloniaFact]
    public void SaveToPictures_HandsThePictureOn_AndSaysSo()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var charges = ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges;
        byte[]? saved = null;
        var vm = new ChronoVsSimViewModel(doc.Snapshot(), new Settings(), charges, () => UnitSet.Imperial, "006.grtload",
            png => { saved = png; return true; });
        var w = new ChronoVsSimWindow { DataContext = vm };
        w.Show();
        Worker.Wait(vm.Ready);
        Dispatcher.UIThread.RunJobs();

        var save = w.FindControl<Button>("SaveButton")!;
        Assert.True(save.IsVisible && save.IsEnabled);
        save.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        using var bitmap = SkiaSharp.SKBitmap.Decode(saved);
        Assert.NotNull(bitmap);
        Assert.True(bitmap.Width > 400 && bitmap.Height > 300);
        Assert.Equal(Strings.Get("ChronoVsSim_Saved"), w.FindControl<TextBlock>("SaveStatus")!.Text);
        w.Close();
    }

    /// <summary>The window resizes; in a small window the ES column and the last row were cut off and
    /// the saved picture lost them. Now the picture holds every column and row at any size, and fills a bigger window.</summary>
    [SampleAvaloniaFact]
    public void Resized_PictureHoldsEveryColumnAndRow()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var charges = ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges;
        byte[]? saved = null;
        var vm = new ChronoVsSimViewModel(doc.Snapshot(), new Settings(), charges, () => UnitSet.Imperial, "006.grtload",
            png => { saved = png; return true; });
        var w = new ChronoVsSimWindow { DataContext = vm };
        w.Show();
        Worker.Wait(vm.Ready);
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.CanResize);

        var picture = w.FindControl<Border>("Picture")!;
        var rows = w.FindControl<ItemsControl>("RowList")!;
        var es = w.FindControl<TextBlock>("EsHeader")!;
        void Fits()
        {
            var rowsBottom = rows.TranslatePoint(new Avalonia.Point(0, rows.Bounds.Height), picture)!.Value.Y;
            var esRight = es.TranslatePoint(new Avalonia.Point(es.Bounds.Width, 0), picture)!.Value.X;
            Assert.True(rowsBottom <= picture.Bounds.Height, $"last row at {rowsBottom}, picture {picture.Bounds.Height}");
            Assert.True(esRight <= picture.Bounds.Width, $"ES at {esRight}, picture {picture.Bounds.Width}");
        }

        w.Width = 420;
        w.Height = 360;
        Dispatcher.UIThread.RunJobs();
        Assert.True(rows.ItemCount > 0);
        Fits();
        w.FindControl<Button>("SaveButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        using (var small = SkiaSharp.SKBitmap.Decode(saved))
            Assert.True(small.Height >= picture.Bounds.Height && small.Width >= picture.Bounds.Width);

        w.Width = 1400;
        w.Height = 1100;
        Dispatcher.UIThread.RunJobs();
        Fits();
        var view = w.FindControl<ScrollViewer>("PictureScroll")!.Viewport;
        Assert.True(picture.Bounds.Width >= view.Width - 1 && picture.Bounds.Height >= view.Height - 1);
        Assert.True(w.FindControl<ChronoVsSimChart>("Chart")!.Bounds.Height > 400);   // the chart takes the room
        w.Close();
    }

    [SampleAvaloniaFact]
    public void NoSave_NoButton()
    {
        var doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder), MeasurementFixture.Xml);
        var charges = ((MeasurementTab)LoadAppendix.Read(doc)[0]).Charges;
        var w = new ChronoVsSimWindow { DataContext = new ChronoVsSimViewModel(doc.Snapshot(), new Settings(), charges, () => UnitSet.Imperial, "x") };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.FindControl<Button>("SaveButton")!.IsVisible);
        w.Close();
    }
}
