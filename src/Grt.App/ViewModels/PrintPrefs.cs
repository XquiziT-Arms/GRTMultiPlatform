// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>The print preview's text size and zoom (GRT's PrinterTextSize / PrinterPreviewZoom prefs): app-wide,
/// kept in the session, snapped to GRT's ranges when set.</summary>
public static class PrintPrefs
{
    static int _textSize = PrintPreviewLayout.DefaultTextSize, _zoom = PrintPreviewLayout.DefaultZoom;

    /// <summary>40..300 % (whole percent; the list offers steps of 5, typed sizes between them are kept);
    /// anything else → 85.</summary>
    public static int TextSize
    {
        get => _textSize;
        set => _textSize = PrintPreviewLayout.SnapTextSize(value);
    }

    /// <summary>The printer picked in the preview: a printer's name, <see cref="PrinterChoice.ViewerKey"/> for
    /// the PDF viewer, or null for the default printer. Kept for the session.</summary>
    public static string? Printer { get; set; }

    /// <summary>10..100 %.</summary>
    public static int Zoom
    {
        get => _zoom;
        set => _zoom = PrintPreviewLayout.ClampZoom(value);
    }
}
