// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's result tabs: Results, the load's appendix tabs, and GRT's green "+". The appendix tabs are built
/// for each DataContext (a tab's view keeps its load while open, DocumentHost; a report or drawing window follows
/// the selected tab) and each document keeps its own selected tab (DocumentViewModel.SelectedTab). Within a document,
/// TabItems are added, removed and moved as the tabs change, so an open tab keeps its view.</summary>
public partial class ResultsView : UserControl
{
    bool _building;
    DocumentViewModel? _vm;
    readonly TabItem _plus;

    public ResultsView()
    {
        InitializeComponent();
        MainWindow.HookTabScroll(ResultTabs);
        _plus = new TabItem
        {
            Name = "AddTab",
            Header = new TextBlock { Text = "+", Classes = { "add" } },   // styled in ResultsView.axaml
            ContextMenu = new ContextMenu(),
        };
        _plus.ContextMenu.Opening += (_, e) => e.Cancel = !FillAddMenu();
        ResultTabs.Items.Add(_plus);
        ResultTabs.SelectionChanged += (_, e) =>
        {
            // SelectionChanged bubbles from the sub-tabs and lists inside; only ResultTabs' own counts
            if (e.Source != ResultTabs || _building || _vm is not { } vm) return;
            if (ResultTabs.SelectedItem == _plus)
            {
                // the "+" is never selected: back to the tab that was, then its menu
                Dispatcher.UIThread.Post(() =>
                {
                    Build(() => ResultTabs.SelectedIndex = vm.SelectedTab);
                    if (FillAddMenu()) _plus.ContextMenu.Open(_plus);
                });
                return;
            }
            vm.SelectedTab = ResultTabs.SelectedIndex;
        };
        // the appendix tabs drag along the row as the load tabs do; Results and the "+" stay
        _ = new TabSlideDrag(ResultTabs, t => t.Content is AppendixTabViewModel && _vm is { Document.Locked: false },
            (tab, taken) =>
            {
                if (tab.Content is AppendixTabViewModel moved && taken.Content is AppendixTabViewModel other)
                    _vm?.MoveAppendixTab(moved, other);
            });
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_attached) Follow(false);
        _vm = DataContext as DocumentViewModel;
        if (_attached) Follow(true);
        Refill();
    }

    // The document is followed only while the view is shown: one that outlives it (a re-templated tab, another
    // project) doesn't keep it alive.
    bool _attached;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Follow(true);
        if (_vm is not { } vm) return;
        // tabs added, closed or moved while it was away: built again; else only the selection
        var built = ResultTabs.Items.Skip(1).SkipLast(1).Select(i => (i as TabItem)?.Content);
        if (!built.SequenceEqual(vm.AppendixTabs.Cast<object?>())) Refill();
        else if (ResultTabs.SelectedIndex != vm.SelectedTab) Build(() => ResultTabs.SelectedIndex = vm.SelectedTab);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Follow(false);
    }

    void Follow(bool on)
    {
        if (_vm == null) return;
        if (on)
        {
            _vm.AppendixTabs.CollectionChanged += OnTabsChanged;
            _vm.PropertyChanged += OnVmChanged;
        }
        else
        {
            _vm.AppendixTabs.CollectionChanged -= OnTabsChanged;
            _vm.PropertyChanged -= OnVmChanged;
        }
    }

    void Refill() => Build(() =>
    {
        while (ResultTabs.Items.Count > 2) ResultTabs.Items.RemoveAt(1);   // keep Results and the "+"
        if (_vm == null)
        {
            ResultTabs.SelectedIndex = 0;
            return;
        }
        for (var i = 0; i < _vm.AppendixTabs.Count; i++) ResultTabs.Items.Insert(i + 1, Item(_vm.AppendixTabs[i]));
        ResultTabs.SelectedIndex = _vm.SelectedTab;
    });

    // AppendixTabs[i] is item i + 1 (after Results). DocumentViewModel.SyncTabs raises SelectedTab after its changes.
    /// <summary>Results menu ▸ Show simulation report: the main window's, so it is the same report window.</summary>
    void OnReport(object? sender, RoutedEventArgs e) => (TopLevel.GetTopLevel(this) as MainWindow)?.OpenReport();

    void OnResultValues(object? sender, RoutedEventArgs e) => Main?.OpenResultValuesCommand.Execute(null);

    // GRT's last two items: the File menu's exports, for the shown load
    void OnExportResults(object? sender, RoutedEventArgs e) => Main?.ExportResultsCommand.Execute(null);

    void OnExportDiagram(object? sender, RoutedEventArgs e) => Main?.ExportResultsDiagramCommand.Execute(null);

    // GRT fills the trace submenus each time the menu opens
    void OnResultsMenuOpening(object? sender, CancelEventArgs e)
    {
        if (_vm is not { } vm) return;
        OverlayItem.ItemsSource = Items(vm.OverlayMenu());
        OverlayTempItem.ItemsSource = Items(vm.TemporaryOverlayMenu());
    }

    static List<Control> Items(IReadOnlyList<TraceMenuItem?> items) => items.Select(i => i == null ? (Control)new Separator() : Item(i)).ToList();

    static MenuItem Item(TraceMenuItem i)
    {
        var m = new MenuItem { Header = i.Header, IsEnabled = i.IsEnabled, ToggleType = i.IsChecked ? MenuItemToggleType.CheckBox : MenuItemToggleType.None, IsChecked = i.IsChecked };
        m.Click += async (_, _) => await i.Pick();
        return m;
    }

    void OnRemoveTrace(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) _vm.Trace = null;
    }

    void OnRemoveAllTraces(object? sender, RoutedEventArgs e) => _vm?.RemoveAllTraces();

    MainWindowViewModel? Main => (TopLevel.GetTopLevel(this) as MainWindow)?.DataContext as MainWindowViewModel;

    void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Build(() =>
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                ResultTabs.Items.Insert(e.NewStartingIndex + 1, Item((AppendixTabViewModel)e.NewItems![0]!));
                break;
            case NotifyCollectionChangedAction.Remove:
                ResultTabs.Items.RemoveAt(e.OldStartingIndex + 1);
                break;
            case NotifyCollectionChangedAction.Move:
                var item = ResultTabs.Items[e.OldStartingIndex + 1];
                ResultTabs.Items.RemoveAt(e.OldStartingIndex + 1);
                ResultTabs.Items.Insert(e.NewStartingIndex + 1, item);
                break;
            default:
                Refill();
                break;
        }
    });

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentViewModel.SelectedTab) && _vm is { } vm)
            Build(() => ResultTabs.SelectedIndex = vm.SelectedTab);
    }

    // Changes made here are not the user's selection.
    void Build(Action change)
    {
        var was = _building;
        _building = true;
        try
        {
            change();
        }
        finally
        {
            _building = was;
        }
    }

    TabItem Item(AppendixTabViewModel t)
    {
        var vm = _vm!;
        var close = new MenuItem { Header = Strings.Get("Appendix_Close"), Command = vm.CloseTabCommand, CommandParameter = t };
        var menu = new ContextMenu { ItemsSource = new[] { close } };
        menu.Opening += (_, _) => close.IsEnabled = !vm.Document.Locked;
        // a TabItem shows only its header; the content is TabControl's, so this menu is the label's
        return new TabItem { Header = new AppendixHeader(t, Icon(t.IconKey), vm.CloseTabCommand), Content = t, ContextMenu = menu };
    }

    bool FillAddMenu()
    {
        if (_vm == null) return false;
        _plus.ContextMenu!.ItemsSource = AddMenu(_vm.AddMenuItems());
        return true;
    }

    // a device's Browse… / Open a file from the gallery ▸ submenu; a gallery file's name shows as it is (no access key)
    static List<Control> AddMenu(IReadOnlyList<TabMenuItem?> items) =>
    [
        .. items.Select(i => i == null ? (Control)new Separator() : new MenuItem
        {
            Header = i.Parameter is GalleryImport ? new TextBlock { Text = i.Header } : i.Header,
            Command = i.Command, CommandParameter = i.Parameter, IsEnabled = i.IsEnabled,
            ItemsSource = i.Children is { } c ? AddMenu(c) : null,
        }),
    ];

    static Geometry? Icon(string key) =>
        Application.Current!.TryFindResource(key, out var g) ? g as Geometry : null;
}
