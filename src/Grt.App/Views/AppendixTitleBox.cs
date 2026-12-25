// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>An appendix tab's title box (note, measurement, pictures, shot group): Enter or leaving the box writes the title, Esc
/// puts the stored one back. The box follows the tab's title (an undo), except over a title typed and not yet
/// written. One view can show several tabs in turn: a title being typed goes to the tab it was typed in.</summary>
sealed class AppendixTitleBox
{
    readonly TextBox _box;
    AppendixTabViewModel? _tab;
    string _shown = "";

    public AppendixTitleBox(TextBox box)
    {
        _box = box;
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (_tab == null) return;
            if (e.Key == Key.Enter) Commit();
            else if (e.Key == Key.Escape) Show();
            else return;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => Commit();
        // the tab is followed only while the box is shown: one that outlives the view doesn't keep it alive
        box.AttachedToVisualTree += (_, _) =>
        {
            Follow(true);
            if ((_box.Text ?? "") == _shown) Show();   // a title changed while it was away
        };
        box.DetachedFromVisualTree += (_, _) => Follow(false);
    }

    bool _following;

    void Follow(bool on)
    {
        if (on == _following) return;
        _following = on;
        if (_tab == null) return;
        if (on) _tab.PropertyChanged += OnTabChanged;
        else _tab.PropertyChanged -= OnTabChanged;
    }

    /// <summary>The tab the box belongs to; set from the view's DataContextChanged.</summary>
    public AppendixTabViewModel? Tab
    {
        get => _tab;
        set
        {
            if (value == _tab) return;
            if (_box.IsFocused) Commit();
            var following = _following;
            Follow(false);
            _tab = value;
            Follow(following);
            Show();
        }
    }

    /// <summary>Writes the box's title; the box then shows the stored one (an empty title read back, or a refused write).</summary>
    public void Commit()
    {
        if (_tab == null) return;
        _tab.CommitTitle(_box.Text ?? "");
        Show();
    }

    void Show()
    {
        _shown = _tab?.Title ?? "";
        _box.SetCurrentValue(TextBox.TextProperty, _shown);
    }

    void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppendixTabViewModel.Title) && (_box.Text ?? "") == _shown) Show();
    }
}
