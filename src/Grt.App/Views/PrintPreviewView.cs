// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Grt.Core.Report;
using SkiaSharp;
using Control = Avalonia.Controls.Control;

namespace Grt.App.Views;

/// <summary>GRT's preview canvas (DokuPrintPreviewWin.Render): gray desk, white pages with a 4 px
/// dark-gray shadow and a 1 px black border, laid out by <see cref="PrintPreviewLayout"/>. Sits in a ScrollViewer;
/// <see cref="Viewport"/> (the scroller's size) decides how many pages fit across.</summary>
public sealed class PrintPreviewView : Control
{
    public static readonly StyledProperty<PrintedReport?> ReportProperty =
        AvaloniaProperty.Register<PrintPreviewView, PrintedReport?>(nameof(Report));
    public static readonly StyledProperty<int> ZoomProperty =
        AvaloniaProperty.Register<PrintPreviewView, int>(nameof(Zoom), PrintPreviewLayout.DefaultZoom);
    public static readonly StyledProperty<Size> ViewportProperty =
        AvaloniaProperty.Register<PrintPreviewView, Size>(nameof(Viewport));

    static readonly IBrush Desk = new ImmutableSolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA));
    static readonly IBrush Shadow = new ImmutableSolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77));
    static readonly IPen Border = new ImmutablePen(Colors.Black.ToUInt32(), 1);
    const double ShadowOffset = 4;

    static PrintPreviewView() =>
        AffectsMeasure<PrintPreviewView>(ReportProperty, ZoomProperty, ViewportProperty);

    public PrintedReport? Report { get => GetValue(ReportProperty); set => SetValue(ReportProperty, value); }
    public int Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public Size Viewport { get => GetValue(ViewportProperty); set => SetValue(ViewportProperty, value); }

    /// <summary>One page's size on screen (px).</summary>
    public Size PageSize => Report is { } r
        ? new Size(r.PageWidth * PrintPreviewLayout.PixelsPerPoint(Zoom), r.PageHeight * PrintPreviewLayout.PixelsPerPoint(Zoom))
        : default;

    public PreviewGrid Grid => PrintPreviewLayout.Arrange(Report?.Count ?? 0, PageSize.Width, PageSize.Height, Viewport.Width, Viewport.Height);

    protected override Size MeasureOverride(Size availableSize)
    {
        var g = Grid;
        return new Size(g.Width, g.Height);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ReportProperty || change.Property == ZoomProperty) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Desk, new Rect(Bounds.Size));
        if (Report is not { } report) return;
        var size = PageSize;
        var g = Grid;
        float scale = (float)PrintPreviewLayout.PixelsPerPoint(Zoom);
        for (int i = 0; i < g.Pages.Count; i++)
        {
            var page = new Rect(g.Pages[i].X, g.Pages[i].Y, size.Width, size.Height);
            context.FillRectangle(Shadow, page.Translate(new Vector(ShadowOffset, ShadowOffset)));
            context.FillRectangle(Brushes.White, page);
            context.Custom(new PageDraw(page, report.Pages[i], scale));
            context.DrawRectangle(Border, page.Deflate(0.5));
        }
    }

    /// <summary>A page picture drawn straight onto the Skia canvas, scaled from points to pixels.</summary>
    sealed class PageDraw(Rect bounds, SKPicture picture, float scale) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) =>
            other is PageDraw o && o.Bounds == Bounds && ReferenceEquals(o.Picture, Picture) && o.Scale == Scale;
        SKPicture Picture => picture;
        float Scale => scale;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            canvas.Save();
            canvas.ClipRect(new SKRect((float)bounds.X, (float)bounds.Y, (float)bounds.Right, (float)bounds.Bottom));
            canvas.Translate((float)bounds.X, (float)bounds.Y);
            canvas.Scale(scale);
            canvas.DrawPicture(picture);
            canvas.Restore();
        }
    }
}
