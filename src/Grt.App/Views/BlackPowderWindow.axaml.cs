// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Grt.App.Views;

/// <summary>GRT's SpCalcWin: modeless, fixed size, opened by Dialogs.ShowBlackPowder; F1 opens doku:bpcalculator.
/// Graphs (ours, BNP1) opens Kolbe's model in its own window.</summary>
public partial class BlackPowderWindow : Window
{
    public BlackPowderWindow()
    {
        InitializeComponent();
        DialogFrame.CloseOnly(this);
        Opened += (_, _) => BarrelBox.Focus();
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    BlackPowderGraphsWindow? _graphs;

    /// <summary>The graphs window, owned by the calculator (it closes with it) and one at a time.</summary>
    void OnGraphs(object? sender, RoutedEventArgs e)
    {
        if (_graphs is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var w = _graphs = new BlackPowderGraphsWindow { DataContext = DataContext };
        w.Closed += (_, _) => _graphs = null;
        w.Show(this);
    }
}
