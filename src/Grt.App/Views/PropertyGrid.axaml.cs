// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>One of GRT's "Property | Value" grids: 🔍 database row, section rows and field rows
/// (ViewModels.GridRows).</summary>
public partial class PropertyGrid : UserControl
{
    public static readonly StyledProperty<IEnumerable?> RowsProperty =
        AvaloniaProperty.Register<PropertyGrid, IEnumerable?>(nameof(Rows));

    /// <summary>A narrow value column (GrtValueColumnWidth, scaled with the text size) so the unit sits next to
    /// the number as in GRT; off, the value column is as wide as the label column (the DB editors' names and
    /// notes).</summary>
    public static readonly StyledProperty<bool> NarrowValuesProperty =
        AvaloniaProperty.Register<PropertyGrid, bool>(nameof(NarrowValues));

    /// <summary>The pane's own name in place of "Property" over the labels: the main window's
    /// Cartridge, Projectile and Propellant Properties. Not set, the column says "Property".</summary>
    public static readonly StyledProperty<string?> HeadingProperty =
        AvaloniaProperty.Register<PropertyGrid, string?>(nameof(Heading));

    /// <summary>The value column's width dragged at the header's name/value line, in pixels; 0 is the theme's
    /// GrtValueColumnWidth. Only for <see cref="NarrowValues"/> grids. The names and the values keep
    /// <see cref="MinNameWidth"/> and <see cref="MinValueWidth"/> (scaled with the text) however narrow the grid.</summary>
    public static readonly StyledProperty<double> ValueWidthProperty =
        AvaloniaProperty.Register<PropertyGrid, double>(nameof(ValueWidth));

    /// <summary>The smallest name and value columns at 100 % text size, so a drag or a narrow panel never hides
    /// either.</summary>
    internal const double MinNameWidth = 60, MinValueWidth = 40;

    public PropertyGrid()
    {
        InitializeComponent();
        Resources["GrtValueColumnWidth"] = GridLength.Star;
        SizeChanged += (_, _) => ApplyValueWidth();
        AddHandler(ContextRequestedEvent, OnContextRequestedTunnel, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnPointerPressedTunnel, RoutingStrategies.Tunnel);
    }

    /// <summary>The rows' pencil and ◇ pictures, decoded once for the app rather than once per row.</summary>
    public static Bitmap PenIcon => ToolbarIcon.Load("icn_pen_narrow_8x16", false);
    public static Bitmap InfoIcon => ToolbarIcon.Load("icn_info_rhombus_32x32", false);

    public IEnumerable? Rows
    {
        get => GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    public string? Heading
    {
        get => GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    public bool NarrowValues
    {
        get => GetValue(NarrowValuesProperty);
        set => SetValue(NarrowValuesProperty, value);
    }

    public double ValueWidth
    {
        get => GetValue(ValueWidthProperty);
        set => SetValue(ValueWidthProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RowsProperty) RowsHost.ItemsSource = Rows;
        else if (change.Property == HeadingProperty)
            HeadingText.Text = Heading ?? Strings.Plain("Grid_Property");
        else if (change.Property == NarrowValuesProperty || change.Property == ValueWidthProperty) ApplyValueWidth();
    }

    /// <summary>Narrow: the dragged width, or the app's (the grid's own key removed); wide: the grid's own Star.</summary>
    void ApplyValueWidth()
    {
        ValueSplit.IsVisible = NarrowValues;
        GridLength? width = !NarrowValues ? GridLength.Star
            : ValueWidth > 0 ? new GridLength(FitValueWidth(ValueWidth)) : null;
        var had = Resources.TryGetValue("GrtValueColumnWidth", out var was) ? was as GridLength? : null;
        if (had == width) return;   // a resize that leaves the width: no round of every row's resources
        if (width is { } w) Resources["GrtValueColumnWidth"] = w;
        else Resources.Remove("GrtValueColumnWidth");
    }

    /// <summary>The text factor (View ▸ Size of text and toolbar) the minimum widths grow with.</summary>
    static double Gui => ViewLook.Current.Sizes.Gui;

    /// <summary><paramref name="width"/> held between the smallest value column and the widest that still leaves the
    /// names theirs, in the grid's present width. Before the grid has a width only the smallest applies.</summary>
    internal double FitValueWidth(double width)
    {
        var least = MinValueWidth * Gui;
        var unit = this.TryFindResource("GrtUnitColumnWidth", out var u) && u is GridLength g ? g.Value : 88 * Gui;
        var room = RowsHost.Bounds.Width > 0 ? RowsHost.Bounds.Width : Bounds.Width;
        var most = room > 0 ? room - unit - MinNameWidth * Gui : double.PositiveInfinity;
        return Math.Max(least, Math.Min(width, most));
    }

    /// <summary>Dragging the line right gives the names more room, left the values. The new width is kept when the
    /// drag ends (DocumentView, with the splits). The thumb moves with the line, so its delta is from where the line is now.</summary>
    void OnValueSplitDelta(object? sender, VectorEventArgs e) =>
        ValueWidth = FitValueWidth(HeaderGrid.ColumnDefinitions[1].ActualWidth - e.Vector.X);

    /// <summary>A row without Add to DB (the gun editor's) has no menu to show: its context request is handled
    /// on the way down, before the button's menu sees it.</summary>
    void OnContextRequestedTunnel(object? sender, ContextRequestedEventArgs e)
    {
        if ((e.Source as StyledElement)?.DataContext is SearchRow { HasAddToDb: false }) e.Handled = true;
    }

    /// <summary>Right-click on the name of a field the user can rename (round count, tuner setting): Rename.. and
    /// Reset to default, as the 🔍 rows' Add to database menu.</summary>
    void OnLabelContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control label || label.DataContext is not FieldViewModel { Rename: { } rename } field) return;
        e.Handled = true;
        var menu = new ContextMenu
        {
            ItemsSource = new[]
            {
                new MenuItem { Header = Strings.Get("Look_Rename"), Command = rename },
                new MenuItem { Header = Strings.Get("Cmd_ResetToDefault"), Command = field.ResetNameCommand },
            },
        };
        menu.Open(label);
    }

    /// <summary>The ruler: a value still being typed is committed first (focus leaves the box, as Enter does), then
    /// the unit changes.</summary>
    void OnRulerClick(object? sender, RoutedEventArgs e)
    {
        TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        var change = (sender as Control)?.DataContext switch
        {
            FieldViewModel f => f.ChangeUnit,
            InfoRow r => r.ChangeUnit,
            _ => null,
        };
        if (change?.CanExecute(null) == true) change.Execute(null);
        e.Handled = true;
    }

    /// <summary>A ★ assistant: once it closes (OK or Cancel), the focus goes on from the ★ as Tab would, to the next
    /// number box, so it does not fall back to the menu. That is the assistant's own box where it has one.</summary>
    void OnAssistClick(object? sender, RoutedEventArgs e)
    {
        // the button runs its Command right after Click, so by the time this posted job runs the assistant is open
        if (sender is not Button { Command: IAsyncRelayCommand assist } star) return;
        Dispatcher.UIThread.Post(async () =>
        {
            if (assist.ExecutionTask is { } open) await Task.WhenAny(open);   // the command reports its own errors
            FocusNextNumberBox(star);
        });
    }

    /// <summary>Focuses the first number box after <paramref name="from"/> in the grid's own order, which is its Tab
    /// order, wrapping round to the first one as Tab does. Avalonia 12's focus search from a choice box leaves the
    /// grid, so the grid looks for itself.</summary>
    internal void FocusNextNumberBox(Visual from)
    {
        var all = this.GetVisualDescendants().ToList();
        var at = all.IndexOf(from) + 1;
        var box = all.Skip(at).Concat(all.Take(at)).OfType<TextBox>().FirstOrDefault(b =>
            b is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Focusable: true, IsTabStop: true,
                   DataContext: FieldViewModel { Def.Kind: FieldKind.Number or FieldKind.Integer } }
            && b.FindAncestorOfType<ComboBox>() == null);
        if (box == null) return;
        box.Focus(NavigationMethod.Tab);
        box.SelectAll();
    }

    /// <summary>The first click into a number box selects its value, so typing replaces it; a click in
    /// the box once it has the focus places the cursor as usual. Text boxes keep the cursor where clicked.</summary>
    void OnPointerPressedTunnel(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Visual v || v.FindAncestorOfType<TextBox>(includeSelf: true) is not
            { IsFocused: false, DataContext: FieldViewModel { Def.Kind: FieldKind.Number or FieldKind.Integer } } box) return;
        if (!e.GetCurrentPoint(box).Properties.IsLeftButtonPressed) return;
        box.Focus(NavigationMethod.Pointer);
        box.SelectAll();
        e.Handled = true;
    }
}
