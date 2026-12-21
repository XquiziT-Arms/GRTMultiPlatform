// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using Grt.App.ViewModels;

namespace Grt.App;

/// <summary>XAML: <c>FontSize="{l:FontSize 15}"</c>, a fixed text size that follows View ▸ Text and Toolbar size's
/// GUI text factor like the rest of the text.</summary>
public sealed class FontSizeExtension : MarkupExtension
{
    public FontSizeExtension(double size) => Size = size;
    public double Size { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => new Binding
    {
        Source = ViewLook.Current,
        Path = nameof(ViewLook.Sizes),
        Mode = BindingMode.OneWay,
        Converter = Scale,
        ConverterParameter = Size,
    };

    static readonly IValueConverter Scale = new FuncValueConverter<ViewSizes?, double, double>((s, size) => size * (s?.Gui ?? 1));
}

/// <summary>XAML: <c>Width="{Binding #Text.FontSize, Converter={x:Static l:TextSized.Twice}}"</c>, a picture sized from
/// the text beside it, so it follows View ▸ Text and Toolbar size and the text's own size (the warning's
/// picture twice as tall as its text).</summary>
public static class TextSized
{
    public static readonly IValueConverter Twice = new FuncValueConverter<double, double>(size => 2 * size);
}

/// <summary>XAML: <c>Width="{l:Scaled 820}"</c>, a fixed dialog size that grows with View ▸ Text and Toolbar size's
/// GUI text factor, so a non-resizable dialog's content still fits at a larger text size.</summary>
public sealed class ScaledExtension : MarkupExtension
{
    public ScaledExtension(double size) => Size = size;
    public double Size { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => new FontSizeExtension(Size).ProvideValue(serviceProvider);
}

/// <summary>XAML: <c>Margin="{l:ScaledThickness '20,0,6,0'}"</c>, a margin or padding that grows with View ▸ Text and
/// Toolbar size's GUI text factor, for the room a <c>{l:Scaled n}</c>-sized neighbor (a row's star or pencil button)
/// takes.</summary>
public sealed class ScaledThicknessExtension : MarkupExtension
{
    public ScaledThicknessExtension(string thickness) => Thickness = Avalonia.Thickness.Parse(thickness);
    public Avalonia.Thickness Thickness { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => new Binding
    {
        Source = ViewLook.Current,
        Path = nameof(ViewLook.Sizes),
        Mode = BindingMode.OneWay,
        Converter = Scale,
        ConverterParameter = Thickness,
    };

    static readonly IValueConverter Scale = new FuncValueConverter<ViewSizes?, Avalonia.Thickness, Avalonia.Thickness>((s, t) =>
    {
        var f = s?.Gui ?? 1;
        return new Avalonia.Thickness(t.Left * f, t.Top * f, t.Right * f, t.Bottom * f);
    });
}
