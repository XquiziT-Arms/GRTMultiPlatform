// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>Drag a load tab left or right to reorder the row, sliding as in GRT.</summary>
public partial class MainWindow
{
    void HookTabDrag() => _ = new TabSlideDrag(Tabs, t => t.DataContext is DocumentViewModel, (tab, taken) =>
    {
        if (tab.DataContext is DocumentViewModel moved && taken.DataContext is DocumentViewModel other
            && DataContext is MainWindowViewModel vm)
            vm.MoveTab(moved, vm.Tabs.IndexOf(other));
    });
}
