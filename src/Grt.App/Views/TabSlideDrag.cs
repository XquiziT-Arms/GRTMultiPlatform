// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Grt.App.Views;

/// <summary>Drag a tab of <c>tabs</c> left or right to reorder the row, as in GRT: the grabbed tab slides with the
/// pointer and each tab it passes the middle of slides aside to open the gap; on release, <c>move</c> gets the grabbed
/// tab and the one whose place it takes. Only tabs <c>canDrag</c> accepts take part: the others neither move nor
/// slide (the load tabs' row: reported by a tester; a load's result tabs).</summary>
sealed class TabSlideDrag
{
    const double DragStart = 6;   // px the pointer must move before a press becomes a drag

    readonly TabControl _tabs;
    readonly Func<TabItem, bool> _canDrag;
    readonly Action<TabItem, TabItem> _move;
    TabItem? _header;
    Point _from;
    bool _dragging;
    int _target;
    /// <summary>The draggable headers in row order with where each sat when the drag started.</summary>
    List<(TabItem Header, double Left, double Width)> _headers = [];

    public TabSlideDrag(TabControl tabs, Func<TabItem, bool> canDrag, Action<TabItem, TabItem> move)
    {
        (_tabs, _canDrag, _move) = (tabs, canDrag, move);
        // handledEventsToo: the TabItem handles the press itself to select the tab
        tabs.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        tabs.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        tabs.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        // a Direct event: raised only on the tab control, which captures the pointer once a drag starts
        tabs.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => End(), RoutingStrategies.Direct, handledEventsToo: true);
    }

    // A header of this row (not one of a tab control inside a page, nor the page itself).
    bool Ours(TabItem t) => t.FindAncestorOfType<TabControl>() == _tabs && _canDrag(t);

    void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        End();
        if (!e.GetCurrentPoint(_tabs).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        if (source.FindAncestorOfType<Button>(includeSelf: true) != null) return;   // the ✕
        if (source.FindAncestorOfType<TabItem>(includeSelf: true) is not { } item || !Ours(item)) return;
        _header = item;
        _from = e.GetPosition(_tabs);
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_header == null) return;
        var at = e.GetPosition(_tabs);
        if (!_dragging)
        {
            if (Math.Abs(at.X - _from.X) < DragStart) return;
            _dragging = true;
            e.Pointer.Capture(_tabs);
            _headers = _tabs.GetVisualDescendants().OfType<TabItem>().Where(Ours)
                .Select(t => (Header: t, Left: t.TranslatePoint(new Point(0, 0), _tabs)?.X, t.Bounds.Width))
                .Where(t => t.Left != null).Select(t => (t.Header, t.Left!.Value, t.Width))
                .OrderBy(t => t.Item2).ToList();
            _header.ZIndex = 1;   // drawn over the tabs it passes
        }
        int from = _headers.FindIndex(h => h.Header == _header);
        if (from < 0) return;
        double dx = at.X - _from.X;
        var (_, myLeft, myWidth) = _headers[from];
        double centre = myLeft + myWidth / 2 + dx;
        // the slot a passed tab moves by: the grabbed tab's width plus the gap after it
        double slot = myWidth + (from + 1 < _headers.Count ? _headers[from + 1].Left - (myLeft + myWidth) : 0);
        _target = from;
        for (int i = 0; i < _headers.Count; i++)
        {
            var (header, left, width) = _headers[i];
            double shift = 0;
            if (i == from) shift = dx;
            else if (i > from && centre > left + width / 2) { shift = -slot; _target = Math.Max(_target, i); }
            else if (i < from && centre < left + width / 2) { shift = slot; _target = Math.Min(_target, i); }
            header.RenderTransform = shift == 0 ? null : new TranslateTransform(shift, 0);
        }
        e.Handled = true;
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        bool dragged = _dragging;
        int from = _headers.FindIndex(h => h.Header == _header);
        var (tab, taken) = (_header, from >= 0 && _target != from ? _headers[_target].Header : null);
        End();
        if (!dragged) return;
        if (tab != null && taken != null) _move(tab, taken);
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    void End()
    {
        foreach (var (header, _, _) in _headers) header.RenderTransform = null;
        if (_header != null) _header.ZIndex = 0;
        _header = null;
        _dragging = false;
        _headers = [];
    }
}
