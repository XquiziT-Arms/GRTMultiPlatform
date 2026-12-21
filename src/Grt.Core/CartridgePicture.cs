// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>What the cartridge drawing shows besides the outline: dimension lines (GRT's ViewDrawingDimensioning),
/// the values table (ViewDrawingDimensionsTable), the zoom icon in the top-right corner, the two title lines; Units are
/// the values table's (metric when null). Effect3D and Glow are View ▸ Cartridge Drawing ▸ 3D-effect and Glow/Shadow
/// effect (ViewDrawingEffect3D / ViewDrawingEffectGlow; CartridgeEffects); with both on the cartridge gets 10 px of
/// room above and below for the glow. ExportIcon is the main window's export corner icon left of the zoom icon
/// (GRT's at W' − 40; it opens the drawing image export).</summary>
public sealed record DrawingOptions(bool Dimensioning, bool ValuesTable, bool ZoomIcon, bool Title = true,
    UnitSet? Units = null, bool Effect3D = false, bool Glow = false, bool ExportIcon = false);

/// <summary>A point in canvas pixels, origin top left.</summary>
public readonly record struct Pt(double X, double Y);

public readonly record struct Segment(Pt A, Pt B);

public readonly record struct Box(double X, double Y, double W, double H)
{
    public bool Contains(Pt p) => p.X >= X && p.X <= X + W && p.Y >= Y && p.Y <= Y + H;
}

/// <summary>Which drawing the drawing control paints: the cartridge, its chamber in the designer's CAD layout
/// (ChamberDrawing.Layout), or the chamber panel view (ChamberPanel.Layout, GRT's RenderCaliber_Chamber).</summary>
/// <summary>CartridgeChamber: GRT's 'cartridge+chamber' CAD sheet (the Cartridge Designer), both side by side.
/// CartridgeChamberStacked: GRT's other CAD mode (mode ""), the cartridge above the chamber on one axis; GRT draws it
/// only for a portrait or square image export (CadSheet.ExportKind).</summary>
public enum DrawingKind { Cartridge, Chamber, ChamberPanel, CartridgeChamber, CartridgeChamberStacked }

/// <summary>CaseShot: a shot shell's hull, painted in COLOR_DRAWING_CASE_SHOT.</summary>
public enum PartRole { Case, Projectile, CaseShot }

public enum RowRole { Normal, Highlight, Pressure }

/// <summary>One filled part of the outline from y Top down to Bottom, radii in px about the axis.</summary>
public sealed record CartridgePart(string Name, PartRole Role, double Top, double Bottom, double RTop, double RBottom,
    IReadOnlyList<Pt> Outline);

/// <summary>How a dimension label sits on its point: centered, starting at it (style 10) or
/// ending a half "_" before it (style 11).</summary>
public enum LabelAlign { Centre, Left, Right }

/// <summary>A drawn dimension: extension and dimension lines (angle arcs as polylines),
/// arrowhead triangles, the label at LabelAt. Label is the caption ("L3", "ØH1", "α°"); the value is in the table.
/// Column is the caliber column it shows.</summary>
public sealed record DimensionLine(string Name, string Label, int Style, int Lane, bool Highlight,
    IReadOnlyList<Segment> Lines, IReadOnlyList<IReadOnlyList<Pt>> Heads, Pt LabelAt, string Column = "")
{
    /// <summary>Drawn in the center-line color: style 9's small X at the arc center.</summary>
    public IReadOnlyList<Segment> CentreLines { get; init; } = [];
    public LabelAlign Align { get; init; }
    /// <summary>The label's vertical shift in text heights (style 9 −½, style 11 from 30° +1).</summary>
    public double LabelDy { get; init; }
    /// <summary>GRT's SetAreaXYXY corners without the label: the hit and frame Area is these with the label box.</summary>
    public Pt AreaA { get; init; }
    public Pt AreaB { get; init; }

    /// <summary>RenderDimensions_label's box: text + 2 px each side, +1 width, at the label size. The text is centered
    /// on y.</summary>
    public Box LabelBox(TextMeasure measure)
    {
        var (tw, th) = measure(Label, CartridgeDrawing.SmallTextSize);
        double x = Align switch
        {
            LabelAlign.Left => LabelAt.X,
            LabelAlign.Right => LabelAt.X - tw - CartridgeDrawing.Round(measure("_", CartridgeDrawing.SmallTextSize).Width) / 2,
            _ => LabelAt.X - tw / 2,
        };
        double y = LabelAt.Y + LabelDy * th;
        return new Box(x - 2, y - th / 2 - 2, tw + 5, th + 4);
    }

    /// <summary>The hover/selection Area: GRT's box across the dimension, 2 px padded. It also holds
    /// the label box, so a label outside GRT's box (a short length's, style 9's) stays clickable.</summary>
    public Box Area(TextMeasure measure)
    {
        var b = LabelBox(measure);
        double x1 = Math.Min(b.X, Math.Min(AreaA.X, AreaB.X)), y1 = Math.Min(b.Y, Math.Min(AreaA.Y, AreaB.Y));
        double x2 = Math.Max(b.X + b.W, Math.Max(AreaA.X, AreaB.X)), y2 = Math.Max(b.Y + b.H, Math.Max(AreaA.Y, AreaB.Y));
        return new Box(x1 - 2, y1 - 2, x2 - x1 + 4, y2 - y1 + 4);
    }
}

public sealed record TableRow(string Label, string Value, RowRole Role);

/// <summary>GRT's cartridge drawing laid out for one canvas size (CartridgeDrawing.Layout). Title and message texts
/// are the App's (localized); Name and Standard are what they show.</summary>
public sealed record CartridgePicture
{
    /// <summary>Nothing to draw: the canvas is under 40 px.</summary>
    public static readonly CartridgePicture Empty = new();

    /// <summary>cipname, with altname in brackets when set and different ("8 x 57 IS (8 x 57 JS)").</summary>
    public string Name { get; init; } = "";
    public string Standard { get; init; } = "";
    /// <summary>Draw the two title lines (Name, then "(standard) " + standard dimensions text).</summary>
    public bool Title { get; init; }
    /// <summary>No caliber linked: GRT's centered message only.</summary>
    public bool NoCaliber { get; init; }
    /// <summary>px per mm.</summary>
    public double Scale { get; init; }
    /// <summary>Dimension lane unit, 4..6 px.</summary>
    public double Unit { get; init; }
    public double CentreX { get; init; }
    public IReadOnlyList<CartridgePart> Parts { get; init; } = [];
    public Segment? CentreLine { get; init; }
    /// <summary>The M (proof hole) marker: a circle of MarkerRadius with an X cross.</summary>
    public Pt? Marker { get; init; }
    public double MarkerRadius { get; init; }
    public IReadOnlyList<DimensionLine> Dimensions { get; init; } = [];
    public IReadOnlyList<TableRow> Table { get; init; } = [];
    /// <summary>The values table's top-right corner.</summary>
    public Pt TableAnchor { get; init; }
    /// <summary>The rows that fit the panel: Table, or when it is too tall its first rows and a last "…" row.</summary>
    public IReadOnlyList<TableRow> VisibleTable { get; init; } = [];
    /// <summary>The values table's frame (VisibleTable rows); null when there is no table.</summary>
    public Box? TableBox { get; init; }
    public double TableRowHeight { get; init; }
    /// <summary>The room for title line 1 (Name) and line 2 (standard), from x = Margin + 10: they end 4 px before
    /// the zoom icon or the table, whichever they would run into.</summary>
    public double NameWidth { get; init; }
    public double StandardWidth { get; init; }
    public Box? ZoomIcon { get; init; }
    public Box? ExportIcon { get; init; }
    /// <summary>The chamber drawing (ChamberDrawing.Layout) in place of the cartridge parts; null for the cartridge
    /// or when the caliber has no chamber values.</summary>
    public ChamberGeometry? Geometry { get; init; }
}
