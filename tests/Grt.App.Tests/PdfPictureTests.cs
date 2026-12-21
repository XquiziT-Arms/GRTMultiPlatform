// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.Core;
using Grt.Engine;
using SkiaSharp;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The Chrono vs Sim picture in Pictures/Files printed (PDF) with coarse, broken text and lines.
/// The PDF wrote every picture as a JPEG at quality 0 (EncodingQuality left 0), and the picture was saved at only the
/// screen's 96 dpi on a 100 % screen.</summary>
[Collection("IconSet")]   // ViewLook.Current is app-wide
public sealed class PdfPictureTests
{
    /// <summary>Fine black-on-white lines and text, the kind a chart and table hold.</summary>
    static SKBitmap Detail()
    {
        var b = new SKBitmap(new SKImageInfo(400, 300, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var c = new SKCanvas(b);
        c.Clear(SKColors.White);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true, StrokeWidth = 1 };
        for (int x = 0; x < 400; x += 4) c.DrawLine(x, 0, x, 120, ink);
        using var font = new SKFont(SKTypeface.Default, 12);
        for (int y = 140; y < 300; y += 16) c.DrawText("Charge 4  44.30  2703.2  2701.7  +1.5", 4, y, font, ink);
        return b;
    }

    /// <summary>The bytes of the first picture stream in a PDF, and its filter.</summary>
    static (byte[] Data, string Filter) FirstImage(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var at = text.IndexOf("/Subtype /Image", StringComparison.Ordinal);
        Assert.True(at >= 0, "no picture in the PDF");
        var dictStart = text.LastIndexOf("<<", at, StringComparison.Ordinal);
        var start = text.IndexOf("stream", at, StringComparison.Ordinal) + "stream".Length;
        var filter = text[dictStart..start].Contains("/DCTDecode") ? "DCT" : "other";
        if (text[start] == '\r') start++;
        if (text[start] == '\n') start++;
        var end = text.IndexOf("endstream", start, StringComparison.Ordinal);
        return (pdf[start..end], filter);
    }

    [AvaloniaFact]
    public void PdfPicture_KeepsItsDetail()
    {
        using var source = Detail();
        using var image = SKImage.FromBitmap(source);
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, 595, 842));
        canvas.DrawImage(image, new SKRect(56, 56, 456, 356));
        var page = recorder.EndRecording();
        using var report = new PrintedReport(595, 842, 100, [page]);
        using var pdf = new MemoryStream();
        report.WritePdf(pdf);

        var (data, filter) = FirstImage(pdf.ToArray());
        using var embedded = SKBitmap.Decode(data);
        Assert.NotNull(embedded);
        Assert.Equal(source.Width, embedded.Width);
        double diff = 0;
        for (int y = 0; y < source.Height; y++)
        for (int x = 0; x < source.Width; x++)
        {
            SKColor a = source.GetPixel(x, y), b = embedded.GetPixel(x, y);
            diff += (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue)) / 3.0;
        }
        diff /= source.Width * source.Height;
        // quality 92: 0.4; the old quality 0: 8.3
        Assert.True(diff < 2, $"picture in the PDF ({filter}) differs by {diff:0.0} per pixel on average");
    }

    [SampleAvaloniaFact]
    public void ChronoVsSim_SavedPicture_HasAtLeastTwicePixels()
    {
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
            var picture = w.FindControl<Border>("Picture")!;
            w.FindControl<Button>("SaveButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            using var bitmap = SKBitmap.Decode(saved);
            var scale = Math.Max(ChronoVsSimWindow.MinPictureScale, w.RenderScaling);
            Assert.True(bitmap.Width >= Math.Floor(picture.Bounds.Width * scale),
                $"{bitmap.Width} px for {picture.Bounds.Width} wide");
            Assert.True(bitmap.Width >= 2 * picture.Bounds.Width - 1);
        }
        finally
        {
            w.Close();
        }
    }
}
