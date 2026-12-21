// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Grt.App.Services;
using Grt.App.ViewModels;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's InnerBallistikShotGroupField: the target picture on the field color,
/// zoomed with the wheel and moved by dragging; a click places what the mode says (shot, reference point, point of
/// aim); points, the reference end points, the stats box and notes are dragged; Ctrl+wheel sizes the points; a
/// double-click on a note edits it. Drawn per group: size rectangle, SD circles, ES line, flyer tendency, weighted
/// center, shots with captions, point of aim, stats box and notes. The same drawing makes the saved picture at the
/// picture's own size.</summary>
public sealed class ShotGroupView : Control
{
    static ImmutableSolidColorBrush B(string hex, double alpha = 1) => PresetBrushes.Hex(hex, alpha);
    static ImmutablePen P(ImmutableSolidColorBrush brush, double width, ImmutableDashStyle? dash = null) =>
        PresetBrushes.Pen(brush, width, dash);
    static readonly ImmutableDashStyle RefDash = new([4, 3], 0), SizeDash = new([3, 3], 0), FlyerDash = new([2, 3], 0);
    static readonly IBrush Field = B(ShotGroup.FieldColor);
    static readonly ImmutableSolidColorBrush White = B("#ffffff");
    static readonly IBrush HintBg = B("#000000", 0.6), BoxBg = B("#000000", 0.65);
    const double Slop = 3;   // screen pixels a press may move and still be a click

    ShotGroupViewModel? _vm;
    ShotGroupPicture? _shown;   // the picture the bitmap and the fit belong to
    Bitmap? _bitmap;
    double _zoom = 1;
    Vector _offset;

    enum DragKind { None, Pan, Point, RefPoint, Stats, Note, Corner, StatsCorner }
    DragKind _drag;
    int _dragIndex, _dragCorner;
    Point _cornerStart;   // the grabbed note corner at the press, normalised
    int _hoverNote = -1;  // the selected group's note under the mouse: it shows its corner grabs
    bool _hoverStats;     // the mouse is over the selected group's stats box: it shows its corner grabs
    int _hoverRef = -1;   // the reference end point (0 or 1) under the mouse: it shows its grab
    Rect _statsStart;     // the stats box at the press of a corner drag, in picture pixels
    double _statsSizeStart;   // the sheet's stats text size at that press
    const double Grab = 7;   // screen pixels around a note corner that take the mouse
    Point _press, _last;
    bool _moved;

    public ShotGroupView()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    /// <summary>True while the picture's bitmap is made (tests).</summary>
    internal bool HasBitmap => _bitmap != null;

    /// <summary>Screen pixels per picture pixel.</summary>
    public double Zoom => _zoom;

    // The view model is followed only while the view is shown: one that outlives it (a re-templated tab, another
    // project) doesn't keep it alive.
    bool _attached, _released;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null && _attached) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as ShotGroupViewModel;
        if (_vm != null && _attached) _vm.PropertyChanged += OnVmChanged;
        Sync();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        Sync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        // the bitmap is made again when shown again; the zoom and position stay
        _bitmap?.Dispose();
        _bitmap = null;
        _released = true;
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        Sync();
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_shown != null && e.PreviousSize.Width <= 0) Fit();
    }

    /// <summary>Makes the bitmap of a new picture and fits it into the field.</summary>
    void Sync()
    {
        var pic = Drawable(_vm?.Sheet.Picture);
        if (ReferenceEquals(pic, _shown))
        {
            if (_released && _attached && pic is not null) _bitmap = Decode(pic);   // shown again after a detach
            _released &= !_attached;
            return;
        }
        var sameSize = pic != null && _shown != null && pic.Width == _shown.Width && pic.Height == _shown.Height;
        _shown = pic;
        _released = false;
        _bitmap?.Dispose();
        _bitmap = pic is null ? null : Decode(pic);
        if (!sameSize) Place();
    }

    /// <summary>The sheet's picture, or null when its size (from the file) is not at least one pixel a side.</summary>
    static ShotGroupPicture? Drawable(ShotGroupPicture? p) => p is { Width: >= 1, Height: >= 1 } ? p : null;

    /// <summary>A file number in range: <paramref name="fallback"/> when it isn't finite.</summary>
    static double Sane(double v, double lo, double hi, double fallback) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;

    // the stats text's size factor (the file's statisticSize)
    static double StatScale(ShotGroupSheet s) =>
        Sane(s.StatisticSize, ShotGroupViewModel.MinStatisticSize, ShotGroupViewModel.MaxStatisticSize, 1);

    internal static Bitmap? Decode(ShotGroupPicture pic)
    {
        try
        {
            using var data = new MemoryStream(pic.Data);
            return new Bitmap(data);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>The whole picture in view, centered.</summary>
    public void Fit()
    {
        Place();
        InvalidateVisual();
    }

    void Place()
    {
        if (_shown is not { } p || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        _zoom = Math.Min(Bounds.Width / p.Width, Bounds.Height / p.Height) * 0.95;
        _offset = new Vector((Bounds.Width - p.Width * _zoom) / 2, (Bounds.Height - p.Height * _zoom) / 2);
    }

    /// <summary>A screen point as normalized picture coordinates.</summary>
    public Point ToPicture(Point screen) =>
        _shown is { } p ? new Point((screen.X - _offset.X) / _zoom / p.Width, (screen.Y - _offset.Y) / _zoom / p.Height) : default;

    /// <summary>Normalised picture coordinates on screen.</summary>
    public Point ToScreen(double x, double y) =>
        _shown is { } p ? new Point(_offset.X + x * p.Width * _zoom, _offset.Y + y * p.Height * _zoom) : default;

    // ---- drawing -------------------------------------------------------------------------------------------------------

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Field, new Rect(Bounds.Size));
        if (_vm is not { } vm) return;
        Sync();   // a sheet switched without a notification of its own
        if (_shown != null)
            using (ctx.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_offset.X, _offset.Y)))
                Draw(ctx, vm, _bitmap, 1 / _zoom);
        DrawGrabs(ctx, vm);
        if (vm.Sheet.ShowQuickHelp || _shown is null)
        {
            var t = Text(vm.Hint, White, 13);
            var r = new Rect(0, 0, Bounds.Width, t.Height + 10);
            ctx.FillRectangle(HintBg, r);
            ctx.DrawText(t, new Point(Math.Max(4, (Bounds.Width - t.Width) / 2), 5));
        }
    }

    static FormattedText Text(string s, IBrush brush, double size, FontWeight weight = FontWeight.Normal, FontFamily? font = null) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(font ?? FontFamily.Default, FontStyle.Normal, weight), Sane(size, 1, 4096, 12), brush);

    /// <summary>A note's font: the platform's own for "System" (GRT's default) or none.</summary>
    static FontFamily NoteFont(string name) =>
        string.IsNullOrWhiteSpace(name) || name == ShotNoteEditWindow.SystemFont ? FontFamily.Default : new FontFamily(name);

    /// <summary>Point radius in picture pixels: half the point size in mm at the group's scale, or 0.6 % of the picture
    /// without a scale.</summary>
    static double Radius(ShotGroupSheet s, ShotGroup? g)
    {
        double big = Math.Max(s.Picture!.Width, s.Picture.Height), mm = s.MmPerPixelOf(g);
        return Sane(mm > 0 ? s.PointSize / 2 / mm : big * 0.006, 0.5, Math.Max(0.5, big), big * 0.006);
    }

    /// <summary>Everything in picture pixels; <paramref name="px"/> is one screen pixel in picture pixels (lines and
    /// text keep their size on screen). The report's picture (ShotGroupPrint) draws the same.</summary>
    internal static void Draw(DrawingContext ctx, ShotGroupViewModel vm, Bitmap? bitmap, double px)
    {
        var s = vm.Sheet;
        var pic = s.Picture!;
        var full = new Rect(0, 0, pic.Width, pic.Height);
        if (bitmap != null) ctx.DrawImage(bitmap, full);
        if (s.DarkenImageAlpha > 0) ctx.FillRectangle(B("#000000", Sane(s.DarkenImageAlpha, 0, 1, 0)), full);

        double lw = 1.5 * px, fs = 12 * px * StatScale(s);

        // the selected group's reference distance: a dashed line between the two points
        var rf = s.ReferenceOf(vm.Group);
        if (rf.X1 != rf.X2 || rf.Y1 != rf.Y2)
        {
            Point a = new(rf.X1 * pic.Width, rf.Y1 * pic.Height), b = new(rf.X2 * pic.Width, rf.Y2 * pic.Height);
            var pen = P(White, lw, RefDash);
            ctx.DrawLine(pen, a, b);
            foreach (var e in new[] { a, b }) ctx.DrawEllipse(null, P(White, lw), e, 4 * px, 4 * px);
            if (rf.DistanceMm > 0)
            {
                var t = Text(vm.Length(rf.DistanceMm), White, fs);
                ctx.DrawText(t, new Point((a.X + b.X) / 2 - t.Width / 2, (a.Y + b.Y) / 2 - t.Height - 3 * px));
            }
        }

        for (var gi = 0; gi < s.Groups.Count; gi++)
        {
            var g = s.Groups[gi];
            var selected = gi == vm.GroupIndex;
            var color = B(g.Color);
            var r = Radius(s, g);
            var st = ShotGroupStats.Of(s, g);
            if (st != null) DrawAnalysis(ctx, g, st, lw, fs, color);

            for (var i = 0; i < g.Points.Count; i++)
            {
                var p = g.Points[i];
                var c = new Point(p.X * pic.Width, p.Y * pic.Height);
                var isSel = selected && i == vm.PointIndex;
                if (p.PointOfAim)
                {
                    if (!g.ShowPoa && !isSel) continue;
                    var poa = P(B(ShotGroup.PoaColor), lw * 1.5);
                    ctx.DrawEllipse(null, poa, c, r, r);
                    ctx.DrawLine(poa, c - new Vector(r * 1.6, 0), c + new Vector(r * 1.6, 0));
                    ctx.DrawLine(poa, c - new Vector(0, r * 1.6), c + new Vector(0, r * 1.6));
                }
                else
                {
                    var hex = p.Flyer ? ShotGroup.FlyerColor : p.ForeColor;
                    ctx.DrawEllipse(B(hex, 0.55), P(B(hex), lw), c, r, r);
                    if (g.ShowPointCaption && p.Caption.Length > 0)
                    {
                        var t = Text(p.Caption, B(g.ForeColor), Math.Max(fs * 0.8, r));
                        ctx.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
                    }
                }
                if (isSel) ctx.DrawEllipse(null, P(White, lw * 1.5), c, r + 3 * px, r + 3 * px);
            }

            if (st != null && g.ShowStatsText) DrawStatsBox(ctx, vm, g, pic, fs, lw, color);
            foreach (var n in g.Notes) DrawNote(ctx, vm, g, n, pic, px);
        }
    }

    static void DrawAnalysis(DrawingContext ctx, ShotGroup g, ShotGroupStats st, double lw, double fs, ImmutableSolidColorBrush color)
    {
        var centre = new Point(st.CenterX, st.CenterY);
        if (g.ShowSizeRect && st.Count > 1)
            ctx.DrawRectangle(null, P(color, lw, SizeDash), new Rect(st.MinX, st.MinY, st.WidthPx, st.HeightPx));
        var sdBrush = B(ShotGroup.SdColor);
        foreach (var (on, k) in new[] { (g.ShowSd1, 1), (g.ShowSd2, 2), (g.ShowSd3, 3) })
        {
            if (!on || st.SdPx <= 0) continue;
            ctx.DrawEllipse(null, P(sdBrush, lw), centre, st.SdPx * k, st.SdPx * k);
            var t = Text($"{k}SD", sdBrush, fs * 0.8);
            ctx.DrawText(t, new Point(st.CenterX - t.Width / 2, st.CenterY - st.SdPx * k - t.Height));
        }
        if (g.ShowEs && st.Count > 1)
        {
            var (ax, ay) = st.Hits[st.EsA];
            var (bx, by) = st.Hits[st.EsB];
            ctx.DrawLine(P(B(ShotGroup.EsColor), lw), new Point(ax, ay), new Point(bx, by));
        }
        if (g.ShowFlyerTendency && st.MeanRadiusPx > 0)
        {
            var rf = st.MeanRadiusPx * Math.PI / 2;
            ctx.DrawEllipse(null, P(B(ShotGroup.FlyerColor), lw, FlyerDash), centre, rf, rf);
        }
        var cross = P(color, lw);
        var arm = 6 * lw;
        ctx.DrawLine(cross, centre - new Vector(arm, 0), centre + new Vector(arm, 0));
        ctx.DrawLine(cross, centre - new Vector(0, arm), centre + new Vector(0, arm));
    }

    /// <summary>The stats box's rectangle in picture pixels.</summary>
    static Rect StatsBox(ShotGroupViewModel vm, ShotGroup g, ShotGroupPicture pic, double fs, out List<FormattedText[]> cells,
        out FormattedText title, out double[] widths, out double rowH, IBrush? color = null)
    {
        color ??= White;
        title = Text(g.Name, color, fs, FontWeight.Bold);
        cells = vm.RowsOf(g).Select(r => new[] { r.Caption, r.Length, r.Moa, r.Mil }
            .Select((c, i) => Text(c, i == 0 ? color : White, fs)).ToArray()).ToList();
        widths = new double[4];
        foreach (var row in cells)
            for (var i = 0; i < 4; i++) widths[i] = Math.Max(widths[i], row[i].Width);
        rowH = title.Height;
        var pad = fs * 0.5;
        var w = Math.Max(title.Width, widths.Sum() + pad * 3) + pad * 2;
        var h = rowH * (cells.Count + 1) + pad * 2;
        return new Rect(Sane(g.StatsTextLeft, -1, 2, 0) * pic.Width, Sane(g.StatsTextTop, -1, 2, 0) * pic.Height, w, h);
    }

    static void DrawStatsBox(DrawingContext ctx, ShotGroupViewModel vm, ShotGroup g, ShotGroupPicture pic, double fs, double lw,
        ImmutableSolidColorBrush color)
    {
        var box = StatsBox(vm, g, pic, fs, out var cells, out var title, out var widths, out var rowH, color);
        var pad = fs * 0.5;
        ctx.DrawRectangle(BoxBg, P(color, lw), box);
        ctx.DrawText(title, new Point(box.X + pad, box.Y + pad));
        for (var r = 0; r < cells.Count; r++)
        {
            var x = box.X + pad;
            var y = box.Y + pad + rowH * (r + 1);
            for (var i = 0; i < 4; i++)
            {
                // caption left, values right-aligned in their columns
                var t = cells[r][i];
                ctx.DrawText(t, new Point(i == 0 ? x : x + widths[i] - t.Width, y));
                x += widths[i] + pad;
            }
        }
    }

    static void DrawNote(DrawingContext ctx, ShotGroupViewModel vm, ShotGroup g, ShotNote n, ShotGroupPicture pic, double px)
    {
        var rect = new Rect(n.X * pic.Width, n.Y * pic.Height, Math.Max(1, n.W * pic.Width), Math.Max(1, n.H * pic.Height));
        ctx.DrawRectangle(B(n.BackColor, Sane(n.Alpha, 0, 1, 1)), n.Border > 0 ? P(B(n.BorderColor), Math.Min(n.Border, 100) * px) : null, rect);
        var t = Text(vm.NoteText(g, n), B(n.ForeColor), Sane(n.TextSize, 1, 400, 12) * px, font: NoteFont(n.TextFont));
        t.MaxTextWidth = Math.Max(1, rect.Width - 8 * px);
        t.MaxTextHeight = Math.Max(1, rect.Height - 4 * px);
        ctx.DrawText(t, new Point(rect.X + 4 * px, rect.Y + 2 * px));
    }

    /// <summary>The corners of a note on screen: 0 top-left, 1 top-right, 2 bottom-right, 3 bottom-left.</summary>
    Point[] Corners(ShotNote n) =>
        [ToScreen(n.X, n.Y), ToScreen(n.X + n.W, n.Y), ToScreen(n.X + n.W, n.Y + n.H), ToScreen(n.X, n.Y + n.H)];

    /// <summary>The selected group's stats box on screen (as hit and drawn), or null when it isn't shown.</summary>
    internal Rect? StatsBoxPx(ShotGroupViewModel vm)
    {
        if (_shown is not { } pic || vm.Group is not { ShowStatsText: true } g || vm.Stats == null) return null;
        return StatsBox(vm, g, pic, 12 / _zoom * StatScale(vm.Sheet), out _, out _, out _, out _);
    }

    /// <summary>The corners of a rectangle in picture pixels, on screen: 0 top-left, 1 top-right, 2 bottom-right,
    /// 3 bottom-left.</summary>
    internal Point[] Corners(Rect r)
    {
        Point S(Point p) => new(p.X * _zoom + _offset.X, p.Y * _zoom + _offset.Y);
        return [S(r.TopLeft), S(r.TopRight), S(r.BottomRight), S(r.BottomLeft)];
    }

    /// <summary>The selected group's two reference end points on screen, or null while the reference is not
    /// set (both points at the same place: nothing is drawn, nothing to grab).</summary>
    internal Point[]? RefPoints(ShotGroupViewModel vm)
    {
        if (_shown is null) return null;
        var r = vm.Sheet.ReferenceOf(vm.Group);
        return r.X1 == r.X2 && r.Y1 == r.Y2 ? null : [ToScreen(r.X1, r.Y1), ToScreen(r.X2, r.Y2)];
    }

    /// <summary>The corner grabs shown, on screen: the selected group's note or stats box under the mouse (or whose
    /// corner is being dragged), never just because a note is selected; the reference end point under the
    /// mouse or being dragged. On screen only, never saved.</summary>
    internal List<Point[]> Grabs(ShotGroupViewModel vm)
    {
        var grabs = new List<Point[]>();
        if (_shown is null) return grabs;
        var rp = _drag == DragKind.RefPoint ? _dragIndex : _hoverRef;
        if (rp is 0 or 1 && RefPoints(vm) is { } refs) grabs.Add([refs[rp]]);
        if (vm.Group is not { } g) return grabs;
        var note = _drag == DragKind.Corner ? _dragIndex : _hoverNote;
        if (note >= 0 && note < g.Notes.Count) grabs.Add(Corners(g.Notes[note]));
        if ((_hoverStats || _drag == DragKind.StatsCorner) && StatsBoxPx(vm) is { } box) grabs.Add(Corners(box));
        return grabs;
    }

    void DrawGrabs(DrawingContext ctx, ShotGroupViewModel vm)
    {
        foreach (var corners in Grabs(vm))
            foreach (var c in corners)
                ctx.DrawRectangle(White, P(B("#000000"), 1), new Rect(c.X - 4, c.Y - 4, 8, 8));
    }

    /// <summary>The picture at its own size with everything drawn on it; PNG (with GRTMultiPlatform as Software) or
    /// JPEG for .jpg/.jpe/.jpeg. Lines and text are scaled to the picture (as on a 1000-pixel-wide view).</summary>
    public static void WritePicture(ShotGroupViewModel vm, string path)
    {
        if (vm.Sheet.Picture is not { } pic) return;
        using var bitmap = Canvas(pic.Width, pic.Height);
        using (var source = Decode(pic))
        using (var ctx = bitmap.CreateDrawingContext())
            Draw(ctx, vm, source, Math.Max(1, Math.Max(pic.Width, pic.Height) / 1000.0));
        Save(bitmap, path);
    }

    /// <summary>The Shot group tab's "current view &amp; zoom (cropped)": the field as shown, without the hint line.</summary>
    public void WriteView(string path)
    {
        if (_vm is not { } vm || _shown is null) return;
        var size = new PixelSize(Math.Max(1, (int)Math.Round(Bounds.Width)), Math.Max(1, (int)Math.Round(Bounds.Height)));
        using var bitmap = new RenderTargetBitmap(size);
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.FillRectangle(Field, new Rect(0, 0, size.Width, size.Height));
            using (ctx.PushTransform(Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_offset.X, _offset.Y)))
                Draw(ctx, vm, _bitmap, 1 / _zoom);
        }
        Save(bitmap, path);
    }

    /// <summary>The Shot group tab's "current zoom": the whole picture at the view's zoom.</summary>
    public void WriteZoomed(string path)
    {
        if (_vm is not { } vm || _shown is not { } pic) return;
        using var bitmap = Canvas(Math.Max(1, Math.Round(pic.Width * _zoom)), Math.Max(1, Math.Round(pic.Height * _zoom)));
        using (var ctx = bitmap.CreateDrawingContext())
        using (ctx.PushTransform(Matrix.CreateScale(_zoom, _zoom)))
            Draw(ctx, vm, _bitmap, 1 / _zoom);
        Save(bitmap, path);
    }

    const double MaxPixels = 100e6;

    /// <summary>The bitmap a picture is saved from: 1 to DrawingExport.MaxPx pixels a side and at most 100 megapixels,
    /// else an IOException saying so (the save commands show it as a write error rather than crash on a surface Skia
    /// can't make).</summary>
    static RenderTargetBitmap Canvas(double width, double height)
    {
        if (!(width >= 1 && height >= 1 && width <= DrawingExport.MaxPx && height <= DrawingExport.MaxPx && width * height <= MaxPixels))
            throw new IOException(Strings.Format("Sg_PictureSize", Math.Round(width), Math.Round(height),
                DrawingExport.MaxPx.ToString(CultureInfo.InvariantCulture)));
        try { return new RenderTargetBitmap(new PixelSize((int)Math.Round(width), (int)Math.Round(height))); }
        catch (Exception e) when (e is InvalidOperationException or OutOfMemoryException or ArgumentException)
        {
            throw new IOException(e.Message, e);
        }
    }

    /// <summary>PNG with GRTMultiPlatform as Software, JPEG (quality 90) for .jpg / .jpe / .jpeg.</summary>
    static void Save(RenderTargetBitmap bitmap, string path)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, PngBitmapEncoderOptions.Default);
        AtomicFile.WriteAllBytes(path, Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpe" or ".jpeg"
            ? PictureFile.Jpeg(png.ToArray(), 90)
            : PngText.With(png.ToArray(), "Software", BuildInfo.WindowTitle));
    }

    // ---- mouse -------------------------------------------------------------------------------------------------------

    /// <summary>What lies under a screen point, topmost first: a point of the selected group, a point of another
    /// group, an end point of the selected group's reference distance, a corner of one of the selected
    /// group's notes, such a note, a corner of the selected group's stats box, that box.</summary>
    (DragKind Kind, int Group, int Index, int Corner) HitTest(Point screen)
    {
        if (_vm is not { } vm || _shown == null) return (DragKind.None, -1, -1, -1);
        var s = vm.Sheet;
        bool Grabbed(Point p) => Math.Abs(p.X - screen.X) <= Grab && Math.Abs(p.Y - screen.Y) <= Grab;
        int Near(ShotGroup g)
        {
            var r = Math.Max(Radius(s, g) * _zoom, 6);
            for (var i = g.Points.Count - 1; i >= 0; i--)
            {
                var c = ToScreen(g.Points[i].X, g.Points[i].Y);
                if ((!g.Points[i].PointOfAim || g.ShowPoa) && Math.Abs(c.X - screen.X) <= r && Math.Abs(c.Y - screen.Y) <= r
                    && Point.Distance(c, screen) <= r)
                    return i;
            }
            return -1;
        }
        if (vm.Group is { } sel && Near(sel) is >= 0 and var pi) return (DragKind.Point, vm.GroupIndex, pi, -1);
        for (var gi = s.Groups.Count - 1; gi >= 0; gi--)
            if (gi != vm.GroupIndex && Near(s.Groups[gi]) is >= 0 and var i) return (DragKind.Point, gi, i, -1);
        if (RefPoints(vm) is { } refs)
            for (var i = 0; i < 2; i++)
                if (Grabbed(refs[i])) return (DragKind.RefPoint, vm.GroupIndex, i, -1);
        if (vm.Group is { } ng)
        {
            for (var i = ng.Notes.Count - 1; i >= 0; i--)
            {
                var corners = Corners(ng.Notes[i]);
                for (var c = 0; c < 4; c++)
                    if (Grabbed(corners[c])) return (DragKind.Corner, vm.GroupIndex, i, c);
            }
            for (var i = ng.Notes.Count - 1; i >= 0; i--)
            {
                var n = ng.Notes[i];
                if (new Rect(ToScreen(n.X, n.Y), ToScreen(n.X + n.W, n.Y + n.H)).Contains(screen))
                    return (DragKind.Note, vm.GroupIndex, i, -1);
            }
        }
        if (StatsBoxPx(vm) is { } box)
        {
            var corners = Corners(box);
            for (var c = 0; c < 4; c++)
                if (Grabbed(corners[c])) return (DragKind.StatsCorner, vm.GroupIndex, 0, c);
            if (box.Contains(ToPicturePx(screen))) return (DragKind.Stats, vm.GroupIndex, 0, -1);
        }
        return (DragKind.None, -1, -1, -1);
    }

    static Cursor? _nwse, _nesw, _move;

    /// <summary>The diagonal resize cursor for a note or stats box corner, the move cursor on a reference end point,
    /// nothing elsewhere; the grabs of the note, stats box or reference end point under the mouse.</summary>
    void Hover(Point screen)
    {
        var (kind, _, index, corner) = _shown is null ? (DragKind.None, -1, -1, -1) : HitTest(screen);
        Cursor = kind switch
        {
            DragKind.Corner or DragKind.StatsCorner => corner is 0 or 2
                ? _nwse ??= new Cursor(StandardCursorType.TopLeftCorner)
                : _nesw ??= new Cursor(StandardCursorType.TopRightCorner),
            DragKind.RefPoint => _move ??= new Cursor(StandardCursorType.SizeAll),
            _ => null,
        };
        var hover = kind is DragKind.Note or DragKind.Corner ? index : -1;
        var stats = kind is DragKind.Stats or DragKind.StatsCorner;
        var rp = kind == DragKind.RefPoint ? index : -1;
        if (hover == _hoverNote && stats == _hoverStats && rp == _hoverRef) return;
        (_hoverNote, _hoverStats, _hoverRef) = (hover, stats, rp);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_drag != DragKind.None) return;
        Cursor = null;
        if (_hoverNote < 0 && !_hoverStats && _hoverRef < 0) return;
        (_hoverNote, _hoverStats, _hoverRef) = (-1, false, -1);
        InvalidateVisual();
    }

    Point ToPicturePx(Point screen) => new((screen.X - _offset.X) / _zoom, (screen.Y - _offset.Y) / _zoom);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_vm is not { } vm) return;
        var pt = e.GetCurrentPoint(this);
        _press = _last = pt.Position;
        _moved = false;
        _drag = DragKind.Pan;
        e.Pointer.Capture(this);
        if (!pt.Properties.IsLeftButtonPressed || _shown is null) return;
        var (kind, group, index, corner) = HitTest(pt.Position);
        if (kind is DragKind.Note or DragKind.Corner && e.ClickCount == 2)
        {
            _drag = DragKind.None;
            vm.EditNoteAtAsync(index).Forget();
            return;
        }
        if (kind == DragKind.Point) vm.Select(group, index);
        if (kind is DragKind.Note or DragKind.Corner) vm.NoteSelection = index;
        if (kind == DragKind.Corner && vm.Group is { } cg)
        {
            var n = cg.Notes[index];
            (_dragCorner, _cornerStart) = (corner, new Point(corner is 0 or 3 ? n.X : n.X + n.W, corner is 0 or 1 ? n.Y : n.Y + n.H));
        }
        if (kind == DragKind.StatsCorner && StatsBoxPx(vm) is { } box)
            (_dragCorner, _statsStart, _statsSizeStart) = (corner, box, StatScale(vm.Sheet));
        if (kind != DragKind.None) (_drag, _dragIndex) = (kind, index);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_drag == DragKind.None)
        {
            Hover(p);
            return;
        }
        if (_vm is not { } vm) return;
        if (!_moved && Point.Distance(p, _press) <= Slop) return;
        if (!_moved && _drag != DragKind.Pan) vm.BeginDrag();
        _moved = true;
        var d = p - _last;
        _last = p;
        var n = ToPicture(p);
        var pic = _shown;
        switch (_drag)
        {
            case DragKind.Pan:
                _offset += d;
                InvalidateVisual();
                break;
            case DragKind.Point:
                vm.MovePoint(_dragIndex, n.X, n.Y);
                break;
            case DragKind.RefPoint:
                vm.MoveReferencePoint(_dragIndex, n.X, n.Y);
                break;
            case DragKind.Stats when vm.Group is { } g && pic != null:
                vm.MoveStatsBox(g.StatsTextLeft + d.X / _zoom / pic.Width, g.StatsTextTop + d.Y / _zoom / pic.Height);
                break;
            case DragKind.Note when vm.Group is { } g && pic != null && _dragIndex < g.Notes.Count:
                var note = g.Notes[_dragIndex];
                vm.MoveNote(_dragIndex, note.X + d.X / _zoom / pic.Width, note.Y + d.Y / _zoom / pic.Height);
                break;
            case DragKind.Corner when vm.Group is { } g && pic != null && _dragIndex < g.Notes.Count:
                var moved = p - _press;
                vm.ResizeNote(_dragIndex, _dragCorner,
                    _cornerStart.X + moved.X / _zoom / pic.Width, _cornerStart.Y + moved.Y / _zoom / pic.Height);
                break;
            case DragKind.StatsCorner when vm.Group != null && pic != null:
                ResizeStats(vm, pic, (p - _press) / _zoom);
                break;
        }
    }

    /// <summary>A stats box corner moved by <paramref name="moved"/> picture pixels since the press: the text size
    /// follows the box (the mean of its width and height change) and the opposite corner stays.</summary>
    void ResizeStats(ShotGroupViewModel vm, ShotGroupPicture pic, Vector moved)
    {
        var b = _statsStart;
        var c = _dragCorner;
        var w = Math.Max(0, b.Width + (c is 0 or 3 ? -moved.X : moved.X));
        var h = Math.Max(0, b.Height + (c is 0 or 1 ? -moved.Y : moved.Y));
        var size = Math.Clamp(_statsSizeStart * (w / b.Width + h / b.Height) / 2,
            ShotGroupViewModel.MinStatisticSize, ShotGroupViewModel.MaxStatisticSize);
        var k = size / _statsSizeStart;
        var left = c is 0 or 3 ? b.Right - b.Width * k : b.Left;
        var top = c is 0 or 1 ? b.Bottom - b.Height * k : b.Top;
        vm.ResizeStatsBox(size, left / pic.Width, top / pic.Height);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var (kind, moved) = (_drag, _moved);
        _drag = DragKind.None;   // first, so the capture-lost below is not taken for an interrupted drag
        e.Pointer.Capture(null);
        if (_vm is not { } vm) return;
        if (moved)
        {
            if (kind != DragKind.Pan) vm.EndDrag();
            return;
        }
        if (kind == DragKind.Pan && e.InitialPressMouseButton == MouseButton.Left && _shown != null)
        {
            var n = ToPicture(e.GetPosition(this));
            if (n.X is >= 0 and <= 1 && n.Y is >= 0 and <= 1) vm.Click(n.X, n.Y);
        }
    }

    /// <summary>The mouse was taken mid-drag (Alt+Tab, a dialog): the drag ends where it got to.</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        var kind = _drag;
        _drag = DragKind.None;
        if (_moved && kind is not (DragKind.Pan or DragKind.None)) _vm?.EndDrag();
        _moved = false;
    }

    /// <summary>Wheel: zoom about the pointer; Ctrl+wheel: the point diameter.</summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_vm is not { } vm || _shown is null || e.Delta.Y == 0) return;
        var f = Math.Pow(1.15, Math.Sign(e.Delta.Y));
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            vm.ScalePointSize(Math.Pow(1.05, Math.Sign(e.Delta.Y)));
        else
            ZoomAt(e.GetPosition(this), f);
        e.Handled = true;
    }

    /// <summary>Zooms by <paramref name="factor"/> keeping the picture point under <paramref name="screen"/> still.</summary>
    public void ZoomAt(Point screen, double factor)
    {
        var z = Math.Clamp(_zoom * factor, 0.01, 40);
        var pic = ToPicturePx(screen);
        _zoom = z;
        _offset = new Vector(screen.X - pic.X * z, screen.Y - pic.Y * z);
        InvalidateVisual();
    }
}
