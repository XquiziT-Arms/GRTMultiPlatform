// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>Colors the note's numbers as Gordon did: whole numbers in one color, numbers with a
/// decimal point in another. A link's digits keep the link color.</summary>
sealed class NoteNumberColorizer : DocumentColorizingTransformer
{
    public IBrush? Whole { get; set; }
    public IBrush? Decimal { get; set; }

    protected override void ColorizeLine(DocumentLine line)
    {
        var text = CurrentContext.Document.GetText(line);
        foreach (var n in NoteNumbers.Find(text))
            if ((n.IsDecimal ? Decimal : Whole) is { } brush)
                ChangeLinePart(line.Offset + n.Start, line.Offset + n.Start + n.Length, e =>
                {
                    if (e is not VisualLineLinkText) e.TextRunProperties.SetForegroundBrush(brush);
                });
    }
}
