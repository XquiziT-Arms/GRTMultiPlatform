// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>XAML: <c>v:ScaledGrid.Columns="58,*,Auto"</c> (or <c>.Rows</c>) in place of ColumnDefinitions: the fixed
/// pixel lengths follow View ▸ Text and Toolbar size's GUI text factor, as <c>{l:Scaled n}</c> does for a single size,
/// so a column cut for 100 % text still fits its number at 150 %. Star and Auto lengths are left as they are.</summary>
public sealed class ScaledGrid
{
    public static readonly AttachedProperty<string?> ColumnsProperty =
        AvaloniaProperty.RegisterAttached<ScaledGrid, Grid, string?>("Columns");

    public static readonly AttachedProperty<string?> RowsProperty =
        AvaloniaProperty.RegisterAttached<ScaledGrid, Grid, string?>("Rows");

    static ScaledGrid()
    {
        ColumnsProperty.Changed.AddClassHandler<Grid>(OnChanged);
        RowsProperty.Changed.AddClassHandler<Grid>(OnChanged);
    }

    public static string? GetColumns(Grid g) => g.GetValue(ColumnsProperty);
    public static void SetColumns(Grid g, string? v) => g.SetValue(ColumnsProperty, v);
    public static string? GetRows(Grid g) => g.GetValue(RowsProperty);
    public static void SetRows(Grid g, string? v) => g.SetValue(RowsProperty, v);

    static readonly AttachedProperty<bool> HookedProperty =
        AvaloniaProperty.RegisterAttached<ScaledGrid, Grid, bool>("Hooked");

    static void OnChanged(Grid g, AvaloniaPropertyChangedEventArgs e)
    {
        Apply(g);
        if (g.GetValue(HookedProperty)) return;   // the first property set hooks the grid up to the look
        g.SetValue(HookedProperty, true);
        PropertyChangedEventHandler onLook = (_, a) => { if (a.PropertyName == nameof(ViewLook.Sizes)) Apply(g); };
        g.AttachedToVisualTree += (_, _) => { ViewLook.Current.PropertyChanged += onLook; Apply(g); };
        g.DetachedFromVisualTree += (_, _) => ViewLook.Current.PropertyChanged -= onLook;
    }

    /// <summary>Writes the grid's definitions from its Columns/Rows text at the current GUI text factor.</summary>
    public static void Apply(Grid g)
    {
        var f = ViewLook.Current.Sizes.Gui;
        if (GetColumns(g) is { } c)
        {
            g.ColumnDefinitions.Clear();
            foreach (var l in GridLength.ParseLengths(c)) g.ColumnDefinitions.Add(new ColumnDefinition(Scale(l, f)));
        }
        if (GetRows(g) is { } r)
        {
            g.RowDefinitions.Clear();
            foreach (var l in GridLength.ParseLengths(r)) g.RowDefinitions.Add(new RowDefinition(Scale(l, f)));
        }
    }

    static GridLength Scale(GridLength l, double f) => l.IsAbsolute ? new GridLength(l.Value * f) : l;
}
