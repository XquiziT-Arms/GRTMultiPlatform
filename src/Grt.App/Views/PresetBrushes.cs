// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The drawn views' brushes from a color preset (View ▸ Colors, Appearance..) and the diagram text factor.
/// Immutable brushes: a view may first ask off the UI thread.</summary>
public static class PresetBrushes
{
    static readonly ConditionalWeakTable<PresetColours, ConcurrentDictionary<string, ImmutableSolidColorBrush>> Cache = new();

    /// <summary>The preset's color for the key as a brush.</summary>
    public static ImmutableSolidColorBrush Brush(this PresetColours c, string key) =>
        Cache.GetValue(c, _ => new()).GetOrAdd(key, k => new ImmutableSolidColorBrush(Color.Parse(c.Hex(k))));

    const int CacheLimit = 1024;   // widths follow zoom: start over rather than grow without end
    static readonly ConcurrentDictionary<(Color Colour, double Opacity, double Width, ImmutableDashStyle? Dash, PenLineCap Cap,
        PenLineJoin Join), ImmutablePen> Pens = new();
    static readonly ConcurrentDictionary<(string Hex, double Opacity), ImmutableSolidColorBrush> HexBrushes = new();

    /// <summary>A pen in <paramref name="brush"/>'s color, made once per color, opacity, width, dash and line ends
    /// (the drawn views ask every frame). Pass dashes from a static field: they are told apart by instance.</summary>
    public static ImmutablePen Pen(IImmutableSolidColorBrush brush, double width, ImmutableDashStyle? dash = null,
        PenLineCap cap = PenLineCap.Flat, PenLineJoin join = PenLineJoin.Miter)
    {
        if (Pens.Count > CacheLimit) Pens.Clear();
        return Pens.GetOrAdd((brush.Color, brush.Opacity, width, dash, cap, join),
            static (k, b) => new ImmutablePen(b, k.Width, k.Dash, k.Cap, k.Join), brush);
    }

    /// <summary>A brush for a color written as text (#rrggbb, a name), made once per color and opacity.</summary>
    public static ImmutableSolidColorBrush Hex(string hex, double opacity = 1)
    {
        if (HexBrushes.Count > CacheLimit) HexBrushes.Clear();
        return HexBrushes.GetOrAdd((hex, opacity), static k => new ImmutableSolidColorBrush(Color.Parse(k.Hex), k.Opacity));
    }

    static readonly ConcurrentDictionary<(Color Colour, double Opacity), ImmutableSolidColorBrush> ColourBrushes = new();

    /// <summary>A brush for <paramref name="colour"/>, made once per color and opacity.</summary>
    public static ImmutableSolidColorBrush Solid(Color colour, double opacity = 1)
    {
        if (ColourBrushes.Count > CacheLimit) ColourBrushes.Clear();
        return ColourBrushes.GetOrAdd((colour, opacity), static k => new ImmutableSolidColorBrush(k.Colour, k.Opacity));
    }

    static readonly ConcurrentDictionary<(string Text, IBrush Brush, double Size), FormattedText> Labels = new();

    /// <summary>A line of text in the default typeface, laid out once per text, brush and size (a chart redrawn on
    /// every pointer move draws the same labels again). Shared: never change the result.</summary>
    public static FormattedText Label(string text, IBrush brush, double size)
    {
        if (Labels.Count > CacheLimit) Labels.Clear();
        return Labels.GetOrAdd((text, brush, size), static k =>
            new FormattedText(k.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, k.Size, k.Brush));
    }

    /// <summary>What a view draws in: paper is the light preset (Default), the screen the active preset.</summary>
    public static PresetColours For(bool print) => print ? PresetColours.Default : ViewLook.Current.Colours;

    /// <summary>The drawing export's colors (GRT's(ibg, fixed, not colors)): always Default, never the
    /// active preset; with Colors off, Default in black and white.</summary>
    public static PresetColours Export(bool colours) => colours ? PresetColours.Default : PresetColours.DefaultBlackAndWhite;

    /// <summary>View ▸ Text and Toolbar size's diagram text factor (1 = 100 %).</summary>
    public static double TextScale => ViewLook.Current.Sizes.Diagram;
}
