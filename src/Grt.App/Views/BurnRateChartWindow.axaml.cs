// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's BurnRateChartWin with a ranked list in front of its table: modeless and resizable, opened by
/// Dialogs.ShowBurnRateChart; GRT's note on opening (BurnRateChartViewModel.ShowNoteAsync).</summary>
public partial class BurnRateChartWindow : Window
{
    public BurnRateChartWindow()
    {
        InitializeComponent();
        // the header is as wide as the rows, ends where their viewport ends (not over the vertical scroll bar) and
        // scrolls sideways with them, the value column staying at the left
        Rows.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) FollowRows(); };
        RowsScroll.ScrollChanged += (_, _) => FollowRows();
        ListPanel.SizeChanged += (_, e) =>
        {
            var width = e.NewSize.Width / ViewLook.Current.Sizes.Gui;
            ListPanel.Classes.Set("narrow", width < 900);
            ListPanel.Classes.Set("slim", width < 800);
        };
        Tools.SizeChanged += (_, e) => Tools.Classes.Set("narrow", e.NewSize.Width / ViewLook.Current.Sizes.Gui < 900);
        DataContextChanged += (_, _) => Follow(DataContext as BurnRateChartViewModel);
        // the window stays open while the user moves from load to load
        Activated += (_, _) => _vm?.RefreshLoad();
        Closed += (_, _) => Follow(null);
    }

    BurnRateChartViewModel? _vm;

    void Follow(BurnRateChartViewModel? vm)
    {
        if (_vm != null) _vm.ScrollRequested -= ShowSelected;
        _vm = vm;
        if (_vm != null) _vm.ScrollRequested += ShowSelected;
    }

    /// <summary>Scrolls the selected powder to the middle, so its faster and slower neighbours are seen.</summary>
    void ShowSelected() => Dispatcher.UIThread.Post(() =>
    {
        if (_vm is not { IsList: true, Selected: { } s } || List.Scroll is not { } scroll) return;
        List.ScrollIntoView(s);
        List.UpdateLayout();
        if (List.ContainerFromItem(s) is not { } row) return;
        var top = row.TranslatePoint(default, List)?.Y ?? 0;
        scroll.Offset = scroll.Offset.WithY(Math.Clamp(scroll.Offset.Y + top - (scroll.Viewport.Height - row.Bounds.Height) / 2,
            0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
    }, DispatcherPriority.Loaded);

    void FollowRows()
    {
        Header.Width = Rows.Bounds.Width;
        HeaderScroll.Margin = new Avalonia.Thickness(0, 0, Math.Max(0, RowsScroll.Bounds.Width - RowsScroll.Viewport.Width), 0);
        HeaderScroll.Offset = new Avalonia.Vector(RowsScroll.Offset.X, 0);
        Header.ValueOffset = Rows.ValueOffset = RowsScroll.Offset.X;
    }

    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Avalonia.Input.Key.Escape && e.KeyModifiers == Avalonia.Input.KeyModifiers.None) { e.Handled = true; Close(); }
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ShowSelected();
        if (DataContext is BurnRateChartViewModel vm) await HandlerGuard.RunAsync(this, vm.ShowNoteAsync);
    }
}
