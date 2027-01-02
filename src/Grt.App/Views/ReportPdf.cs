// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Skia.Helpers;
using Avalonia.Styling;
using Grt.App.ViewModels;
using Grt.Core.Report;
using SkiaSharp;

namespace Grt.App.Views;

/// <summary>A printed page: paper size (points), GRT's header (build, date), footer (our copyright, page number),
/// margins and text size.</summary>
public sealed record ReportPageSetup(double PageWidth, double PageHeight, string Header, string Date, Func<int, string> PageLabel)
{
    /// <summary>The space round the printed column (ours: 56 pt, ~2 cm, on every side unless the preview's Margins set
    /// others).</summary>
    public PageMargins Margins { get; init; } = PageMargins.Default;

    /// <summary>The print preview's text size in % (GRT's PrinterTextSize, default 85).</summary>
    public int TextSize { get; init; } = PrintPreviewLayout.DefaultTextSize;
    /// <summary>Bottom left of every page (GRT's pages have only the page number, at the right).</summary>
    public string Footer { get; init; } = AboutInfo.PrintFooter;
    /// <summary>The column is drawn scaled by this: the text size as a factor.</summary>
    public double Scale => TextSize / 100.0;

    public double ContentWidth => PageWidth - Margins.Left - Margins.Right;
    public double ContentHeight => PageHeight - Margins.Top - Margins.Bottom;
    /// <summary>The column is laid out this wide and drawn scaled by <see cref="Scale"/>.</summary>
    public double LayoutWidth => ContentWidth / Scale;
    public double LayoutHeight => ContentHeight / Scale;

    /// <summary>The computer's paper, as GRT printed on the printer's paper: A4 in a metric region, Letter in the US
    /// and the other non-metric ones, with the margins set in the print preview (<see cref="PrintPrefs.Margins"/>).
    /// The report and Help both print on it.</summary>
    public static ReportPageSetup ForThisComputer(DateTime now, int textSize, RegionInfo? region = null) =>
        For(IsMetricHere(region), now, textSize) with { Margins = PrintPrefs.Margins };

    /// <summary>Whether this computer prints on A4 (and the preview shows margins in mm) rather than Letter (inches).</summary>
    public static bool IsMetricHere(RegionInfo? region = null) => (region ?? RegionInfo.CurrentRegion).IsMetric;

    /// <summary>A4 when <paramref name="metric"/>, else Letter.</summary>
    public static ReportPageSetup For(bool metric, DateTime now, int textSize = PrintPreviewLayout.DefaultTextSize) => new(
        metric ? 595 : 612, metric ? 842 : 792,
        BuildInfo.WindowTitle,
        now.ToString("D", CultureInfo.CurrentUICulture),
        n => Strings.Format("Report_PageN", n)) { TextSize = textSize };
}

internal sealed record ReportColumn(Window Host, DokuPageView Page, IReadOnlyList<double> Cuts, IReadOnlyList<double> Forced, double Height);

/// <summary>The report as printed pages, one picture per page in points (header, footer, the column clipped and
/// scaled): the print preview shows these, and the PDF is these pages.</summary>
public sealed class PrintedReport : IDisposable
{
    readonly IDisposable? _owned;

    public PrintedReport(double pageWidth, double pageHeight, int textSize, IReadOnlyList<SKPicture> pages, IDisposable? owned = null)
    {
        PageWidth = pageWidth;
        PageHeight = pageHeight;
        TextSize = textSize;
        Pages = pages;
        _owned = owned;
    }

    public double PageWidth { get; }
    public double PageHeight { get; }
    public int TextSize { get; }
    /// <summary>The margins the pages were laid out with.</summary>
    public PageMargins Margins { get; init; } = PageMargins.Default;
    public IReadOnlyList<SKPicture> Pages { get; }
    public int Count => Pages.Count;

    /// <summary>JPEG quality of the pictures in the PDF: the gallery's own.</summary>
    internal const int PictureQuality = Services.GalleryImages.JpegQuality;

    /// <summary>A vector PDF, one page per picture.</summary>
    public void WritePdf(Stream output)
    {
        // A bare `new SKDocumentPdfMetadata { .. }` leaves EncodingQuality 0, so Skia wrote every
        // picture as a JPEG at quality 0 and the Chrono vs Sim picture printed coarse. (RasterDpi stays as it was: a
        // finer one rounds the page size, A4 595 pt became 595.2.)
        using var doc = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata
        {
            Author = AboutInfo.Owner,
            Creator = BuildInfo.WindowTitle,
            Producer = Strings.Get("AppTitle"),
            EncodingQuality = PictureQuality,
        });
        foreach (var page in Pages)
        {
            doc.BeginPage((float)PageWidth, (float)PageHeight).DrawPicture(page);
            doc.EndPage();
        }
        doc.Close();
    }

    /// <summary>Only when nothing draws the pages any more (the preview disposes the pages it showed when it closes).</summary>
    public void Dispose()
    {
        foreach (var p in Pages) p.Dispose();
        _owned?.Dispose();
    }
}

/// <summary>The shown report page as printed pages in GRT's page look (spec: report print): the on-screen renderer
/// laid out offscreen in the Light theme, split between blocks and table rows. The picture factory gets
/// <c>print = true</c>: GRT prints its diagrams on white.</summary>
public static class ReportPdf
{
    /// <summary>Writes the pages as a vector PDF; returns the page count.</summary>
    public static async Task<int> WriteAsync(Stream output, IReadOnlyList<DokuBlock> blocks, ReportPageSetup setup,
        Func<DokuImage, double, bool, Control?>? images = null)
    {
        using var printed = await RenderAsync(blocks, setup, images);
        printed.WritePdf(output);
        return printed.Count;
    }

    /// <summary>Lays the blocks out at <paramref name="setup"/>'s text size and paginates: what the preview shows
    /// and the PDF holds.</summary>
    public static async Task<PrintedReport> RenderAsync(IReadOnlyList<DokuBlock> blocks, ReportPageSetup setup,
        Func<DokuImage, double, bool, Control?>? images = null)
    {
        var col = Layout(blocks, setup, images);
        try
        {
            var slices = Pagination.Paginate(col.Cuts, col.Forced, col.Height, setup.LayoutHeight);
            using var recorder = new SKPictureRecorder();
            var rec = recorder.BeginRecording(new SKRect(0, 0, (float)setup.LayoutWidth, (float)Math.Max(1, col.Height)));
            await DrawingContextHelper.RenderAsync(rec, col.Host.Content as Visual ?? col.Page);
            var column = recorder.EndRecording();
            var pages = new List<SKPicture>(slices.Count);
            try
            {
                for (int i = 0; i < slices.Count; i++) pages.Add(PagePicture(column, setup, slices[i].Top, slices[i].Bottom, i + 1));
            }
            catch
            {
                foreach (var p in pages) p.Dispose();   // nothing will own them
                column.Dispose();
                throw;
            }
            return new PrintedReport(setup.PageWidth, setup.PageHeight, setup.TextSize, pages, column) { Margins = setup.Margins };
        }
        finally
        {
            col.Page.Show([]);   // the recorded pages keep what they drew; free the layout's decoded pictures now
            col.Host.Close();
        }
    }

    static readonly ConcurrentDictionary<int, SKTypeface> Fallbacks = new();

    /// <summary>The default face, or one that has the text's letters when it lacks them (a Cyrillic or CJK UI language's
    /// date and page label); the default when no font has them.</summary>
    internal static SKTypeface FaceFor(string text)
    {
        var face = SKTypeface.Default;
        if (face.ContainsGlyphs(text)) return face;
        for (var i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
        {
            if (char.IsSurrogate(text, i) && !char.IsSurrogatePair(text, i)) continue;
            var cp = char.ConvertToUtf32(text, i);
            if (face.ContainsGlyph(cp)) continue;
            return Fallbacks.GetOrAdd(cp, c => SKFontManager.Default.MatchCharacter(c) ?? SKTypeface.Default);
        }
        return face;
    }

    /// <summary>Page <paramref name="number"/>: header and date at the top, our footer and the page label at the bottom, the
    /// column's slice <paramref name="top"/>..<paramref name="bottom"/> in the margins at the text size.</summary>
    static SKPicture PagePicture(SKPicture column, ReportPageSetup setup, double top, double bottom, int number)
    {
        var m = setup.Margins;
        float ml = (float)m.Left, mt = (float)m.Top, mr = (float)m.Right, mb = (float)m.Bottom;
        float w = (float)setup.PageWidth, h = (float)setup.PageHeight;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, w, h));
        using var ink = new SKPaint { Color = new SKColor(0x55, 0x55, 0x55), IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 8);
        void Draw(string text, float x, float y, bool right)
        {
            font.Typeface = FaceFor(text);
            canvas.DrawText(text, x, y, right ? SKTextAlign.Right : SKTextAlign.Left, font, ink);
        }
        Draw(setup.Header, ml, mt / 2, false);
        Draw(setup.Date, w - mr, mt / 2, true);
        Draw(setup.Footer, ml, h - mb / 2, false);
        Draw(setup.PageLabel(number), w - mr, h - mb / 2, true);
        canvas.Save();
        canvas.ClipRect(new SKRect(ml, mt, w - mr, mt + (float)((bottom - top) * setup.Scale)));
        canvas.Translate(ml, mt);
        canvas.Scale((float)setup.Scale);
        canvas.Translate(0, (float)-top);
        canvas.DrawPicture(column);
        canvas.Restore();
        return recorder.EndRecording();
    }

    /// <summary>A picture wider than the paper (a set width wider than the printed column, such as a typed ?W at a
    /// large text size) is shrunk to the page width, keeping its shape, so the right margin never cuts it off.</summary>
    internal static Control? FitToPaper(Control? picture, double width)
    {
        if (picture is { Width: > 0 and var w } && w > width)
        {
            if (picture.Height > 0) picture.Height *= width / w;
            picture.Width = width;
        }
        return picture;
    }

    /// <summary>Lays the blocks out at the page's layout width in a light, white, never-shown window and collects
    /// where a page may end (block bottoms except a heading's, table rows no span crosses, never between a heading and
    /// the first line under it) and must end (page breaks, including an item's "Start on a new page").</summary>
    internal static ReportColumn Layout(IReadOnlyList<DokuBlock> blocks, ReportPageSetup setup, Func<DokuImage, double, bool, Control?>? images)
    {
        var page = new DokuPageView();
        if (images != null) page.Images = i => FitToPaper(images(i, setup.LayoutWidth, true), setup.LayoutWidth);   // paper: the pictures print light
        var surface = new Border { Background = Brushes.White, Width = setup.LayoutWidth, Child = page };
        var host = new Window { RequestedThemeVariant = ThemeVariant.Light, Background = Brushes.White, Content = surface };
        host.Resources["GrtFontSize"] = AppLook.ExportFontSize * ViewLook.Current.Sizes.Gui;
        try
        {
            page.Show(blocks);
            surface.Measure(new Size(setup.LayoutWidth, double.PositiveInfinity));
            surface.Arrange(new Rect(surface.DesiredSize));
            surface.UpdateLayout();

            var (cuts, forced) = Pagination.Cuts(page.Children.Select(child =>
            {
                var b = child.Bounds;
                var inside = child is Grid grid && grid.RowDefinitions.Count > 1
                    ? Pagination.RowCuts(grid.RowDefinitions.Select(r => r.ActualHeight).ToList(),
                        grid.Children.Select(c => (Grid.GetRow(c), Grid.GetRowSpan(c)))).Select(y => b.Y + y).ToList()
                    : null;
                return new Pagination.Block(b.Y, b.Bottom, child.Classes.Contains(DokuPageView.HeadingClass), child is PageBreakMark, inside);
            }).ToList());
            return new ReportColumn(host, page, cuts, forced, surface.Bounds.Height);
        }
        catch
        {
            host.Close();   // nothing will own the hidden window
            throw;
        }
    }
}
