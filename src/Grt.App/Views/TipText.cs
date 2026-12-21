// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Grt.App.Views;

/// <summary>A text tooltip's text: wrapped at the width it is measured with, and drawn with exactly the lines it
/// measured. A TextBlock lays its text out again in the box it is arranged in and leaves out a line that doesn't wholly
/// fit; on Windows a tooltip's popup can come out a fraction of a pixel shorter than its text, so the BNP1 model box's
/// tip drew two of its three lines and "GRT's database." was missing.</summary>
public sealed class TipText : Control
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<TipText, string?>(nameof(Text));

    static TipText() =>
        AffectsMeasure<TipText>(TextProperty, TextElement.FontFamilyProperty, TextElement.FontSizeProperty,
            TextElement.FontStyleProperty, TextElement.FontWeightProperty, TextElement.FontStretchProperty,
            TextElement.ForegroundProperty);

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The lines measured last: the ones drawn.</summary>
    public TextLayout? Layout { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        Layout?.Dispose();
        Layout = new TextLayout(Text ?? "",
            new Typeface(TextElement.GetFontFamily(this), TextElement.GetFontStyle(this), TextElement.GetFontWeight(this),
                TextElement.GetFontStretch(this)),
            TextElement.GetFontSize(this), TextElement.GetForeground(this), TextAlignment.Left, TextWrapping.Wrap,
            maxWidth: availableSize.Width);
        var widest = Layout.TextLines.Count == 0 ? 0 : Layout.TextLines.Max(l => l.Width);
        return new Size(Math.Ceiling(widest), Math.Ceiling(Layout.Height));
    }

    public override void Render(DrawingContext context) => Layout?.Draw(context, default);
}
