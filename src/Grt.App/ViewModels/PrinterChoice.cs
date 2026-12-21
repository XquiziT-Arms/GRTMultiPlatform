// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;

namespace Grt.App.ViewModels;

public enum PrinterChoiceKind { Default, Named, Viewer }

/// <summary>One entry of the print preview's Printer list: the default printer (the shell's print action),
/// another installed printer (printto), or the PDF viewer, whose print dialog chooses (and offers copies).</summary>
public sealed record PrinterChoice(PrinterChoiceKind Kind, string? Name, string Text)
{
    /// <summary><see cref="PrintPrefs.Printer"/>'s value for the viewer entry (no printer has this name).</summary>
    public const string ViewerKey = "\u0001viewer";

    /// <summary>What <see cref="PrintPrefs.Printer"/> keeps for this entry.</summary>
    public string? Key => Kind switch
    {
        PrinterChoiceKind.Viewer => ViewerKey,
        PrinterChoiceKind.Named => Name,
        _ => null,
    };

    public override string ToString() => Text;

    /// <summary>The list: the default printer first ("name (default)"), the others by name, then the PDF viewer.
    /// Empty when no printers are known (macOS, Linux): Print then opens the viewer, as before.</summary>
    public static IReadOnlyList<PrinterChoice> Build(InstalledPrinters printers)
    {
        if (printers.Names.Count == 0) return [];
        var list = new List<PrinterChoice>();
        var def = printers.Default is { } d && printers.Names.Contains(d) ? d : null;
        if (def != null) list.Add(new(PrinterChoiceKind.Default, def, Strings.Format("Preview_PrinterDefault", def)));
        list.AddRange(printers.Names.Where(n => n != def).Select(n => new PrinterChoice(PrinterChoiceKind.Named, n, n)));
        list.Add(new(PrinterChoiceKind.Viewer, null, Strings.Get("Preview_PrinterViewer")));
        return list;
    }
}
