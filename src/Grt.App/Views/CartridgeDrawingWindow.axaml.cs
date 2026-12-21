// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.Core;

namespace Grt.App.Views;

/// <summary>The large cartridge drawing (View → Cartridge drawing, or the panel's zoom icon): our panel renderer in
/// a resizable window with GRT's zoom and pan, drawn as GRT's CAD sheet with its navigator when zoomed.</summary>
public partial class CartridgeDrawingWindow : Window
{
    readonly DrawingZoom _zoom = new();
    Point? _grab;   // scroll + pointer at the press, while panning
    Point? _navGrab;   // the pointer's offset in the navigator's visible-part rect, while dragging it

    public CartridgeDrawingWindow()
    {
        InitializeComponent();
        Closed += (_, _) => Document = null;   // stop listening to the document
        View.PropertyChanged += (_, e) => { if (e.Property == CartridgeDrawingView.KindProperty) UpdateTitle(); };
    }

    /// <summary>The document shown; a new one starts at zoom 1.</summary>
    public LoadDocument? Document
    {
        get => View.Document;
        set
        {
            if (View.Document is { } old) old.ValueChanged -= OnValueChanged;
            View.Document = value;
            if (value != null) value.ValueChanged += OnValueChanged;
            _zoom.Reset();
            Apply();
            UpdateTitle();
        }
    }

    void OnValueChanged(LoadDocument doc, string section, string name) => Dispatcher.UIThread.Post(UpdateTitle);

    // GRT's zoom window: kTextChamberDrawing in mode 1
    void UpdateTitle() => Title = Strings.Format(View.Kind == DrawingKind.Chamber ? "Drawing_ChamberWindowTitle" : "Drawing_WindowTitle",
        View.Document?.GetVar("caliberfile", "cipname") ?? "");

    Size ViewSize => View.Bounds.Size;

    void Apply()
    {
        View.Zoom = _zoom.Zoom;
        View.Scroll = _zoom.Scroll;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _zoom.Wheel(e.Delta.Y, e.GetPosition(View), ViewSize);
        Apply();
        e.Handled = true;
    }

    static readonly Cursor GrabCursor = new(StandardCursorType.Hand);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var at = e.GetPosition(View);
        if (View.Navigator is var (area, draft) && area.Contains(at))
        {
            // GRT: a press on the visible part drags it; elsewhere in the navigator it does nothing
            if (draft.Contains(at)) _navGrab = at - draft.TopLeft;
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            _zoom.Reset();
            Apply();
        }
        else if (_zoom.Zoom > 1)
        {
            _grab = new Point(_zoom.Scroll.X + at.X, _zoom.Scroll.Y + at.Y);
            Cursor = GrabCursor;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_navGrab is not null)
        {
            DragNavigator(e.GetPosition(View));
            return;
        }
        if (_grab is not { } g) return;
        var at = e.GetPosition(View);
        _zoom.ScrollTo(new Point(g.X - at.X, g.Y - at.Y), ViewSize);
        Apply();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grab = _navGrab = null;
        Cursor = null;
    }

    /// <summary>The visible part's rect follows the pointer: scroll = zoom · 10 · its offset in the navigator.</summary>
    void DragNavigator(Point at)
    {
        if (_navGrab is not { } g || View.Navigator is not var (area, _)) return;
        double f = _zoom.Zoom * 10;
        _zoom.ScrollTo(new Point(Math.Round(f * (at.X - area.X - g.X)), Math.Round(f * (at.Y - area.Y - g.Y))), ViewSize);
        Apply();
    }

    /// <summary>GRT's keys zoom and pan; Escape resets the zoom as in GRT, and at the full view, where there is
    /// nothing to reset, closes the window.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && _zoom.Zoom == 1 && _zoom.Scroll == default)
        {
            e.Handled = true;
            Close();
            return;
        }
        if (!_zoom.Key(e.Key, ViewSize)) return;
        Apply();
        e.Handled = true;
    }
}
