// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Grt.App.Views;

/// <summary>GRT's value-box keys, for any window: Enter commits the box (focus leaves it, so a LostFocus binding
/// writes), and Enter again with nothing focused opens the same box, selected. SelectOnClick makes the first
/// click into a number box select its value, so typing replaces it.</summary>
public static class FieldKeys
{
    public static readonly AttachedProperty<bool> EnterCommitsProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("EnterCommits", typeof(FieldKeys));

    public static readonly AttachedProperty<bool> SelectOnClickProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("SelectOnClick", typeof(FieldKeys));

    public static bool GetEnterCommits(TextBox box) => box.GetValue(EnterCommitsProperty);
    public static void SetEnterCommits(TextBox box, bool value) => box.SetValue(EnterCommitsProperty, value);
    public static bool GetSelectOnClick(TextBox box) => box.GetValue(SelectOnClickProperty);
    public static void SetSelectOnClick(TextBox box, bool value) => box.SetValue(SelectOnClickProperty, value);

    // the box Enter just committed, per window; any focus change forgets it
    static readonly ConditionalWeakTable<TopLevel, TextBox> Committed = new();

    static FieldKeys()
    {
        EnterCommitsProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            box.RemoveHandler(InputElement.KeyDownEvent, OnBoxKeyDown);
            if (e.NewValue is true) box.AddHandler(InputElement.KeyDownEvent, OnBoxKeyDown);
        });
        SelectOnClickProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            box.RemoveHandler(InputElement.PointerPressedEvent, OnBoxPointerPressed);
            if (e.NewValue is true) box.AddHandler(InputElement.PointerPressedEvent, OnBoxPointerPressed, RoutingStrategies.Tunnel);
        });
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>(OnTopKeyDown);
        InputElement.GotFocusEvent.AddClassHandler<TopLevel>((top, _) => Committed.Remove(top));
    }

    static void Commit(TextBox box)
    {
        if (TopLevel.GetTopLevel(box) is not { } top) return;
        top.FocusManager?.Focus(null);
        Committed.AddOrUpdate(top, box);
    }

    static void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box) return;
        Commit(box);
        e.Handled = true;
    }

    static void OnTopKeyDown(TopLevel top, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        if (!Committed.TryGetValue(top, out var box)) return;
        Committed.Remove(top);
        if (box is not { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } || !box.IsAttachedToVisualTree()
            || top.FocusManager?.GetFocusedElement() is not null) return;
        box.Focus(NavigationMethod.Tab);
        box.SelectAll();
        e.Handled = true;
    }

    static void OnBoxPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TextBox { IsFocused: false } box || !e.GetCurrentPoint(box).Properties.IsLeftButtonPressed) return;
        box.Focus(NavigationMethod.Pointer);
        box.SelectAll();
        e.Handled = true;
    }
}
