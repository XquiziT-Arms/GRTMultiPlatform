// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Grt.App.Services;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>The main window's menu bar, toolbar, key bindings and tab menu made from <see cref="MenuModel"/>: the
/// controls MainWindow.axaml had written out, with the same headers (Alt letters kept), tips (without them), gestures,
/// ticks and bindings. Paths bind on the window's DataContext.</summary>
public sealed class MenuBuilder
{
    MenuBuilder() { }

    /// <summary>A ContextMenu with this set gets <see cref="MenuModel.Tab"/>'s items (the tab strip's DataTemplate).</summary>
    public static readonly AttachedProperty<bool> TabMenuProperty =
        AvaloniaProperty.RegisterAttached<MenuBuilder, ContextMenu, bool>("TabMenu");

    public static bool GetTabMenu(ContextMenu menu) => menu.GetValue(TabMenuProperty);
    public static void SetTabMenu(ContextMenu menu, bool value) => menu.SetValue(TabMenuProperty, value);

    static MenuBuilder() =>
        TabMenuProperty.Changed.AddClassHandler<ContextMenu>((menu, e) =>
        {
            if (e.NewValue is not true || menu.Items.Count > 0) return;
            foreach (var entry in MenuModel.Tab) menu.Items.Add(TabItem(entry));
        });

    /// <summary>The window's handlers a <see cref="MenuEntry.Click"/> names, and the named controls made.</summary>
    public sealed record Context(Control Window, IReadOnlyDictionary<string, EventHandler<RoutedEventArgs>> Clicks,
        IDictionary<string, Control> Parts);

    static bool Mac => OperatingSystem.IsMacOS();

    static KeyGesture? Gesture(MenuEntry e) =>
        (Mac ? e.MacGesture : e.Gesture) is { } g ? KeyGesture.Parse(g) : null;

    /// <summary>A key of the shortcut table (ViewModels/Shortcuts.cs) on this computer.</summary>
    public static KeyGesture Gesture(ShortcutKey key) => KeyGesture.Parse(key.On(Mac));

    /// <summary>The main window's keys for a menu item, as it binds them in code (Shortcuts.MainWindowKeys).</summary>
    public static KeyGesture[] MainWindowGestures(string key) => [.. Shortcuts.MainWindowKeys(key).Select(Gesture)];

    /// <summary>The menu bar's items (and every sub-menu below them).</summary>
    public static void FillMenu(Menu menu, Context ctx)
    {
        foreach (var e in MenuModel.Main) menu.Items.Add(MenuControl(e, ctx));
    }

    static Control MenuControl(MenuEntry e, Context ctx)
    {
        if (e.IsSeparator)
        {
            var sep = new Separator();
            if (e.Bnp1) sep.IsVisible = Bnp1Startup.Available;
            return sep;
        }
        var item = new MenuItem { Header = Strings.Get(e.Key!) };
        if (e.TextPath != null) item.Bind(MenuItem.HeaderProperty, new Binding(e.TextPath));
        Common(item, e, ctx);
        if (Gesture(e) is { } g) item.InputGesture = g;
        if (e.Toggle != MenuToggle.None)
        {
            item.ToggleType = e.Toggle == MenuToggle.Radio ? MenuItemToggleType.Radio : MenuItemToggleType.CheckBox;
            item.Bind(MenuItem.IsCheckedProperty, Checked(e.Checked!));
        }
        if (e.Command != null) item.Bind(MenuItem.CommandProperty, new Binding(e.Command));
        if (e.Parameter != null) item.CommandParameter = e.Parameter;
        if (e.ParameterPath != null) item.Bind(MenuItem.CommandParameterProperty, new Binding(e.ParameterPath));
        if (e.Click != null) item.Click += ctx.Clicks[e.Click];
        if (e.List != null) item.Bind(ItemsControl.ItemsSourceProperty, new Binding(e.List));
        foreach (var child in e.Items) item.Items.Add(MenuControl(child, ctx));
        return item;
    }

    /// <summary>Name, tip, IsEnabled and IsVisible: what a menu item and a toolbar button share.</summary>
    static void Common(Control c, MenuEntry e, Context ctx)
    {
        if (e.Name != null)
        {
            c.Name = e.Name;
            ctx.Parts.Add(e.Name, c);
        }
        if (e.Tip != null) ToolTip.SetTip(c, Strings.Plain(e.Tip));
        if (e.Enabled != null) c.Bind(InputElement.IsEnabledProperty, Condition(e.Enabled));
        if (e.Visible != null) c.Bind(Visual.IsVisibleProperty, Condition(e.Visible));
        if (e.Bnp1) c.IsVisible = e.Kind == MenuKind.ModelPanel ? Bnp1Startup.ToolbarShown : Bnp1Startup.Available;
    }

    /// <summary>The Model button's card (<see cref="ModelPanel"/>). It opens with the room below the button as its
    /// height (it scrolls in a short window) and focus on the running model's segment; Esc closes it and gives focus back
    /// to the button. The window's keys (Ctrl+B, Ctrl+H, …) work while focus is in the card, and the card follows them.</summary>
    static Flyout ModelFlyout(Button button, Context ctx)
    {
        var panel = new ModelPanel { Name = "ModelPanel" };
        ctx.Parts.Add("ModelPanel", panel);
        panel.Bind(StyledElement.DataContextProperty, new Binding(nameof(StyledElement.DataContext)) { Source = button });
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
        flyout.Opening += (_, _) =>
        {
            if (TopLevel.GetTopLevel(button) is { } top && button.TranslatePoint(new Point(0, button.Bounds.Height), top) is { } below)
                panel.FitHeight(top.ClientSize.Height - below.Y - 24);
        };
        flyout.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => panel.FirstFocus.Focus(NavigationMethod.Tab));
        panel.PowdersButton.Click += (_, _) => flyout.Hide();   // The Kolbe powders list opens in its own window
        panel.AddHandler(InputElement.KeyDownEvent, (_, k) =>
        {
            if (k.Key == Key.Escape && k.KeyModifiers == KeyModifiers.None)
            {
                k.Handled = true;
                flyout.Hide();
                button.Focus(NavigationMethod.Tab);
                return;
            }
            if (ctx.Window is not InputElement w) return;
            foreach (var binding in w.KeyBindings)
                if (binding.Gesture.Matches(k) && binding.Command is { } cmd && cmd.CanExecute(binding.CommandParameter))
                {
                    k.Handled = true;
                    cmd.Execute(binding.CommandParameter);
                    return;
                }
        }, RoutingStrategies.Tunnel);
        return flyout;
    }

    /// <summary>The Model chip's words, then a small down chevron (class "chevron") in the text's colour.</summary>
    internal static readonly IDataTemplate ModelChipTemplate = new FuncDataTemplate<string>((_, _) =>
    {
        var chevron = new Avalonia.Controls.Shapes.Path
        {
            Classes = { "chevron" },
            Data = Geometry.Parse("M0.75,0.75 L4.5,4.5 L8.25,0.75"),
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 1, 0, 0),
        };
        chevron.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new Binding(nameof(ContentPresenter.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ContentPresenter) },
        });
        var words = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        words.Bind(TextBlock.TextProperty, new Binding());
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { words, chevron } };
    });

    static Binding Checked(string condition)
    {
        var b = Condition(condition);
        b.Mode = BindingMode.OneWay;
        b.FallbackValue = false;
        return b;
    }

    /// <summary>"Path", "Path != null", "Path has Flag" (a <see cref="Panels"/> flag) or "Path == Number".</summary>
    internal static Binding Condition(string condition)
    {
        if (condition.EndsWith(" != null", StringComparison.Ordinal))
            return new Binding(condition[..^" != null".Length]) { Converter = ObjectConverters.IsNotNull };
        if (Split(condition, " has ") is var (path, flag))
            return new Binding(path) { Converter = PanelChecks.Shown, ConverterParameter = Enum.Parse<Panels>(flag) };
        if (Split(condition, " == ") is var (left, number))
            return new Binding(left) { Converter = HeatLossChecks.Is, ConverterParameter = number };
        return new Binding(condition);
    }

    static (string, string)? Split(string text, string op)
    {
        var at = text.IndexOf(op, StringComparison.Ordinal);
        return at < 0 ? null : (text[..at], text[(at + op.Length)..]);
    }

    /// <summary>The toolbar's buttons, separators and plugin buttons, left to right.</summary>
    public static void FillToolbar(Panel bar, Context ctx)
    {
        foreach (var e in MenuModel.Toolbar) bar.Children.Add(ToolbarControl(e, ctx));
    }

    static Control ToolbarControl(MenuEntry e, Context ctx)
    {
        switch (e.Kind)
        {
            case MenuKind.Separator:
                // The Model button's own group hides with it
                return new Separator { IsVisible = !e.Bnp1 || Bnp1Startup.ToolbarShown };
            case MenuKind.PluginButtons:
                var list = new ItemsControl
                {
                    ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 }),
                    ItemTemplate = (IDataTemplate)ctx.Window.Resources["PluginButtonTemplate"]!,
                };
                list.Bind(ItemsControl.ItemsSourceProperty, new Binding(e.List!));
                return list;
            case MenuKind.ModelPanel:
                // Names the model in use. Opens the Model panel (click, Enter or Space), a card below the button;
                // Esc or a click outside closes it. As wide as its words. A screen reader says the words, then the tip.
                // An outlined chip (class "model", Themes/GrtTheme.axaml) with a chevron after the words, filled while
                // the panel is open (class "open"); the content stays the words, so that is all a screen reader says.
                var model = new Button { Classes = { "label", "model" }, ContentTemplate = ModelChipTemplate };
                model.Flyout = ModelFlyout(model, ctx);
                model.Flyout.Opened += (_, _) => model.Classes.Set("open", true);
                model.Flyout.Closed += (_, _) => model.Classes.Set("open", false);
                model.Bind(ContentControl.ContentProperty, new Binding(e.TextPath!));
                model.Bind(ToolTip.TipProperty, new Binding(e.TipPath!));
                model.Bind(AutomationProperties.NameProperty, new Binding(e.TextPath!));
                model.Bind(AutomationProperties.HelpTextProperty, new Binding(e.TipPath!));
                Common(model, e, ctx);
                return model;
        }
        var button = new Button();
        if (e.Key != null) ToolTip.SetTip(button, Strings.Plain(e.Key));
        if (e.TipPath != null) button.Bind(ToolTip.TipProperty, new Binding(e.TipPath) { FallbackValue = null });
        if (e.TextPath != null) button.Bind(ContentControl.ContentProperty, new Binding(e.TextPath));
        if (e.Kind == MenuKind.Units)
            button.Content = new PathIcon { Data = (Geometry?)ctx.Window.FindResource(e.Icon!) };
        else if (e.Icon != null)
            button.Content = new ToolbarIcon { Icon = e.Icon };
        if (e.Command != null)
        {
            var command = new Binding(e.Command);
            if (e.Kind == MenuKind.Units) command.FallbackValue = null;
            button.Bind(Button.CommandProperty, command);
        }
        if (e.Click != null) button.Click += ctx.Clicks[e.Click];
        if (Gesture(e) is { } g) button.HotKey = g;
        Common(button, e, ctx);
        return button;
    }

    /// <summary>The window's key bindings of the menu entries that bind their gesture (<see cref="MenuEntry.Binds"/>).
    /// The window's DataContext is set after its constructor, so they bind through the window.</summary>
    public static void AddKeyBindings(Window window)
    {
        foreach (var e in MenuModel.KeyBindings)
        {
            var kb = new KeyBinding { Gesture = Gesture(e)! };
            kb.Bind(KeyBinding.CommandProperty, new Binding("DataContext." + e.Command) { Source = window });
            if (e.ParameterPath != null)
                kb.Bind(KeyBinding.CommandParameterProperty, new Binding("DataContext." + e.ParameterPath) { Source = window });
            window.KeyBindings.Add(kb);
        }
    }

    /// <summary>A tab menu item: the command on the window's DataContext, "." the tab (the menu's DataContext).</summary>
    static Control TabItem(MenuEntry e)
    {
        if (e.IsSeparator) return new Separator();
        var item = new MenuItem { Header = Strings.Get(e.Key!) };
        item.Bind(MenuItem.CommandProperty, new Binding("DataContext." + e.Command)
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(Window), Tree = TreeType.Logical },
        });
        if (e.ParameterPath == ".") item.Bind(MenuItem.CommandParameterProperty, new Binding());
        return item;
    }
}
