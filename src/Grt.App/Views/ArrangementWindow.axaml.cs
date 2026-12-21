// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Grt.App.Views;

/// <summary>GRT's LayoutChooseWin: pick compact or expert at start, or Skip.</summary>
public partial class ArrangementWindow : Window
{
    public ArrangementWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
    }

    /// <summary>The picture clicked: true Expert Mode, false Compact, null Skip (or the window closed).</summary>
    public bool? Expert { get; private set; }

    /// <summary>"Do not display this dialog box again".</summary>
    public bool DontShow => DontShowBox.IsChecked == true;

    void Choose(bool? expert)
    {
        Expert = expert;
        Close();
    }

    void OnCompact(object? sender, RoutedEventArgs e) => Choose(false);
    void OnExpert(object? sender, RoutedEventArgs e) => Choose(true);
    void OnSkip(object? sender, RoutedEventArgs e) => Choose(null);
}
