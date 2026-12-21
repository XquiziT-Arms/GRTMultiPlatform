// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Report;

namespace Grt.App.Views;

/// <summary>The report's pictures as the live controls the main window uses, sized like
/// GRT: <c>?W</c>/<c>?WxH</c> pixels, <c>?N%</c> of the page width, otherwise the native size capped at the page.</summary>
public static class ReportImages
{
    const string PicturePrefix = "result.picture.";

    /// <param name="print">For paper: the pictures in the light preset's colors (white, dark lines and text), no buttons.</param>
    public static Control? Create(DokuImage image, DocumentViewModel doc, double pageWidth, bool print = false)
    {
        Control control;
        Size native;
        switch (image.Name.ToLowerInvariant())
        {
            case "caliber.drawing.png":
                control = new CartridgeDrawingView { Document = doc.Document, Print = print, Units = doc.Units };
                native = new Size(800, 800);
                break;
            case "result.diagram.png":
            case "result.diagramcurves.png":
                control = new ChartView { DataContext = doc, Print = print, Hover = false };   // a picture: no crosshair
                native = new Size(1920, 1920 * 0.48);
                break;
            case "result.diagrampropellant.png":
                control = new PropellantChartView { Document = doc.Document, Print = print, Bnp1 = doc.Bnp1Panel };
                native = new Size(500, 500);
                break;
            case "appendix.measurementtrackdiagram.png":
                if (TrackPicture(image, doc) is not { } picture) return null;
                control = new TrackDiagram { Picture = picture, Print = print };
                native = new Size(1920, 1920 * 0.48);
                break;
            case "appendix.shotgroup.png":
                // The Shot group tab's picture as the tab shows it; photos print as they are (not the light preset)
                if (ShotGroupCalc(image, doc) is not { Sheet.Picture: { Width: >= 1, Height: >= 1 } sg } calc) return null;
                control = new ShotGroupPrint(calc);
                native = new Size(sg.Width, sg.Height);
                break;
            default:
                if (!image.Name.StartsWith(PicturePrefix, StringComparison.OrdinalIgnoreCase)) return null;
                var name = image.Name[PicturePrefix.Length..];
                var galleries = LoadAppendix.Read(doc.Document).OfType<GalleryTab>();
                // A ticked picture tab names its pictures by tab and place (two tabs may share a name)
                var item = image is { AppendixId: >= 1 and var id, Group: >= 0 and var at }
                    ? galleries.FirstOrDefault(g => g.Id == id)?.Items.ElementAtOrDefault(at) is { IsPicture: true } placed ? placed : null
                    : galleries.SelectMany(g => g.Items)
                        .FirstOrDefault(i => i.IsPicture && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
                if (item == null) return null;
                try
                {
                    using var data = new MemoryStream(item.Data);
                    control = new Image { Source = new Bitmap(data), Stretch = Stretch.Uniform };
                    // Scaled down to the page smoothly (mipmaps), not with lines and letters dropping out
                    RenderOptions.SetBitmapInterpolationMode(control, BitmapInterpolationMode.HighQuality);
                }
                catch (Exception)
                {
                    return null;   // not a picture Avalonia can decode
                }
                native = new Size(Math.Max(1, item.Width), Math.Max(1, item.Height));
                break;
        }
        var size = Fit(image, native, pageWidth);
        control.Width = size.Width;
        control.Height = size.Height;
        return control;
    }

    /// <summary>The tracking diagram of a measurement tab's series with one shot highlighted, as GRT's ReportImage: appendixID =
    /// the tab's hidden ID (GRT's entry ID +0x18, not its index), group and shot 0-based, all three required. Null for an
    /// unknown tab, series or shot, or a series without tracking points.</summary>
    static TrackDiagramPicture? TrackPicture(DokuImage image, DocumentViewModel doc)
    {
        if (image is not { AppendixId: >= 1 and var id, Group: >= 0 and var group, Shot: >= 0 and var shot }) return null;
        var tab = LoadAppendix.Read(doc.Document).OfType<MeasurementTab>().FirstOrDefault(t => t.Id == id);
        if (tab is null || group >= tab.Charges.Count || tab.Charges[group] is not { HasTrack: true } charge
            || shot >= charge.Shots.Count) return null;
        return TrackDiagramPicture.Of(charge, shot, doc.Units.Result(Quantity.Velocity));
    }

    /// <summary>The calculator of the Shot group tab with hidden ID appendixID: the tab's own, so the print matches
    /// the tab (its units, the selected group); one read from the stored tab when the document shows no tab for it.
    /// Null for a missing ID, another kind of tab or a tab without a picture.</summary>
    static ShotGroupViewModel? ShotGroupCalc(DokuImage image, DocumentViewModel doc)
    {
        if (image is not { AppendixId: >= 1 and var id }) return null;
        if (doc.AppendixTabs.OfType<ShotGroupTabViewModel>().FirstOrDefault(t => t.Id == id) is { } tab) return tab.Calc;
        if (LoadAppendix.Find(doc.Document, id) is not { } live
            || !live.Tab.Name.LocalName.Equals("shotgroup", StringComparison.OrdinalIgnoreCase)) return null;
        var calc = new ShotGroupViewModel(doc.Dialogs, new ShotGroupPrefs(), doc.Units[Quantity.Length] == UnitCatalog.Inch);
        calc.Show(ShotGroupFile.Sheet(live.Tab));
        return calc;
    }

    /// <summary>Largest side a report or help picture is laid out at, so a typed ?W or % never allocates a huge picture.</summary>
    internal const double MaxSide = 10000;

    internal static Size Fit(DokuImage image, Size native, double pageWidth)
    {
        double aspect = native.Height / native.Width;
        if (image.Percent is { } p)
        {
            double w = pageWidth * p / 100;
            return Clamp(w, w * aspect);
        }
        if (image.Width is { } iw) return Clamp(iw, image.Height ?? iw * aspect);
        double fit = Math.Min(native.Width, pageWidth);
        return Clamp(fit, fit * aspect);
    }

    static Size Clamp(double w, double h)
    {
        double scale = Math.Min(1, MaxSide / Math.Max(w, h));
        return new Size(w * scale, h * scale);
    }
}
