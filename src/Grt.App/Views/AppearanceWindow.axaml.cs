// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>View ▸ Colors, Appearance.., the preset picker and color editor. Standard
/// picks GRT's standard preset; Apply and OK switch to the picked one; Cancel closes and keeps what was applied (and
/// the edits, which are kept at once). A color is taken when its box loses focus or on Enter; a value that isn't
/// "#RRGGBB" goes back to the kept one. Pick from window catches the next left press in another window,
/// marks the colors that spot shows (in the preset in use) and shows the first.</summary>
public partial class AppearanceWindow : Window
{
    public AppearanceWindow()
    {
        PickTargets = DefaultTargets;
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        CanResize = true;   // the colour list needs room at larger text sizes
        Closed += (_, _) =>
        {
            Picking(false);
            (DataContext as IDisposable)?.Dispose();   // stop following the preset list
        };
    }

    /// <summary>The windows a pick may be made in: the application's others.</summary>
    public Func<IEnumerable<Window>> PickTargets { get; set; }

    IEnumerable<Window> DefaultTargets() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
            .Where(w => w != this) ?? [];

    /// <summary>A marked row's background.</summary>
    public static readonly FuncValueConverter<bool, IBrush?> MarkBrush =
        new(marked => marked ? new SolidColorBrush(Color.FromArgb(0x60, 0x4F, 0xA3, 0xE0)) : null);

    /// <summary>A color row's swatch.</summary>
    public static readonly FuncValueConverter<string?, IBrush?> Swatch =
        new(hex => Color.TryParse(hex, out var c) ? new SolidColorBrush(c) : null);

    AppearanceViewModel? Vm => DataContext as AppearanceViewModel;

    void OnStandard(object? sender, RoutedEventArgs e) => Vm?.Standard();
    void OnApply(object? sender, RoutedEventArgs e) => Vm?.Apply();

    void OnOk(object? sender, RoutedEventArgs e)
    {
        Vm?.Apply();
        Close();
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close();

    readonly List<Window> _picking = [];

    void OnPickChanged(object? sender, RoutedEventArgs e) => Picking(PickButton.IsChecked == true);

    static readonly Cursor PickCursor = new(StandardCursorType.Cross);

    void Picking(bool on)
    {
        foreach (var w in _picking)
        {
            w.RemoveHandler(PointerPressedEvent, OnPickPress);
            w.Cursor = null;
        }
        _picking.Clear();
        if (!on) return;
        foreach (var w in PickTargets())
        {
            w.AddHandler(PointerPressedEvent, OnPickPress, RoutingStrategies.Tunnel, handledEventsToo: true);
            w.Cursor = PickCursor;
            _picking.Add(w);
        }
    }

    void OnPickPress(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Window w || !e.GetCurrentPoint(w).Properties.IsLeftButtonPressed) return;
        e.Handled = true;   // the pick, not a click in that window
        var row = Vm?.Pick(ColourPick.At(w, e.GetPosition(w)));
        PickButton.IsChecked = false;
        Activate();
        if (row is not null) Show(row);
    }

    /// <summary>Scrolls the row into view and puts the caret in its color box.</summary>
    void Show(ColourRow row)
    {
        var i = Vm!.Colours.IndexOf(row);
        if (i < 0) return;
        ColourList.ScrollIntoView(i);   // the list builds only the rows on screen
        if (ColourList.ContainerFromIndex(i) is not { } item) return;
        item.BringIntoView();
        item.GetLogicalDescendants().OfType<TextBox>().FirstOrDefault()?.Focus();
    }

    void OnColourDoubleTapped(object? sender, TappedEventArgs e)
    {
        // a double click in the box selects a word there, as in any text box
        if (e.Source is Visual v && v.FindAncestorOfType<TextBox>(includeSelf: true) != null) return;
        if (sender is Control { DataContext: ColourRow row } && Vm is { } vm) vm.PickColourCommand.Execute(row);
        e.Handled = true;
    }

    void OnColourLostFocus(object? sender, RoutedEventArgs e) => TakeColour(sender);

    void OnColourKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        TakeColour(sender);
        e.Handled = true;   // Enter takes the colour, it doesn't press OK
    }

    void TakeColour(object? sender)
    {
        if (sender is not TextBox { DataContext: ColourRow row, IsReadOnly: false } box || Vm is not { } vm) return;
        if (string.Equals(box.Text?.Trim(), row.Hex, StringComparison.OrdinalIgnoreCase)) return;
        if (!vm.SetColour(row.Key, box.Text ?? "")) box.Text = row.Hex;
    }
}
