// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>GRT's cartridge drawing of a load's caliberfile: CartridgeDrawing lays it
/// out, this paints it in the active color preset's drawing colors (Default on paper), its texts at the diagram text size, and redraws when the caliberfile changes (a pick, a gun,
/// an undo). Zoom and Scroll show part of a larger layout (the large view); the panel leaves them at 1 and 0. Only the
/// cartridge (parts, center line, marker) and its dimension lines zoom and pan: the title, the values table and the
/// zoom icon are painted from the layout at the control's size, on top, where they are at zoom 1.</summary>
public sealed class CartridgeDrawingView : Control, IPresetColourKeys
{
    /// <summary>The preset keys it draws in, for the Appearance window's pick mode.</summary>
    public IReadOnlyList<string> PresetKeys => DrawnKeys;
    static readonly string[] DrawnKeys =
    [
        "color_diagram_energy", "color_diagram_pressure", "color_drawing_bg", "color_drawing_border",
        "color_drawing_case", "color_drawing_case_shot", "color_drawing_centerline", "color_drawing_chamber_line", "color_drawing_dimensions",
        "color_drawing_highlight", "color_drawing_projectile", "color_drawing_selected", "color_drawing_table_bg",
        "color_drawing_table_border", "color_drawing_text", "color_drawing_text_highlight",
        "color_drawing_text_label", "color_drawing_text_value"
    ];

    public static readonly StyledProperty<LoadDocument?> DocumentProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, LoadDocument?>(nameof(Document));
    public static readonly StyledProperty<bool> DimensioningProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(Dimensioning), true);
    public static readonly StyledProperty<bool> ValuesTableProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(ValuesTable), true);
    public static readonly StyledProperty<bool> Effect3DProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(Effect3D));
    public static readonly StyledProperty<bool> GlowProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(Glow));
    public static readonly StyledProperty<bool> ShowZoomIconProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(ShowZoomIcon));
    public static readonly StyledProperty<bool> ShowExportIconProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(ShowExportIcon));
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, double>(nameof(Zoom), 1);
    public static readonly StyledProperty<Point> ScrollProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, Point>(nameof(Scroll));

    public static readonly StyledProperty<bool> PrintProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(Print));
    public static readonly StyledProperty<UnitSet?> UnitsProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, UnitSet?>(nameof(Units));
    public static readonly StyledProperty<DrawingKind> KindProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, DrawingKind>(nameof(Kind));
    public static readonly StyledProperty<string?> SelectedColumnProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, string?>(nameof(SelectedColumn));
    public static readonly StyledProperty<bool> SheetProperty =
        AvaloniaProperty.Register<CartridgeDrawingView, bool>(nameof(Sheet));

    static CartridgeDrawingView() => AffectsRender<CartridgeDrawingView>(PrintProperty, DocumentProperty, DimensioningProperty,
        ValuesTableProperty, ShowZoomIconProperty, ShowExportIconProperty, ZoomProperty, ScrollProperty, UnitsProperty, Effect3DProperty, GlowProperty,
        KindProperty, SelectedColumnProperty, SheetProperty);

    public LoadDocument? Document { get => GetValue(DocumentProperty); set => SetValue(DocumentProperty, value); }
    /// <summary>Paper: the light preset's colors (white, dark lines) instead of the on-screen dark ones.</summary>
    public bool Print { get => GetValue(PrintProperty); set => SetValue(PrintProperty, value); }
    /// <summary>The load's display units: the values table and its caption follow them (metric when null).</summary>
    public UnitSet? Units { get => GetValue(UnitsProperty); set => SetValue(UnitsProperty, value); }
    public bool Dimensioning { get => GetValue(DimensioningProperty); set => SetValue(DimensioningProperty, value); }
    public bool ValuesTable { get => GetValue(ValuesTableProperty); set => SetValue(ValuesTableProperty, value); }
    /// <summary>View ▸ Cartridge Drawing ▸ 3D-effect; Glow/Shadow effect, which draws only with it.</summary>
    public bool Effect3D { get => GetValue(Effect3DProperty); set => SetValue(Effect3DProperty, value); }
    public bool Glow { get => GetValue(GlowProperty); set => SetValue(GlowProperty, value); }
    public bool ShowZoomIcon { get => GetValue(ShowZoomIconProperty); set => SetValue(ShowZoomIconProperty, value); }
    /// <summary>GRT's export corner icon left of the zoom icon (the main window's drawing): opens the image export.</summary>
    public bool ShowExportIcon { get => GetValue(ShowExportIconProperty); set => SetValue(ShowExportIconProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public Point Scroll { get => GetValue(ScrollProperty); set => SetValue(ScrollProperty, value); }
    /// <summary>The cartridge or its chamber (RenderCaliber_ChamberDrawing).</summary>
    public DrawingKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    /// <summary>The caliber column of the selected value row: its dimension label gets the selection frame.</summary>
    public string? SelectedColumn { get => GetValue(SelectedColumnProperty); set => SetValue(SelectedColumnProperty, value); }

    /// <summary>The large view: GRT's CAD sheet (CadSheet) of the cartridge or chamber, laid out at the zoomed size,
    /// so the frame, title block, drawing and values table zoom and pan together.</summary>
    public bool Sheet { get => GetValue(SheetProperty); set => SetValue(SheetProperty, value); }

    /// <summary>The sheet of the last render (Sheet mode); null otherwise or under 40 px.</summary>
    public CadSheetPicture? SheetPicture { get; private set; }

    /// <summary>GRT's navigator over a zoomed sheet: the whole sheet at a tenth of the view's size, top right, and the
    /// visible part in it; null at zoom 1 or off the sheet.</summary>
    public (Rect Area, Rect Draft)? Navigator => Sheet ? NavigatorRects(Bounds.Size, Math.Max(1, Zoom), Scroll) : null;

    /// <summary>GRT's mzarea and mzdraft, in whole pixels.</summary>
    public static (Rect Area, Rect Draft)? NavigatorRects(Size size, double zoom, Point scroll)
    {
        if (!(zoom > 1)) return null;
        static double I(double v) => Math.Truncate(v);
        double w = size.Width, h = size.Height;
        var area = new Rect(w - 10 - I(w / 10), 10, I(w / 10), I(h / 10));
        var draft = new Rect(I(area.X + scroll.X / zoom / 10), I(10 + scroll.Y / zoom / 10), I(w / zoom / 10), I(h / zoom / 10));
        return (area, draft);
    }

    /// <summary>The column of the label under the mouse; null over nothing.</summary>
    public string? HoverColumn { get; private set; }

    /// <summary>A dimension label was clicked (GRT's MouseDown → mSelectEntryList): its caliber column.</summary>
    public event EventHandler<string>? DimensionClicked;

    /// <summary>One painted dimension in control coordinates, in paint order: its label box and its Area, the label
    /// strip across the whole dimension or the angle arc's box.</summary>
    public readonly record struct DimensionLabel(string Column, Rect Box, Rect Area);

    /// <summary>The labels of the last render, for the hover and click hit test.</summary>
    public IReadOnlyList<DimensionLabel> Labels { get; private set; } = [];

    /// <summary>The link frames of the last render, on the Areas: the selected dimension's two rects, the hovered one's dashed one.</summary>
    public IReadOnlyList<(Rect Rect, bool Dashed)> LinkFrames { get; private set; } = [];

    /// <summary>The zoom icon was clicked: open the large view.</summary>
    public event EventHandler? ZoomRequested;

    /// <summary>The export icon was clicked: open the drawing image export.</summary>
    public event EventHandler? ExportRequested;

    /// <summary>The layout of the last render at the control's size: its title, values table and zoom icon (or the
    /// no-caliber message) are what is painted; null when the control was under 40 px.</summary>
    public CartridgePicture? Picture { get; private set; }

    /// <summary>The layout at the control's size × Zoom whose parts and dimensions are painted, shifted by −Scroll;
    /// the same object as Picture at zoom 1.</summary>
    public CartridgePicture? ZoomedPicture { get; private set; }

    /// <summary>The 3D/Glow marks painted for ZoomedPicture's parts; empty in flat mode.</summary>
    public IReadOnlyList<EffectMark> Effects { get; private set; } = [];

    /// <summary>One color preset's drawing colors: the active one on screen, Default (white, dark lines) on paper.
    /// Its lines are <paramref name="width"/> wide: 1 on screen, the pen size in the image export. With
    /// <paramref name="outlineParts"/> the cartridge parts are edged, not filled (GRT's flat drawing).</summary>
    sealed class Palette
    {
        readonly Grt.App.ViewModels.PresetColours _colours;
        public readonly ImmutableSolidColorBrush Bg;
        public readonly IPen BorderPen, DimPen, CentrePen, CentreCrossPen, MarkerPen, TablePen, IconPen, ChamberPen, ChamberDashPen;
        public readonly double Width;
        public readonly bool OutlineParts;

        public Palette(Grt.App.ViewModels.PresetColours colours, double width = 1, bool outlineParts = false)
        {
            _colours = colours;
            Width = width;
            OutlineParts = outlineParts;
            Bg = C("color_drawing_bg");
            BorderPen = new ImmutablePen(C("color_drawing_border"), width);
            DimPen = new ImmutablePen(C("color_drawing_dimensions"), width);
            // dashes are in pen widths (Avalonia), so a wider pen keeps the pattern's look
            CentrePen = new ImmutablePen(C("color_drawing_centerline"), width, new ImmutableDashStyle([8, 3, 2, 3], 0));
            CentreCrossPen = new ImmutablePen(C("color_drawing_centerline"), width);   // style 9's X at the arc centre
            MarkerPen = new ImmutablePen(C("color_drawing_highlight"), width);
            TablePen = new ImmutablePen(C("color_drawing_table_border"), width);
            IconPen = new ImmutablePen(C("color_drawing_text"), 1.5);
            ChamberPen = new ImmutablePen(C("color_drawing_chamber_line"), width);
            ChamberDashPen = new ImmutablePen(C("color_drawing_chamber_line"), width, new ImmutableDashStyle([3, 3], 0));
        }

        public ImmutableSolidColorBrush C(string key) => _colours.Brush(key);
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Grt.App.ViewModels.PresetColours, Palette> Palettes = new();

    /// <summary>Paper's colors (the light preset), or the active preset's on screen.</summary>
    static Palette PaletteFor(bool print) => Palettes.GetValue(PresetBrushes.For(print), c => new Palette(c));

    bool _attached;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _laid = null;   // the load may have changed while it was not listening
        Grt.App.ViewModels.ViewLook.Current.PropertyChanged += OnLookChanged;
        if (Document is { } d) d.ValueChanged += OnValueChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Grt.App.ViewModels.ViewLook.Current.PropertyChanged -= OnLookChanged;
        if (Document is { } d) d.ValueChanged -= OnValueChanged;
    }

    void OnLookChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        _laid = null;
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != DocumentProperty || !_attached) return;
        if (change.OldValue is LoadDocument old) old.ValueChanged -= OnValueChanged;
        if (change.NewValue is LoadDocument now) now.ValueChanged += OnValueChanged;
    }

    /// <summary>A caliberfile edit, a whole-section replace, or an undo/redo (section ""); may come from any thread.</summary>
    void OnValueChanged(LoadDocument doc, string section, string name)
    {
        if (section == "" || section.Equals("caliberfile", StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Increment(ref _revision);   // at once: a render before the post lays out the new values
            Dispatcher.UIThread.Post(InvalidateVisual);
        }
    }

    public bool IsOnZoomIcon(Point p) =>
        ShowZoomIcon && Picture?.ZoomIcon is { } b && b.Contains(new Pt(p.X, p.Y));   // the drawn rect

    public bool IsOnExportIcon(Point p) =>
        ShowExportIcon && Picture?.ExportIcon is { } b && b.Contains(new Pt(p.X, p.Y));

    /// <summary>The dimension under the point (first hit wins); null over nothing. A label box goes
    /// before every Area, since GRT's Area strips overlap the next lane's.</summary>
    public string? DimensionAt(Point p)
    {
        foreach (var l in Labels)
            if (l.Box.Contains(p)) return l.Column;
        foreach (var l in Labels)
            if (l.Area.Contains(p)) return l.Column;
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SetHover(DimensionAt(e.GetPosition(this)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHover(null);
    }

    void SetHover(string? column)
    {
        if (column == HoverColumn) return;
        HoverColumn = column;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || DimensionAt(e.GetPosition(this)) is not { } c) return;
        e.Handled = true;
        DimensionClicked?.Invoke(this, c);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var at = e.GetPosition(this);
        if (IsOnExportIcon(at))
        {
            e.Handled = true;
            ExportRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (!IsOnZoomIcon(at)) return;
        e.Handled = true;
        ZoomRequested?.Invoke(this, EventArgs.Empty);
    }

    // The last layout, kept: a hover, a selection or a scroll paints it again without laying out and
    // working out the 3D marks anew. It is laid out again when anything it is made from changes: the load's values
    // (_revision), the size, zoom, options, kind, text size or the colors the marks take.
    readonly record struct LayoutKey(LoadDocument? Doc, long Revision, double W, double H, double Z, DrawingOptions Options,
        DrawingKind Kind, bool Sheet, double TextScale, Rgb Case, Rgb Projectile, Rgb Bg, Rgb CaseShot);

    // labels unscrolled: Scroll moves them only
    sealed record Laid(LayoutKey Key, CartridgePicture Picture, CartridgePicture Zoomed, CadSheetPicture? Sheet,
        IReadOnlyList<DimensionLabel> Labels, IReadOnlyList<EffectMark> Effects);

    Laid? _laid;
    long _revision;

    // Not shown, it does not hear the load's changes: each render lays out afresh.
    LayoutKey KeyOf(LoadDocument? doc, double w, double h, double z, DrawingOptions options, Palette k) =>
        new(doc, _attached ? Interlocked.Read(ref _revision) : Interlocked.Increment(ref _revision), w, h, z, options, Kind, Sheet,
            PresetBrushes.TextScale, Rgb(k.C("color_drawing_case")), Rgb(k.C("color_drawing_projectile")), Rgb(k.Bg),
            Rgb(k.C("color_drawing_case_shot")));

    List<DimensionLabel> Scrolled(IReadOnlyList<DimensionLabel> labels) =>
        labels.Select(l => new DimensionLabel(l.Column, l.Box.Translate(-(Vector)Scroll), l.Area.Translate(-(Vector)Scroll))).ToList();

    public override void Render(DrawingContext ctx)
    {
        Picture = ZoomedPicture = null;
        SheetPicture = null;
        Effects = [];
        Labels = [];
        LinkFrames = [];
        double w = Bounds.Width, h = Bounds.Height;
        if (w < CartridgeDrawing.MinSize || h < CartridgeDrawing.MinSize) return;
        double z = Math.Max(1, Zoom);
        var doc = Document;
        var k = PaletteFor(Print);
        var options = new DrawingOptions(Dimensioning, ValuesTable, ShowZoomIcon, Units: Units,
            Effect3D: Effect3D, Glow: Glow, ExportIcon: ShowExportIcon);
        string? Var(string n) => doc?.GetVar("caliberfile", n);
        bool chamber = Kind != DrawingKind.Cartridge;
        // GRT's Cartridge Designer: the cartridge + chamber exist only as a CAD sheet
        if (Sheet || Kind == DrawingKind.CartridgeChamber)
        {
            RenderSheet(ctx, w, h, z, k, Var, KeyOf(doc, w, h, z, options, k));
            return;
        }
        CartridgePicture Lay(double lw, double lh) => Kind switch
        {
            DrawingKind.Chamber =>
                ChamberDrawing.Layout(Var, lw, lh, options with { ValuesTable = false, ZoomIcon = false, ExportIcon = false }, MeasureScaled),
            // flat like the chamber (no 3D/glow paint); the zoom icon as ShowZoomIcon says: the main pane's tab has
            // the cartridge tab's icon, GRT's DB window none
            DrawingKind.ChamberPanel => ChamberPanel.Layout(Var, lw, lh,
                options with { Effect3D = false, Glow = false }, MeasureScaled),
            _ => CartridgeDrawing.Layout(Var, lw, lh, options, MeasureScaled),
        };
        var key = KeyOf(doc, w, h, z, options, k);
        if (_laid?.Key != key)
        {
            var lp = Lay(w, h);
            // the same layout at zoom 1, so the panel paints exactly what one layout gives
            var lzp = z == 1 ? lp : Lay(w * z, h * z);
            _laid = new Laid(key, lp, lzp, null,
                lzp.Dimensions.Select(d => new DimensionLabel(d.Column, R(d.LabelBox(MeasureScaled)), R(d.Area(MeasureScaled)))).ToList(),
                Effect3D && !lp.NoCaliber && !chamber
                    ? CartridgeEffects.Paint(lzp, Rgb(k.C("color_drawing_case")), Rgb(k.C("color_drawing_projectile")),
                        Rgb(k.Bg), Glow, w * z, Rgb(k.C("color_drawing_case_shot")))
                    : []);
        }
        var p = Picture = _laid.Picture;
        var zp = ZoomedPicture = _laid.Zoomed;
        Labels = Scrolled(_laid.Labels);
        LinkFrames = Frames(Labels, SelectedColumn, HoverColumn);
        Effects = _laid.Effects;
        var all = new Rect(0, 0, w, h);
        using (ctx.PushClip(all))
        {
            ctx.FillRectangle(k.Bg, all);
            if (!p.NoCaliber)
                using (ctx.PushTransform(Matrix.CreateTranslation(-Scroll.X, -Scroll.Y)))
                {
                    if (chamber) PaintChamber(ctx, zp, k);
                    else PaintCartridge(ctx, zp, k, Effects);
                }
            PaintLink(ctx, LinkFrames, k);
            PaintFixed(ctx, p, w, h, k, TitleLine2(Kind, p.Standard, Units));
            if (chamber && !p.NoCaliber && p.Geometry is null)
            {
                var t = Text(Strings.Get("Drawing_NoChamber"), k.C("color_drawing_text"), CartridgeDrawing.TextSize);
                ctx.DrawText(t, new Point(w / 2 - t.Width / 2, h / 2 - t.Height / 2));
            }
        }
        ctx.DrawRectangle(null, k.BorderPen, all.Deflate(0.5));
    }

    /// <summary>The CAD sheet at the zoomed size, shifted by −Scroll: frame, title block, the drawing (in its own
    /// units under the sheet's scale, clipped to the drawing area), the values table; then the link frames, the
    /// no-caliber/no-chamber message and the navigator, at the view's size.</summary>
    void RenderSheet(DrawingContext ctx, double w, double h, double z, Palette k, Func<string, string?> var, LayoutKey key)
    {
        bool chamber = Kind is DrawingKind.Chamber or DrawingKind.ChamberPanel;
        if (_laid?.Key != key)
        {
            var kind = Kind == DrawingKind.CartridgeChamber ? Kind : chamber ? DrawingKind.Chamber : DrawingKind.Cartridge;
            var ls = CadSheet.Layout(var, kind, w * z, h * z, Units, CadWord, MeasureScaled);
            var ld = ls.Drawing;
            double la = ls.A12;
            var lo = ls.DrawingOrigin;
            Rect View(Box b) => new(lo.X + la * b.X, lo.Y + la * b.Y, la * b.W, la * b.H);
            _laid = new Laid(key, ld, ld, ls,
                ld.Dimensions.Concat(ls.Chamber.Dimensions).Select(x => new DimensionLabel(x.Column,
                    View(x.LabelBox(MeasureScaled)), View(x.Area(MeasureScaled)))).ToList(),
                Effect3D && !chamber && ld.Parts.Count > 0
                    ? CartridgeEffects.Paint(ld, Rgb(k.C("color_drawing_case")), Rgb(k.C("color_drawing_projectile")),
                        Rgb(k.Bg), Glow, ls.Area.W / la, Rgb(k.C("color_drawing_case_shot")))
                    : []);
        }
        var s = SheetPicture = _laid.Sheet!;
        Picture = ZoomedPicture = _laid.Picture;
        Labels = Scrolled(_laid.Labels);
        LinkFrames = Frames(Labels, SelectedColumn, HoverColumn);
        Effects = _laid.Effects;
        var all = new Rect(0, 0, w, h);
        using (ctx.PushClip(all))
        {
            ctx.FillRectangle(k.Bg, all);
            using (ctx.PushTransform(Matrix.CreateTranslation(-Scroll.X, -Scroll.Y)))
                PaintSheet(ctx, s, chamber, k, k, Effects);
            PaintLink(ctx, LinkFrames, k);
            if (s.NoCaliber || s.NoChamber)
            {
                var t = Text(Strings.Get(s.NoCaliber ? "Drawing_NoCaliber" : "Drawing_NoChamber"), k.C("color_drawing_text"),
                    CartridgeDrawing.TextSize);
                ctx.DrawText(t, new Point(w / 2 - t.Width / 2, h / 2 - t.Height / 2));
            }
            if (NavigatorRects(new Size(w, h), z, Scroll) is var (area, draft))
            {
                var outline = PresetBrushes.Pen(k.C("color_drawing_text"), 1);
                ctx.FillRectangle(PresetBrushes.Solid(Colors.Black, 0.5), area);
                ctx.DrawRectangle(null, outline, area.Deflate(0.5));
                var hi = k.C("color_drawing_highlight");
                ctx.FillRectangle(PresetBrushes.Solid(hi.Color, 0.5), draft);
                ctx.DrawRectangle(null, PresetBrushes.Pen(hi, 1), draft.Deflate(0.5));
            }
        }
    }

    /// <summary>The sheet itself: frame, triangles, logo, title block, the drawing (in its own units under the
    /// sheet's scale, clipped to the area; <paramref name="inner"/>'s pens, as wide in drawing units as they are
    /// painted), the values tables (<paramref name="outer"/>'s pens, in sheet pixels).</summary>
    static void PaintSheet(DrawingContext ctx, CadSheetPicture s, bool chamber, Palette outer, Palette inner,
        IReadOnlyList<EffectMark> effects)
    {
        var d = s.Drawing;
        double a = s.A12;
        var o = s.DrawingOrigin;
        Layer(ctx, s.Frame, outer);
        foreach (var t in s.Triangles) ctx.DrawGeometry(outer.C("color_drawing_border"), null, Polygon(t));
        if (!s.NoCaliber && Logo.Value is { } logo) ctx.DrawImage(logo, R(s.Logo));
        Layer(ctx, s.Header, outer);
        if (d.Parts.Count > 0 || d.Geometry is not null || s.Chamber.Geometry is not null)
            using (ctx.PushClip(R(s.Area)))
            using (ctx.PushTransform(Matrix.CreateScale(a, a) * Matrix.CreateTranslation(o.X, o.Y)))
            {
                if (chamber) PaintChamber(ctx, d, inner);
                else PaintCartridge(ctx, d, inner, effects);
                if (s.Chamber.Geometry is not null) PaintChamber(ctx, s.Chamber, inner);
            }
        Layer(ctx, s.ChamberTable, outer);
        Layer(ctx, s.Table, outer);
    }

    /// <summary>GRT's drawing image export: the cartridge + chamber sheet of
    /// <paramref name="var"/>'s caliber on a page of <paramref name="width"/> × <paramref name="height"/> px at 300 dpi
    /// (side by side when the page is wider than high, else stacked), lines <paramref name="penPx"/> wide, in GRT's
    /// Default colors or black and white (<paramref name="colours"/> false), with or without the 3D/Glow effects,
    /// dimension lines and values tables. Painted from (0, 0) on <paramref name="ctx"/>.</summary>
    internal static void PaintExport(DrawingContext ctx, Func<string, string?> var, UnitSet? units, int width, int height,
        double penPx, bool colours, bool effect3D, bool glow, bool dimensioning, bool valuesTable)
    {
        var kind = CadSheet.ExportKind(width, height);
        var s = CadSheet.Layout(var, kind, width, height, units, CadWord, MeasureScaled, CadSheet.ExportMarginMm,
            DrawingExport.Dpi, a12: 1, paddingMm: DrawingExport.PaddingMm, dimensioning: dimensioning);
        if (!valuesTable) s = s with { Table = CadLayer.None, ChamberTable = CadLayer.None };
        var preset = PresetBrushes.Export(colours);
        // Colors off: outlines as GRT, so black-and-white paper doesn't get solid black parts hiding the markers; with
        // colors the filled parts stay
        Palette outer = new(preset, penPx, !colours), inner = new(preset, penPx / s.A12, !colours);
        var effects = effect3D && s.Drawing.Parts.Count > 0
            ? CartridgeEffects.Paint(s.Drawing, Rgb(outer.C("color_drawing_case")), Rgb(outer.C("color_drawing_projectile")),
                Rgb(outer.Bg), glow, s.Area.W / s.A12, Rgb(outer.C("color_drawing_case_shot")))
            : [];
        ctx.FillRectangle(outer.Bg, new Rect(0, 0, width, height));
        PaintSheet(ctx, s, false, outer, inner, effects);
        if (s.NoCaliber)
        {
            var t = Text(Strings.Get("Drawing_NoCaliber"), outer.C("color_drawing_text"), CartridgeDrawing.TextSize);
            ctx.DrawText(t, new Point(width / 2.0 - t.Width / 2, height / 2.0 - t.Height / 2));
        }
    }

    /// <summary>A sheet layer: its rects and lines in the border color, its texts (vertically centered on Y) in
    /// their ink, inside its clip.</summary>
    static void Layer(DrawingContext ctx, CadLayer layer, Palette k)
    {
        using var clip = layer.Clip is { } c ? ctx.PushClip(R(c)) : (DrawingContext.PushedState?)null;
        foreach (var r in layer.Rects) ctx.DrawRectangle(null, k.BorderPen, R(r).Translate(new Vector(0.5, 0.5)));
        foreach (var l in layer.Lines)
            ctx.DrawLine(k.BorderPen, new Point(l.A.X + 0.5, l.A.Y + 0.5), new Point(l.B.X + 0.5, l.B.Y + 0.5));
        foreach (var t in layer.Texts)
        {
            var ft = Text(t.Text, k.C(t.Ink switch
            {
                CadInk.Border => "color_drawing_border",
                CadInk.Pressure => "color_diagram_pressure",
                CadInk.Energy => "color_diagram_energy",
                _ => "color_drawing_text",
            }), t.Size);   // measured as painted (MeasureScaled)
            ctx.DrawText(ft, new Point(t.X, t.Y - ft.Height / 2));
        }
    }

    /// <summary>The app icon in the title block's circle (ours, not GRT's logo).</summary>
    static readonly Lazy<Avalonia.Media.Imaging.Bitmap?> Logo = new(() =>
    {
        try
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://GRTMultiPlatform/Assets/GRTMultiPlatform.png"));
            return new Avalonia.Media.Imaging.Bitmap(stream);
        }
        catch (Exception) { return null; }
    });

    static readonly Dictionary<string, string> CadKeys = new(StringComparer.Ordinal)
    {
        ["Scale"] = "Cad_Scale", ["Date"] = "Cad_Date", ["Rev. Date"] = "Cad_RevDate", ["Standard"] = "Cad_Standard",
        ["Type"] = "Cad_Type", ["Cartridge (max.)"] = "Cad_CartridgeTitle", ["Chamber (min.)"] = "Cad_ChamberTitle",
        ["Lengths"] = "Cad_Lengths", ["Case Head"] = "Cad_CaseHead", ["Powder Chamber"] = "Cad_PowderChamber",
        ["Junction Cone"] = "Cad_JunctionCone", ["Collar"] = "Cad_Collar", ["Projectile"] = "Cad_Projectile",
        ["Pressures, Energy"] = "Cad_PressuresEnergy", ["Breech"] = "Cad_Breech", ["Begin of Rifling"] = "Cad_BeginOfRifling",
        ["Barrel"] = "Cad_Barrel", ["Rifling"] = "Cad_Rifling", ["Headspace"] = "Cad_Headspace",
    };

    /// <summary>A CAD sheet word in the GUI language.</summary>
    internal static string CadWord(string word) => CadKeys.TryGetValue(word, out var key) ? Strings.Get(key) : word;

    /// <summary>What zooms and pans: the parts, the center line, the M marker, the dimension lines.</summary>
    static void PaintCartridge(DrawingContext ctx, CartridgePicture p, Palette k, IReadOnlyList<EffectMark> effects)
    {
        if (effects.Count > 0)
            using (ctx.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased }))
                foreach (var m in effects) PaintMark(ctx, m);
        else
            foreach (var part in p.Parts)
            {
                var ink = k.C(part.Role switch
                {
                    PartRole.Projectile => "color_drawing_projectile",
                    PartRole.CaseShot => "color_drawing_case_shot",
                    _ => "color_drawing_case",
                });
                if (k.OutlineParts) ctx.DrawGeometry(null, PresetBrushes.Pen(ink, k.Width), Polygon(part.Outline));
                else ctx.DrawGeometry(ink, null, Polygon(part.Outline));
            }
        if (p.CentreLine is { } c) ctx.DrawLine(k.CentrePen, P(c.A), P(c.B));
        if (p.Marker is { } mk)
        {
            double r = p.MarkerRadius;
            ctx.DrawEllipse(null, k.MarkerPen, P(mk), r, r);
            ctx.DrawLine(k.DimPen, new Point(mk.X - r, mk.Y - r), new Point(mk.X + r, mk.Y + r));
            ctx.DrawLine(k.DimPen, new Point(mk.X - r, mk.Y + r), new Point(mk.X + r, mk.Y - r));
        }
        foreach (var d in p.Dimensions) Dimension(ctx, d, k);
    }

    /// <summary>The chamber (flat): the hatched stock block, the cavity pieces cut out of it in the
    /// background color and edged, clipped to the block's height; the groove marks, the center line, the dimensions.</summary>
    static void PaintChamber(DrawingContext ctx, CartridgePicture p, Palette k)
    {
        if (p.Geometry is not { } g) return;
        var line = k.ChamberPen;
        var s = new Rect(g.Stock.X, g.Stock.Y, g.Stock.W, g.Stock.H);
        ctx.FillRectangle(k.Bg, s);
        using (ctx.PushClip(s))
            foreach (var h in g.Hatch) ctx.DrawLine(line, P(h.A), P(h.B));
        ctx.DrawRectangle(null, line, s);
        using (ctx.PushClip(new Rect(s.X - 1, s.Y, s.Width + 2, g.ClipBottom - s.Y)))
            foreach (var c in g.Pieces)
            {
                double x = g.CentreX, y1 = c.Top, y2 = c.Top + c.Length;
                Pt a = new(x - c.RTop, y1), b = new(x + c.RTop, y1), d = new(x + c.RBottom, y2), e = new(x - c.RBottom, y2);
                ctx.DrawGeometry(k.Bg, null, Polygon([a, b, d, e]));
                ctx.DrawLine(line, P(a), P(e));
                ctx.DrawLine(line, P(b), P(d));
                if (c.CapTop) ctx.DrawLine(line, P(a), P(b));
                if (c.CapBottom) ctx.DrawLine(line, P(e), P(d));
            }
        foreach (var m in g.GrooveMarks) ctx.DrawLine(k.ChamberDashPen, P(m.A), P(m.B));
        ctx.DrawLine(k.CentrePen, P(g.CentreLine.A), P(g.CentreLine.B));
        foreach (var d in p.Dimensions) Dimension(ctx, d, k);
    }

    /// <summary>The selected dimension gets DrawRect(Area) and DrawRect(Area inflated 1); the hovered one a
    /// dashed frame 2 px outside (2 on, 2 off). Both in the selection color; first matching dimension only.</summary>
    static List<(Rect, bool)> Frames(IReadOnlyList<DimensionLabel> labels, string? selected, string? hover)
    {
        var list = new List<(Rect, bool)>();
        if (selected is not null && labels.FirstOrDefault(l => l.Column == selected) is { Column: not null } s)
        {
            list.Add((s.Area, false));
            list.Add((s.Area.Inflate(1), false));
        }
        if (hover is not null && labels.FirstOrDefault(l => l.Column == hover) is { Column: not null } h)
            list.Add((h.Area.Inflate(2), true));
        return list;
    }

    static void PaintLink(DrawingContext ctx, IReadOnlyList<(Rect Rect, bool Dashed)> frames, Palette k)
    {
        if (frames.Count == 0) return;
        var solid = PresetBrushes.Pen(k.C("color_drawing_selected"), 1);
        var dashed = PresetBrushes.Pen(k.C("color_drawing_selected"), 1, LinkDash);
        foreach (var (r, d) in frames) ctx.DrawRectangle(null, d ? dashed : solid, r.Deflate(0.5));
    }

    static readonly ImmutableDashStyle LinkDash = new([2, 2], 0);

    static Rgb Rgb(ImmutableSolidColorBrush b) => new(b.Color.R, b.Color.G, b.Color.B);

    /// <summary>One GDI call of the 3D/Glow picture, whole pixels unsmoothed: a line through the pixel centers with
    /// both ends painted, a filled oval, round rect (10 × 10 corners) or polygon.</summary>
    static void PaintMark(DrawingContext ctx, EffectMark m)
    {
        var brush = PresetBrushes.Solid(Color.FromRgb(m.Colour.R, m.Colour.G, m.Colour.B));
        using var clip = m.Clip is { } c ? ctx.PushClip(new Rect(c.X, c.Y, c.W, c.H)) : (DrawingContext.PushedState?)null;
        var b = new Rect(m.Bounds.X, m.Bounds.Y, m.Bounds.W, m.Bounds.H);
        switch (m.Kind)
        {
            case MarkKind.Line:
                var pen = PresetBrushes.Pen(brush, 1, cap: PenLineCap.Square);
                ctx.DrawLine(pen, new Point(m.Points[0].X + 0.5, m.Points[0].Y + 0.5),
                    new Point(m.Points[1].X + 0.5, m.Points[1].Y + 0.5));
                break;
            case MarkKind.Oval: ctx.DrawEllipse(brush, null, b); break;
            case MarkKind.RoundRect: ctx.DrawRectangle(brush, null, b, 5, 5); break;
            case MarkKind.Polygon: ctx.DrawGeometry(brush, null, Polygon(m.Points)); break;
        }
    }

    /// <summary>What stays put over the cartridge: the no-caliber message, or the values table (its own background
    /// covers the drawing under it), the title lines and the zoom icon.</summary>
    static void PaintFixed(DrawingContext ctx, CartridgePicture p, double w, double h, Palette k, string std)
    {
        if (p.NoCaliber)
        {
            var t = Text(Strings.Get("Drawing_NoCaliber"), k.C("color_drawing_text"), CartridgeDrawing.TextSize);
            ctx.DrawText(t, new Point(w / 2 - t.Width / 2, h / 2 - t.Height / 2));
            return;
        }
        if (p.TableBox is { } tb) Table(ctx, p, tb, k);
        if (p.Title)
        {
            // the lines end in "…" before the zoom icon and the table (CartridgeDrawing.Fit, measured in this font)
            const double m = CartridgeDrawing.Margin, size = CartridgeDrawing.TextSize;
            ctx.DrawText(Text(CartridgeDrawing.Fit(p.Name, p.NameWidth, size, MeasureScaled), k.C("color_drawing_text"), size),
                new Point(m + 10, m + 2));
            ctx.DrawText(Text(CartridgeDrawing.Fit(std, p.StandardWidth, size, MeasureScaled), k.C("color_drawing_text"), size),
                new Point(m + 10, m + 2 + CartridgeDrawing.LineHeight));
        }
        if (p.ZoomIcon is { } b) Icon(ctx, b, k);
        if (p.ExportIcon is { } x) ExportIcon(ctx, x, k);
    }

    /// <summary>The title's second line: the chamber panel's kTextChamber (GRT's "#auto" title), else the standard
    /// line.</summary>
    public static string TitleLine2(DrawingKind kind, string standard, UnitSet? units) =>
        kind == DrawingKind.ChamberPanel ? Strings.Get("Cd_TabChamber") : StandardLine(standard, units);

    /// <summary>The title's second line: the standard, then which unit the values table is in.</summary>
    public static string StandardLine(string standard, UnitSet? units) =>
        (standard != "" ? $"({standard}) " : "")
        + Strings.Get(units?[Quantity.Length] == UnitCatalog.Inch ? "Drawing_StandardInches" : "Drawing_Standard");

    static void Dimension(DrawingContext ctx, DimensionLine d, Palette k)
    {
        foreach (var s in d.Lines) ctx.DrawLine(k.DimPen, P(s.A), P(s.B));
        foreach (var s in d.CentreLines) ctx.DrawLine(k.CentreCrossPen, P(s.A), P(s.B));
        foreach (var head in d.Heads) ctx.DrawGeometry(k.C("color_drawing_dimensions"), null, Polygon(head));
        var t = Text(d.Label, k.C(d.Highlight ? "color_drawing_text_highlight" : "color_drawing_dimensions"),
            CartridgeDrawing.SmallTextSize);
        // the label over a gap cleared in the line
        var box = R(d.LabelBox(MeasureScaled));
        ctx.FillRectangle(k.Bg, box);
        ctx.DrawText(t, new Point(box.X + 2, box.Y + 2));
    }

    static Rect R(Box b) => new(b.X, b.Y, b.W, b.H);

    /// <summary>Two columns sized to their widest text, 2 px padding, row height = text + 2,
    /// right-aligned at the anchor; no Pmax bar. The frame and the rows that fit are CartridgeDrawing's (a last "…"
    /// row when the panel is too short).</summary>
    static void Table(DrawingContext ctx, CartridgePicture p, Box box, Palette k)
    {
        IBrush Brush(RowRole role, string normal) => k.C(role switch
        {
            RowRole.Highlight => "color_drawing_text_highlight",
            RowRole.Pressure => "color_diagram_pressure",
            _ => normal,
        });
        var rows = p.VisibleTable.Select(r => (
            Label: Text(r.Label, Brush(r.Role, "color_drawing_text_label"), CartridgeDrawing.SmallTextSize),
            Value: Text(r.Value, Brush(r.Role, "color_drawing_text_value"), CartridgeDrawing.SmallTextSize))).ToList();
        double x = box.X, y = box.Y, width = box.W, rh = p.TableRowHeight;
        var rect = new Rect(x, y, width, box.H);
        ctx.FillRectangle(k.C("color_drawing_table_bg"), rect);
        ctx.DrawRectangle(null, k.TablePen, rect);
        for (int i = 0; i < rows.Count; i++)
        {
            double ry = y + 1 + i * rh;
            ctx.DrawText(rows[i].Label, new Point(x + 2, ry));
            ctx.DrawText(rows[i].Value, new Point(x + width - 2 - rows[i].Value.Width, ry));
        }
    }

    /// <summary>A magnifier in a 20×20 box (GRT draws a bitmap here).</summary>
    static void Icon(DrawingContext ctx, Box b, Palette k)
    {
        var r = new Rect(b.X, b.Y, b.W, b.H);
        ctx.FillRectangle(k.C("color_drawing_table_bg"), r);
        ctx.DrawRectangle(null, k.BorderPen, r);
        ctx.DrawEllipse(null, k.IconPen, new Point(b.X + 8.5, b.Y + 8.5), 4.5, 4.5);
        ctx.DrawLine(k.IconPen, new Point(b.X + 12, b.Y + 12), new Point(b.X + 16, b.Y + 16));
    }

    /// <summary>A picture with an arrow out of it in a 20×20 box (GRT draws a bitmap here).</summary>
    static void ExportIcon(DrawingContext ctx, Box b, Palette k)
    {
        var r = new Rect(b.X, b.Y, b.W, b.H);
        ctx.FillRectangle(k.C("color_drawing_table_bg"), r);
        ctx.DrawRectangle(null, k.BorderPen, r);
        ctx.DrawRectangle(null, k.IconPen, new Rect(b.X + 4, b.Y + 7, 9, 9));
        ctx.DrawLine(k.IconPen, new Point(b.X + 9, b.Y + 11), new Point(b.X + 16, b.Y + 4));
        ctx.DrawLine(k.IconPen, new Point(b.X + 12, b.Y + 4), new Point(b.X + 16, b.Y + 4));
        ctx.DrawLine(k.IconPen, new Point(b.X + 16, b.Y + 4), new Point(b.X + 16, b.Y + 8));
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Text, double Size), (double, double)> Measured = new();

    /// <summary>A text's size in the drawing's font, for CartridgeDrawing's fit of the table and the title; laid out
    /// once per text and size (each render measures every label again).</summary>
    public static (double Width, double Height) MeasureText(string text, double size)
    {
        if (Measured.Count > 1024) Measured.Clear();
        return Measured.GetOrAdd((text, size), static k =>
        {
            var t = new FormattedText(k.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, k.Size,
                Brushes.Black);
            return (t.WidthIncludingTrailingWhitespace, t.Height);
        });
    }

    /// <summary>MeasureText at the diagram text size, as the drawing paints its texts.</summary>
    internal static (double Width, double Height) MeasureScaled(string text, double size) => MeasureText(text, size * PresetBrushes.TextScale);

    static Point P(Pt p) => new(p.X, p.Y);

    /// <summary>A closed figure through the points; empty (draws nothing) without any.</summary>
    internal static StreamGeometry Polygon(IReadOnlyList<Pt> pts)
    {
        var g = new StreamGeometry();
        if (pts.Count == 0) return g;
        using var ctx = g.Open();
        ctx.BeginFigure(P(pts[0]), true);
        for (int i = 1; i < pts.Count; i++) ctx.LineTo(P(pts[i]));
        ctx.EndFigure(true);
        return g;
    }

    // at View ▸ Text and Toolbar size's diagram text size
    static FormattedText Text(string s, IBrush brush, double size) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, size * PresetBrushes.TextScale, brush);
}
