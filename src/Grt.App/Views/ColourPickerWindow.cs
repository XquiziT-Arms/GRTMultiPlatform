// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Grt.App.Views;

/// <summary>GRT's "Select Color.." (Xojo's SelectColor) for one color of the Appearance window: closes with the
/// chosen "#rrggbb" on OK, null otherwise. No alpha: presets hold "#rrggbb".</summary>
public sealed class ColourPickerWindow : Window
{
    public ColourPickerWindow() : this("#808080") { }

    public ColourPickerWindow(string hex)
    {
        Title = Strings.Get("Look_SelectColour");
        SizeToContent = SizeToContent.WidthAndHeight;
        DialogFrame.CloseOnly(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Picker = new ColorView
        {
            Color = Color.TryParse(hex, out var c) ? c : Colors.Gray,
            IsAlphaEnabled = false,
            IsAlphaVisible = false,
            Margin = new(12),
        };
        var ok = new Button { Content = Strings.Get("Ok"), IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = Strings.Get("Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => Close(Answer);
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(12, 0, 12, 12),
            HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, ok },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Children = { buttons, Picker } };
    }

    public ColorView Picker { get; }

    /// <summary>The picked color as "#rrggbb".</summary>
    public string Answer => $"#{Picker.Color.R:x2}{Picker.Color.G:x2}{Picker.Color.B:x2}";
}
