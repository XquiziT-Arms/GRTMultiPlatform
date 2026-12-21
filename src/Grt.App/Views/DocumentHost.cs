// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The main window's document area under the file tabs: one live DocumentView per open tab, made when
/// the tab is first selected and kept while the tab is open, with only the selected tab's view shown. Switching tabs
/// is then a visibility flip, where one view shared by all tabs had to build every property-grid row again for each
/// switch (0.2-0.4 s per click); each tab keeps its scroll positions, info line and result tab as it left them. A
/// closed tab's view is dropped and unhooked. A field still being typed in commits when its tab is left (the focus
/// goes away as it does on Enter), so the value stays with its own load. A live view weighs about 58 MB of managed
/// memory (the property grids' rows, 47 text boxes with their text layouts), so only the LiveViews most recently
/// shown tabs keep theirs; a tab shown again after that gets a new view, built as every switch was before.</summary>
public sealed class DocumentHost : Panel
{
    /// <summary>How many tabs keep a live view.</summary>
    public const int LiveViews = 6;

    public static readonly StyledProperty<IEnumerable<DocumentViewModel>?> TabsProperty =
        AvaloniaProperty.Register<DocumentHost, IEnumerable<DocumentViewModel>?>(nameof(Tabs));

    public static readonly StyledProperty<DocumentViewModel?> SelectedProperty =
        AvaloniaProperty.Register<DocumentHost, DocumentViewModel?>(nameof(Selected));

    readonly Dictionary<DocumentViewModel, DocumentView> _views = new();
    /// <summary>The tabs with a live view, least recently shown first.</summary>
    readonly List<DocumentViewModel> _recent = new();
    INotifyCollectionChanged? _watched;

    public IEnumerable<DocumentViewModel>? Tabs
    {
        get => GetValue(TabsProperty);
        set => SetValue(TabsProperty, value);
    }

    public DocumentViewModel? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>The shown view, null without a selected tab.</summary>
    internal DocumentView? SelectedView => Selected is { } tab && _views.TryGetValue(tab, out var view) ? view : null;

    /// <summary>The live view of <paramref name="tab"/>; null while the tab was never selected.</summary>
    internal DocumentView? ViewOf(DocumentViewModel tab) => _views.GetValueOrDefault(tab);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TabsProperty)
        {
            if (_watched != null) _watched.CollectionChanged -= OnTabsChanged;
            _watched = Tabs as INotifyCollectionChanged;
            if (_watched != null) _watched.CollectionChanged += OnTabsChanged;
            Sync();
        }
        else if (change.Property == SelectedProperty) Show();
    }

    void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Sync();

    /// <summary>Closed tabs lose their views; the selected tab shows.</summary>
    void Sync()
    {
        var open = Tabs?.ToHashSet() ?? [];
        foreach (var tab in _views.Keys.Where(t => !open.Contains(t)).ToList()) Drop(tab);
        Show();
    }

    void Drop(DocumentViewModel tab)
    {
        var view = _views[tab];
        _views.Remove(tab);
        _recent.Remove(tab);
        Children.Remove(view);
        view.DataContext = null;   // unhooks the view from the tab's view model
    }

    void Show()
    {
        var selected = Selected;
        if (selected != null && Tabs?.Contains(selected) == true)
        {
            if (!_views.ContainsKey(selected))
            {
                while (_views.Count >= LiveViews) Drop(_recent[0]);
                var view = new DocumentView { DataContext = selected };
                _views[selected] = view;
                Children.Add(view);
            }
            _recent.Remove(selected);
            _recent.Add(selected);
        }
        foreach (var (tab, view) in _views)
        {
            var shown = tab == selected;
            if (view.IsVisible == shown) continue;
            if (!shown) LeaveFocus(view);
            view.IsVisible = shown;
        }
    }

    /// <summary>A control of a view being hidden keeps the keyboard focus unless it is taken away; a load field
    /// commits its value when that happens, so the value typed before the switch stays with its own load.</summary>
    static void LeaveFocus(DocumentView view)
    {
        if (TopLevel.GetTopLevel(view)?.FocusManager is not { } focus) return;
        if (focus.GetFocusedElement() is Visual focused && focused.GetVisualAncestors().Contains(view)) focus.Focus(null);
    }
}
