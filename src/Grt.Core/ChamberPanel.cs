// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Engine;

namespace Grt.Core;

/// <summary>GRT's chamber panel view, InnerBallistikGraphics.RenderCaliber_Chamber:
/// the cartridge panel (title, values table) with the chamber outline placed at the panel's scale, as the DB window's
/// Chamber tab and the main window's chamber mode draw it. The designer keeps ChamberDrawing.Layout.</summary>
public static class ChamberPanel
{
    public static CartridgePicture Layout(Func<string, string?> column, double width, double height, DrawingOptions options,
        TextMeasure? measure = null)
    {
        const double M = CartridgeDrawing.Margin;
        if (!(width >= CartridgeDrawing.MinSize && height >= CartridgeDrawing.MinSize)
            || double.IsInfinity(width) || double.IsInfinity(height))
            return CartridgePicture.Empty;
        var cip = (column("cipname") ?? "").Trim();
        if (cip == "") return CartridgePicture.Empty with { NoCaliber = true };   // kTextKeinKaliberVerknuepft
        double V(string n) => GrtLoad.Val(column(n) ?? "") is var v && double.IsFinite(v) ? v : 0;
        measure ??= CartridgeDrawing.EstimateText;

        var alt = (column("altname") ?? "").Trim();
        var pic = CartridgePicture.Empty with
        {
            Name = alt != "" && alt != cip ? $"{cip} ({alt})" : cip,
            Standard = (column("standard") ?? "").Trim(),
            Title = options.Title,
            ZoomIcon = options.ZoomIcon ? new Box(width - M - CartridgeDrawing.IconSize, M + 2, CartridgeDrawing.IconSize,
                CartridgeDrawing.IconSize) : null,
            ExportIcon = CartridgeDrawing.ExportIconBox(options, width),
            TableAnchor = new Pt(width - M - 2, M + (options.ZoomIcon ? CartridgeDrawing.IconSize : 0)),
        };
        var noDims = options.ValuesTable ? CartridgeDimensions.Table([], V, options.Units, chamber: true) : [];

        double length = ChamberDrawing.MaxLengthChamber(V), diameter = ChamberDrawing.MaxDiameterChamber(V);
        double yStart = options.Title ? CartridgeDrawing.TitleHeight : 0;
        double glow = options.Effect3D && options.Glow ? 10 : 0;
        double availH = height - 2 * M - yStart - 2 * M - 2 * glow;   // H' − yStart − 2m, −20 for glow + 3D
        if (!(length > 0) || availH <= 0) return CartridgeDrawing.Fit(pic with { Table = noDims }, width, height, measure);
        double cS = V("c_S"), cI = V("c_i_"), cE = V("c_E");
        double scale = availH / length;
        if (options.Dimensioning) scale = (availH - (cI > 0 ? 10.5 : 7) * scale) / Math.Max(cS, length);
        if (!(scale > 0)) return CartridgeDrawing.Fit(pic with { Table = noDims }, width, height, measure);
        double unit = Math.Clamp(0.5 * scale, 4, 6);
        double k = cS > 0 ? 14 : cE > 0 ? 12.25 : 10.5;   // left lanes × 3.5
        double xC = M + CartridgeDrawing.Round(k * unit + 4 + scale * diameter / 2);
        // the chamber drawing's own y0 rules: the S lane above, the 'i ' lane
        double maxLength = Math.Max(V("L6"), V("L3"));
        double top = options.Dimensioning
            ? (maxLength < cS ? scale * (cS - maxLength) : 3.5 * unit) + (cI > 0 ? 3.5 * unit : 0)
            : 0;
        double y0 = M + yStart + glow + top + M;

        var g = ChamberDrawing.Build(V, scale, xC, y0, unit);
        return CartridgeDrawing.Fit(pic with
        {
            Scale = scale,
            Unit = unit,
            CentreX = xC,
            Geometry = g,
            CentreLine = g?.CentreLine,
            Dimensions = options.Dimensioning && g is not null ? ChamberDrawing.Lines(g, unit) : [],
            Table = options.ValuesTable ? CartridgeDimensions.Table(g?.Dimensions ?? [], V, options.Units, chamber: true) : [],
        }, width, height, measure);
    }
}
